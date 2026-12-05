using System.Globalization;
using TweakPal.Infrastructure;
using TweakPal.Interop;
using TweakPal.Models;
using Microsoft.Win32;

namespace TweakPal.Services;

public sealed class SystemInfo
{
    public string Os { get; init; } = "";
    public string Cpu { get; init; } = "";
    public string Gpu { get; init; } = "";
    public string Memory { get; init; } = "";
    public string Board { get; init; } = "";
    public string Model { get; init; } = "";
    public string Uptime { get; init; } = "";
    public string Disk { get; init; } = "";
    public long DiskTotalBytes { get; init; }
    public long DiskFreeBytes { get; init; }
    public int DiskCount { get; init; }
    public string ComputerName { get; init; } = "";

    public static SystemInfo Collect(IEnumerable<DeviceDriver>? devices = null)
    {
        var (major, _, build) = NativeMethods.GetRealOsVersion();
        var (productName, displayVersion, ubr) = ReadWindowsVersion();

        if (major >= 10 && build >= 22000 && productName.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
            productName = productName.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);

        var osText = productName;
        if (displayVersion.Length > 0) osText += $"  ·  {displayVersion}";
        if (build > 0) osText += $"  ·  build {build}{(ubr > 0 ? "." + ubr : "")}";

        var cpuName = ReadString(Registry.LocalMachine,
            @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") ?? "Unknown CPU";
        cpuName = string.Join(' ', cpuName.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        ulong totalRam = NativeMethods.GetTotalPhysicalMemory();
        var ramText = totalRam > 0
            ? $"{(totalRam / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture)} GB  ·  {Environment.ProcessorCount} threads"
            : $"{Environment.ProcessorCount} threads";

        var gpus = devices?
            .Where(d => d.ClassName.Equals("Display", StringComparison.OrdinalIgnoreCase))
            .Select(d => d.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];

        // The overview is populated before the first scan. Fall back to the video
        // registry so the GPU is visible even when automatic scanning is off.
        if (gpus.Count == 0)
            gpus = ReadGpuNamesFromRegistry();

        // Prefer a discrete GPU for the summary line when several adapters are present.
        string gpuText = "—";
        if (gpus.Count > 0)
        {
            var primary = gpus.FirstOrDefault(g =>
                              g.Contains("RTX", StringComparison.OrdinalIgnoreCase) ||
                              g.Contains("GTX", StringComparison.OrdinalIgnoreCase) ||
                              g.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
                              g.Contains("Arc ", StringComparison.OrdinalIgnoreCase))
                          ?? gpus[0];
            gpuText = gpus.Count > 1 ? $"{primary}  +{gpus.Count - 1}" : primary;
        }

        var boardMaker = ReadString(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardManufacturer");
        var boardProduct = ReadString(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", "BaseBoardProduct");
        var board = string.Join(' ', new[] { boardMaker, boardProduct }.Where(s => !string.IsNullOrWhiteSpace(s)));

        var sysMaker = ReadString(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer");
        var sysProduct = ReadString(Registry.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName");
        var model = string.Join(' ', new[] { sysMaker, sysProduct }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (model.Contains("System manufacturer", StringComparison.OrdinalIgnoreCase)) model = "";

        var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

        string diskText = "—";
        long diskTotalBytes = 0;
        long diskFreeBytes = 0;
        int diskCount = 0;
        try
        {
            var drives = DriveInfo.GetDrives()
                .Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable)
                .ToList();

            if (drives.Count > 0)
            {
                diskTotalBytes = drives.Sum(d => d.TotalSize);
                diskFreeBytes = drives.Sum(d => d.AvailableFreeSpace);
                diskCount = drives.Count;
                string count = diskCount == 1 ? "1 drive" : $"{diskCount} drives";
                diskText = $"{Fmt.Bytes(diskTotalBytes)}  ·  {Fmt.Bytes(diskFreeBytes)} free  ·  {count}";
            }
        }
        catch
        {
            // ignore
        }

        return new SystemInfo
        {
            Os = osText,
            Cpu = cpuName,
            Gpu = gpuText,
            Memory = ramText,
            Board = board.Length > 0 ? board : "—",
            Model = model,
            Uptime = Fmt.Duration(uptime),
            Disk = diskText,
            DiskTotalBytes = diskTotalBytes,
            DiskFreeBytes = diskFreeBytes,
            DiskCount = diskCount,
            ComputerName = Environment.MachineName
        };
    }

    private static (string Product, string Display, int Ubr) ReadWindowsVersion()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is null) return ("Windows", "", 0);
            var product = key.GetValue("ProductName") as string ?? "Windows";
            var display = key.GetValue("DisplayVersion") as string ?? "";
            int ubr = 0;
            var ubrRaw = key.GetValue("UBR");
            if (ubrRaw is not null &&
                int.TryParse(ubrRaw.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedUbr))
                ubr = parsedUbr;
            return (product, display, ubr);
        }
        catch
        {
            return ("Windows", "", 0);
        }
    }

    private static string? ReadString(RegistryKey root, string path, string name)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            return (key?.GetValue(name) as string)?.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static List<string> ReadGpuNamesFromRegistry()
    {
        var names = new List<string>();

        void Add(string? value)
        {
            var name = value?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            if (names.Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
            names.Add(name);
        }

        try
        {
            using (var deviceMap = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\VIDEO"))
            {
                if (deviceMap is not null)
                {
                    const string prefix = @"\REGISTRY\MACHINE\";
                    foreach (var valueName in deviceMap.GetValueNames())
                    {
                        if (deviceMap.GetValue(valueName) is not string path) continue;
                        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

                        using var key = Registry.LocalMachine.OpenSubKey(path[prefix.Length..]);
                        Add(key?.GetValue("DriverDesc") as string);
                    }
                }
            }

            if (names.Count == 0)
            {
                using var video = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Video");
                if (video is not null)
                {
                    foreach (var guid in video.GetSubKeyNames())
                    {
                        using var key = video.OpenSubKey(guid + @"\0000");
                        Add(key?.GetValue("DriverDesc") as string);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not read GPU names from the registry: {ex.Message}");
        }

        return names;
    }
}
