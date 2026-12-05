namespace TweakPal.Models;

public sealed record ScanProgress(int Percent, string Message, string Phase = "");

public sealed class ScanOptions
{
    public bool CheckWindowsUpdate { get; init; } = true;
    public bool CheckCatalog { get; init; } = true;
    public int MaxCatalogDevices { get; init; } = 90;
}

public sealed class ScanResult
{
    public required IReadOnlyList<DeviceDriver> Devices { get; init; }
    public DateTime StartedAt { get; init; } = DateTime.Now;
    public TimeSpan Duration { get; init; }
    public int WindowsUpdateCount { get; init; }
    public int CatalogChecked { get; init; }
    public string? Warning { get; init; }

    public int OutdatedCount => Devices.Count(d => d.HasUpdate);
    public int UpToDateCount => Devices.Count(d => !d.HasUpdate && !d.IsUnknown);
    public int UnknownCount => Devices.Count(d => d.IsUnknown);
    public int AttentionCount => OutdatedCount + UnknownCount;
}

public sealed class PlanItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "catalog"; // catalog | wua
    public string? WuaUpdateId { get; set; }
    public string? InfPath { get; set; }
    public string? PackageDir { get; set; }
    public string? NewVersion { get; set; }
}

public sealed class InstallPlan
{
    public PlanKind Kind { get; set; } = PlanKind.Install;
    public bool CreateRestorePoint { get; set; }
    public string? TargetDir { get; set; }
    public List<PlanItem> Items { get; set; } = [];
}

public enum PlanKind
{
    Install,
    Backup,
    Restore
}

public sealed class PlanStatus
{
    public int Index { get; set; }
    public int Total { get; set; }
    public string State { get; set; } = "running";
    public string Message { get; set; } = string.Empty;
    public string? Name { get; set; }
    public double Percent { get; set; }
}

public sealed class PlanItemResult
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Success { get; set; }
    public bool RebootRequired { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class PlanResult
{
    public bool Success { get; set; }
    public bool RebootRequired { get; set; }
    public string? Error { get; set; }
    public List<PlanItemResult> Items { get; set; } = [];
}

public sealed class CatalogDriver
{
    public string UpdateId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public DateTime? VersionDate { get; init; }
    public DateTime LastUpdated { get; init; }
    public long SizeBytes { get; init; }
    public string DownloadUrl { get; init; } = string.Empty;
    public string Sha256Base64 { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public string DeviceClass { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public List<string> HardwareIds { get; init; } = [];
}
