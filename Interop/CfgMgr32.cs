using System.Runtime.InteropServices;
using System.Text;

namespace TweakPal.Interop;

/// <summary>Minimal CfgMgr32 wrapper used to enumerate live PnP devices and their driver properties.</summary>
internal static class CfgMgr32
{
    private const uint CmGetIdListFilterPresent = 0x00000100;
    private const uint CmLocateDevNodeNormal = 0x00000000;
    private const uint CrSuccess = 0x00000000;

    public const uint DnHasProblem = 0x00000400;
    public const uint DnDriverLoaded = 0x00000200;
    public const uint DnStarted = 0x00000008;

    public const uint DevPropTypeString = 0x00000012;
    public const uint DevPropTypeStringList = 0x00002012;
    public const uint DevPropTypeFileTime = 0x00000010;
    public const uint DevPropTypeUInt32 = 0x00000007;

    [StructLayout(LayoutKind.Sequential)]
    public struct DevPropKey(Guid formatId, uint propertyId)
    {
        public Guid FormatId = formatId;
        public uint PropertyId = propertyId;
    }

    private static readonly Guid DeviceProperties = new("a45c254e-df1c-4efd-8020-67d146a850e0");
    private static readonly Guid DriverProperties = new("a8b865dd-2e3d-4094-ad97-e593a70c75d6");

    public static readonly DevPropKey DeviceDesc = new(DeviceProperties, 2);
    public static readonly DevPropKey HardwareIds = new(DeviceProperties, 3);
    public static readonly DevPropKey CompatibleIds = new(DeviceProperties, 4);
    public static readonly DevPropKey Class = new(DeviceProperties, 9);
    public static readonly DevPropKey ClassGuid = new(DeviceProperties, 10);
    public static readonly DevPropKey Manufacturer = new(DeviceProperties, 13);
    public static readonly DevPropKey FriendlyName = new(DeviceProperties, 14);
    public static readonly DevPropKey BusReportedDeviceDesc = new(DeviceProperties, 23);
    public static readonly DevPropKey ProblemCode = new(DeviceProperties, 28);

    public static readonly DevPropKey DriverDate = new(DriverProperties, 2);
    public static readonly DevPropKey DriverVersion = new(DriverProperties, 3);
    public static readonly DevPropKey DriverInfPath = new(DriverProperties, 5);
    public static readonly DevPropKey MatchingDeviceId = new(DriverProperties, 8);
    public static readonly DevPropKey DriverProvider = new(DriverProperties, 9);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_ID_List_SizeW")]
    private static extern int CM_Get_Device_ID_List_SizeW(out uint length, string? filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_ID_ListW")]
    private static extern int CM_Get_Device_ID_ListW(string? filter, [Out] char[] buffer, uint bufferLength, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Locate_DevNodeW")]
    private static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_Status")]
    private static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_DevNode_PropertyW")]
    private static extern int CM_Get_DevNode_PropertyW(uint devInst, ref DevPropKey key, out uint propertyType,
        IntPtr buffer, ref uint bufferSize, uint flags);

    public static List<string> GetPresentDeviceIds()
    {
        var ids = new List<string>();
        try
        {
            if (CM_Get_Device_ID_List_SizeW(out var length, null, CmGetIdListFilterPresent) != CrSuccess || length == 0)
                return ids;

            var buffer = new char[length];
            if (CM_Get_Device_ID_ListW(null, buffer, length, CmGetIdListFilterPresent) != CrSuccess)
                return ids;

            int start = 0;
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i] != '\0') continue;
                if (i == start) break;
                ids.Add(new string(buffer, start, i - start));
                start = i + 1;
            }
        }
        catch (Exception ex)
        {
            Infrastructure.AppLog.Warn($"Device enumeration failed: {ex.Message}");
        }

        return ids;
    }

    public static bool Locate(string instanceId, out uint devInst)
        => CM_Locate_DevNodeW(out devInst, instanceId, CmLocateDevNodeNormal) == CrSuccess;

    public static (uint Status, uint Problem) GetStatus(uint devInst)
    {
        try
        {
            if (CM_Get_DevNode_Status(out var status, out var problem, devInst, 0) == CrSuccess)
                return (status, problem);
        }
        catch
        {
            // ignore
        }

        return (0, 0);
    }

    public static string? GetString(uint devInst, DevPropKey key)
        => DecodeString(ReadProperty(devInst, key));

    public static List<string> GetStringList(uint devInst, DevPropKey key)
    {
        var data = ReadProperty(devInst, key);
        if (data is null || data.Length < 2) return [];
        var result = new List<string>();
        var text = Encoding.Unicode.GetString(data);
        foreach (var part in text.Split('\0'))
        {
            if (!string.IsNullOrWhiteSpace(part)) result.Add(part.Trim());
        }

        return result;
    }

    public static DateTime? GetFileTime(uint devInst, DevPropKey key)
    {
        var data = ReadProperty(devInst, key);
        if (data is null || data.Length < 8) return null;
        long fileTime = BitConverter.ToInt64(data, 0);
        if (fileTime <= 0) return null;
        try
        {
            var value = DateTime.FromFileTimeUtc(fileTime).ToLocalTime();
            return value.Year < 1990 ? null : value;
        }
        catch
        {
            return null;
        }
    }

    public static uint? GetUInt32(uint devInst, DevPropKey key)
    {
        var data = ReadProperty(devInst, key);
        return data is { Length: >= 4 } ? BitConverter.ToUInt32(data, 0) : null;
    }

    private static string? DecodeString(byte[]? data)
    {
        if (data is null || data.Length == 0) return null;
        var value = Encoding.Unicode.GetString(data).TrimEnd('\0').Trim();
        return value.Length == 0 ? null : value;
    }

    private static byte[]? ReadProperty(uint devInst, DevPropKey key)
    {
        var localKey = key;
        uint size = 0;
        try
        {
            int rc = CM_Get_DevNode_PropertyW(devInst, ref localKey, out _, IntPtr.Zero, ref size, 0);
            if (size == 0) return null;

            var ptr = Marshal.AllocHGlobal((int)size);
            try
            {
                rc = CM_Get_DevNode_PropertyW(devInst, ref localKey, out _, ptr, ref size, 0);
                if (rc != CrSuccess) return null;
                var data = new byte[size];
                Marshal.Copy(ptr, data, 0, (int)size);
                return data;
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
        catch
        {
            return null;
        }
    }
}
