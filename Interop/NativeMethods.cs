using System.Runtime.InteropServices;

namespace TweakPal.Interop;

internal static class NativeMethods
{
    // ---------- console (for --selftest diagnostics) ----------
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll")]
    private static extern bool AllocConsole();

    public static void AttachToParentConsole()
    {
        try
        {
            if (!AttachConsole(AttachParentProcess)) AllocConsole();
        }
        catch
        {
            // ignore
        }
    }

    // ---------- memory ----------
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public static ulong GetTotalPhysicalMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? status.TotalPhys : 0;
    }

    public static (ulong Total, ulong Available) GetMemoryUsage()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? (status.TotalPhys, status.AvailPhys) : (0UL, 0UL);
    }

    // ---------- OS version ----------
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OsVersionInfo
    {
        public uint Size;
        public uint Major;
        public uint Minor;
        public uint Build;
        public uint PlatformId;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string ServicePack;
    }

    [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
    private static extern int RtlGetVersion(ref OsVersionInfo versionInfo);

    public static (int Major, int Minor, int Build) GetRealOsVersion()
    {
        var info = new OsVersionInfo { Size = (uint)Marshal.SizeOf<OsVersionInfo>(), ServicePack = string.Empty };
        try
        {
            if (RtlGetVersion(ref info) == 0) return ((int)info.Major, (int)info.Minor, (int)info.Build);
        }
        catch
        {
            // fall through
        }

        var v = Environment.OSVersion.Version;
        return (v.Major, v.Minor, v.Build);
    }

    // ---------- window chrome ----------
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmWindowCornerRound = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void EnableRoundedCorners(IntPtr hwnd)
    {
        try
        {
            int preference = DwmWindowCornerRound;
            _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref preference, sizeof(int));
        }
        catch
        {
            // Windows 10 and older: ignore
        }
    }

    // ---------- system restore ----------
    private const int BeginSystemChange = 100;
    private const int EndSystemChange = 101;
    public const int DeviceDriverInstall = 10;
    private const int ModifySettings = 12;

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
    private struct RestorePointInfo
    {
        public int EventType;
        public int RestorePointType;
        public long SequenceNumber;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Description;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct StateManagerStatus
    {
        public uint Status;
        public long SequenceNumber;
    }

    [DllImport("srclient.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SRSetRestorePointW(ref RestorePointInfo info, out StateManagerStatus status);

    [DllImport("srclient.dll", SetLastError = true)]
    private static extern uint SRRemoveRestorePoint(uint sequenceNumber);

    /// <summary>Creates a system restore point. Returns false when System Restore is disabled or throttled.</summary>
    public static bool TryCreateRestorePoint(string description, int restorePointType = ModifySettings)
    {
        try
        {
            var info = new RestorePointInfo
            {
                EventType = BeginSystemChange,
                RestorePointType = restorePointType,
                SequenceNumber = 0,
                Description = description.Length > 240 ? description[..240] : description
            };

            if (!SRSetRestorePointW(ref info, out var beginStatus)) return false;

            info.EventType = EndSystemChange;
            info.SequenceNumber = beginStatus.SequenceNumber;
            return SRSetRestorePointW(ref info, out _);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Deletes a restore point by sequence number. Must run elevated.</summary>
    public static bool TryRemoveRestorePoint(uint sequenceNumber, out uint errorCode)
    {
        errorCode = 0;
        try
        {
            errorCode = SRRemoveRestorePoint(sequenceNumber);
            return errorCode == 0;
        }
        catch
        {
            errorCode = 1;
            return false;
        }
    }
}
