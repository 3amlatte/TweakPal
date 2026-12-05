using TweakPal.Infrastructure;
using TweakPal.Interop;
using TweakPal.Models;

namespace TweakPal.Services;

/// <summary>Enumerates live PnP devices and reads their installed driver metadata.</summary>
public sealed class DeviceScanner
{
    private static readonly HashSet<string> ExcludedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Volume", "VolumeSnapshot", "SoftwareComponent", "SoftwareDevice",
        "PrintQueue", "Printer", "SecurityDevices", "AudioEndpoint",
        "DiskDrive", "Monitor", "Computer", "Processor", "Firmware"
    };

    private static readonly HashSet<string> KnownClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Display", "Media", "Net", "Bluetooth", "USB", "HDC", "SCSIAdapter",
        "Mouse", "Keyboard", "HIDClass", "Camera", "Imaging", "Battery",
        "Modem", "Ports", "SmartCardReader", "Unknown"
    };

    private static readonly string[] GenericNamePrefixes =
    [
        "PCI standard", "PCI Express Root Port", "PCI Express Upstream", "PCI-to-PCI",
        "ACPI Fixed Feature", "ACPI System", "ACPI Sleep", "Microsoft ACPI",
        "Motherboard resources", "Programmable interrupt", "Direct memory access",
        "System timer", "High precision event", "Composite Bus", "UMBus", "NDIS Virtual",
        "Microsoft Hyper-V", "Microsoft Kernel", "Microsoft Streaming", "Microsoft Trusted",
        "Microsoft Windows Management", "Microsoft System Management", "Microsoft Virtual",
        "Microsoft Basic Render"
    ];

    public IReadOnlyList<DeviceDriver> Scan(Action<string>? onProgress = null, CancellationToken ct = default)
    {
        var deviceIds = CfgMgr32.GetPresentDeviceIds();
        var unique = new Dictionary<string, DeviceDriver>(StringComparer.OrdinalIgnoreCase);
        int processed = 0;

        foreach (var instanceId in deviceIds)
        {
            ct.ThrowIfCancellationRequested();
            processed++;

            if (instanceId.StartsWith("SWD\\", StringComparison.OrdinalIgnoreCase)) continue;
            if (!CfgMgr32.Locate(instanceId, out var devInst)) continue;

            var (status, problem) = CfgMgr32.GetStatus(devInst);
            var className = CfgMgr32.GetString(devInst, CfgMgr32.Class) ?? string.Empty;
            var deviceDesc = CfgMgr32.GetString(devInst, CfgMgr32.DeviceDesc);
            var friendlyName = CfgMgr32.GetString(devInst, CfgMgr32.FriendlyName);
            var name = !string.IsNullOrWhiteSpace(friendlyName) ? friendlyName : deviceDesc;

            if (string.IsNullOrWhiteSpace(name)) continue;
            if (string.IsNullOrEmpty(className))
                className = problem == 28 ? "Unknown" : string.Empty;
            if (ExcludedClasses.Contains(className)) continue;
            if (IsGeneric(name, className)) continue;

            var version = CfgMgr32.GetString(devInst, CfgMgr32.DriverVersion) ?? string.Empty;
            var infPath = CfgMgr32.GetString(devInst, CfgMgr32.DriverInfPath) ?? string.Empty;
            var provider = CfgMgr32.GetString(devInst, CfgMgr32.DriverProvider) ?? string.Empty;
            if (version.Length == 0 && infPath.Length == 0 && className != "Unknown") continue;
            if (!IsRelevantDevice(className, infPath, provider, problem)) continue;

            var hardwareIds = CfgMgr32.GetStringList(devInst, CfgMgr32.HardwareIds);
            var compatibleIds = CfgMgr32.GetStringList(devInst, CfgMgr32.CompatibleIds);
            var manufacturer = CfgMgr32.GetString(devInst, CfgMgr32.Manufacturer) ?? string.Empty;
            var driverDate = CfgMgr32.GetFileTime(devInst, CfgMgr32.DriverDate);

            var key = $"{className}|{name}|{version}|{infPath}";
            if (unique.TryGetValue(key, out var existing))
            {
                existing.DeviceCount++;
                existing.InstanceIds.Add(instanceId);
                foreach (var hwid in hardwareIds.Concat(compatibleIds))
                {
                    if (!existing.HardwareIds.Contains(hwid, StringComparer.OrdinalIgnoreCase))
                        existing.HardwareIds.Add(hwid);
                }

                continue;
            }

            unique[key] = new DeviceDriver
            {
                InstanceId = instanceId,
                InstanceIds = [instanceId],
                HardwareIds = hardwareIds.Concat(compatibleIds)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Name = name,
                ClassName = className,
                Manufacturer = manufacturer,
                Provider = provider,
                Version = version,
                DriverDate = driverDate,
                InfPath = infPath,
                Service = CfgMgr32.GetString(devInst, new CfgMgr32.DevPropKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 6)) ?? string.Empty,
                ProblemCode = problem
            };

            if (processed % 30 == 0)
                onProgress?.Invoke($"Reading device {processed} of {deviceIds.Count}…");
        }

        onProgress?.Invoke($"Detected {unique.Count} devices");

        return unique.Values
            .OrderBy(d => d.IsUnknown ? 1 : 0)
            .ThenBy(d => DeviceVisuals.ScanPriority(d.ClassName))
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsRelevantDevice(string className, string infPath, string provider, uint problem)
    {
        if (className.Equals("Unknown", StringComparison.OrdinalIgnoreCase) || problem == 28) return true;

        bool oemInf = infPath.StartsWith("oem", StringComparison.OrdinalIgnoreCase);
        if (className.Equals("System", StringComparison.OrdinalIgnoreCase))
            return oemInf; // keep chipset-style OEM system devices, drop Windows platform plumbing

        if (KnownClasses.Contains(className)) return true;
        return oemInf; // OEM-defined device classes
    }

    private static bool IsGeneric(string name, string className)
    {
        if (className.Equals("System", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("HIDClass", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var prefix in GenericNamePrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }

        return name.StartsWith("WAN Miniport", StringComparison.OrdinalIgnoreCase);
    }
}
