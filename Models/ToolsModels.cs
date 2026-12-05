using System.Globalization;
using TweakPal.Infrastructure;

namespace TweakPal.Models;

// ---------------------------------------------------------------- startup

public enum StartupKind
{
    HkcuRun,
    HkcuRunOnce,
    HklmRun,
    HklmRunOnce,
    UserStartupFolder,
    CommonStartupFolder
}

public sealed class StartupEntry : ObservableObject
{
    private bool _isEnabled = true;

    public string Name { get; init; } = string.Empty;
    public string Command { get; init; } = string.Empty;
    public StartupKind Kind { get; init; }
    public string? ValueName { get; init; }
    public string? FilePath { get; init; }

    public bool IsMachine => Kind is StartupKind.HklmRun or StartupKind.HklmRunOnce or StartupKind.CommonStartupFolder;
    public bool RequiresAdmin => IsMachine;
    public bool CanToggle => !RequiresAdmin;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!Set(ref _isEnabled, value)) return;
            OnPropertyChanged(nameof(ToggleText));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(SourceDisplay));
        }
    }

    public string ToggleText => RequiresAdmin ? "Admin only" : IsEnabled ? "Disable" : "Enable";
    public string StatusText => IsEnabled ? "Enabled" : "Disabled";
    public string ScopeText => IsMachine ? "All users" : "Current user";
    public string SourceDisplay => Kind switch
    {
        StartupKind.HkcuRun => IsEnabled ? "HKCU · Run" : "HKCU · Run · disabled",
        StartupKind.HkcuRunOnce => IsEnabled ? "HKCU · RunOnce" : "HKCU · RunOnce · disabled",
        StartupKind.HklmRun => "HKLM · Run",
        StartupKind.HklmRunOnce => "HKLM · RunOnce",
        StartupKind.UserStartupFolder => IsEnabled ? "Startup folder" : "Startup folder · disabled",
        StartupKind.CommonStartupFolder => "Common startup",
        _ => "Startup"
    };

    public string CommandDisplay => Command.Length > 110 ? Command[..107] + "…" : Command;
}

// ---------------------------------------------------------------- programs

public sealed class InstalledProgram
{
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string Publisher { get; init; } = string.Empty;
    public string InstallLocation { get; init; } = string.Empty;
    public string UninstallString { get; init; } = string.Empty;
    public string QuietUninstallString { get; init; } = string.Empty;
    public string RegistryPath { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public DateTime? InstallDate { get; init; }
    public bool IsMachine { get; init; }

    public string VersionText => string.IsNullOrWhiteSpace(Version) ? "—" : Version;
    public string PublisherText => string.IsNullOrWhiteSpace(Publisher) ? "Unknown publisher" : Publisher;
    public string SizeText => SizeBytes > 0 ? Fmt.Bytes(SizeBytes) : "—";
    public string InstallDateText => InstallDate?.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) ?? "—";
    public string ScopeText => IsMachine ? "All users" : "Current user";
    public bool CanUninstall => !string.IsNullOrWhiteSpace(UninstallString);

    public string MetaText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Publisher)) parts.Add(Publisher);
            if (!string.IsNullOrWhiteSpace(Version)) parts.Add(Version);
            if (SizeBytes > 0) parts.Add(Fmt.Bytes(SizeBytes));
            if (InstallDate is not null) parts.Add(InstallDate.Value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture));
            return parts.Count > 0 ? string.Join("  ·  ", parts) : "No metadata available";
        }
    }
}

// ---------------------------------------------------------------- storage

public sealed class StorageFolderRow
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public int FileCount { get; init; }
    public double Percent { get; init; }

    public string SizeText => Fmt.Bytes(SizeBytes);
    public string CountText => $"{FileCount:N0} files";
    public string PercentText => $"{Percent:0.0}%";
}

public sealed class StorageFileRow
{
    public string Name { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public DateTime? Modified { get; init; }

    public string SizeText => Fmt.Bytes(SizeBytes);
    public string ModifiedText => Modified?.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) ?? "—";
    public string Folder => Path.GetDirectoryName(FullPath) ?? string.Empty;
}

public sealed class DuplicateGroup
{
    public long SizeBytes { get; init; }
    public List<StorageFileRow> Files { get; init; } = [];

    public long WastedBytes => SizeBytes * Math.Max(0, Files.Count - 1);
    public string Title => $"{Files.Count} copies of {Fmt.Bytes(SizeBytes)}";
    public string WastedText => $"{Fmt.Bytes(WastedBytes)} recoverable";
}

public sealed record StorageProgress(int Percent, string Message);

public sealed class FolderScanResult
{
    public List<StorageFolderRow> Folders { get; init; } = [];
    public long TotalBytes { get; init; }
    public long RootBytes { get; init; }
    public int RootFiles { get; init; }
    public TimeSpan Duration { get; init; }
}

// ---------------------------------------------------------------- performance

public sealed class ProcessUsage
{
    public int Pid { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public double CpuPercent { get; init; }
    public long MemoryBytes { get; init; }

    public bool HasPath => Path.Length > 0;
    public string CpuText => $"{CpuPercent:0.0}%";
    public string MemoryText => Fmt.Bytes(MemoryBytes);
}

public sealed class PerformanceSnapshot
{
    public double CpuPercent { get; init; }
    public double MemoryPercent { get; init; }
    public ulong MemoryUsedBytes { get; init; }
    public ulong MemoryTotalBytes { get; init; }
    public long DiskFreeBytes { get; init; }
    public long DiskTotalBytes { get; init; }
    public double DiskFreePercent { get; init; }
    public double NetworkDownBps { get; init; }
    public double NetworkUpBps { get; init; }
    public List<ProcessUsage> Processes { get; init; } = [];
}

// ---------------------------------------------------------------- history & health

public sealed class DriverHistoryEntry
{
    public DateTime TimestampUtc { get; init; }
    public string Device { get; init; } = string.Empty;
    public string OldVersion { get; init; } = string.Empty;
    public string NewVersion { get; init; } = string.Empty;
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;

    public string WhenText => TimestampUtc.ToLocalTime().ToString("MMM d, yyyy HH:mm", CultureInfo.CurrentCulture);
    public string VersionText => $"{OldVersion}  →  {NewVersion}";
    public string ResultText => Success ? "Installed" : "Failed";
}

public sealed record HealthResult(
    int Score,
    string Label,
    int DriverScore,
    int JunkScore,
    int StartupScore,
    int StorageScore,
    long JunkBytes,
    int StartupCount,
    double FreePercent);

public enum UninstallChoice
{
    Cancel,
    Automatic,
    Manual
}

// ---------------------------------------------------------------- winget updates

public enum WingetUpdateState
{
    Idle,
    Queued,
    Running,
    Done,
    Failed
}

public sealed class WingetUpdate : ObservableObject
{
    private bool _isSelected = true;
    private WingetUpdateState _state = WingetUpdateState.Idle;
    private string _message = string.Empty;

    public string Name { get; init; } = string.Empty;
    public string Id { get; init; } = string.Empty;
    public string CurrentVersion { get; init; } = string.Empty;
    public string AvailableVersion { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;

    public string VersionText => $"{CurrentVersion}  →  {AvailableVersion}";
    public string SourceText => string.IsNullOrWhiteSpace(Source) ? "winget" : Source;
    public string PackageId => Id;

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public WingetUpdateState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsDone));
            OnPropertyChanged(nameof(IsFailed));
            OnPropertyChanged(nameof(ShowState));
            OnPropertyChanged(nameof(CanSelect));
            OnPropertyChanged(nameof(StateText));
        }
    }

    public string Message
    {
        get => _message;
        set => Set(ref _message, value);
    }

    public bool IsBusy => State is WingetUpdateState.Queued or WingetUpdateState.Running;
    public bool IsDone => State == WingetUpdateState.Done;
    public bool IsFailed => State == WingetUpdateState.Failed;
    public bool ShowState => State != WingetUpdateState.Idle;
    public bool CanSelect => State != WingetUpdateState.Done && !IsBusy;

    public string StateText => State switch
    {
        WingetUpdateState.Queued => "Queued",
        WingetUpdateState.Running => "Updating…",
        WingetUpdateState.Done => "Updated",
        WingetUpdateState.Failed => "Failed",
        _ => string.Empty
    };
}

// ---------------------------------------------------------------- system restore

public sealed class RestorePointRow
{
    public int SequenceNumber { get; init; }
    public string Description { get; init; } = string.Empty;
    public DateTime CreationTimeUtc { get; init; }
    public int RestorePointType { get; init; }

    public string SequenceText => $"#{SequenceNumber}";
    public string WhenText => CreationTimeUtc.ToLocalTime().ToString("MMM d, yyyy HH:mm", CultureInfo.CurrentCulture);
    public string AgeText => Fmt.Ago(CreationTimeUtc.ToLocalTime());
    public string DescriptionText => string.IsNullOrWhiteSpace(Description) ? "Unnamed restore point" : Description;

    public string TypeText => RestorePointType switch
    {
        0 => "Application install",
        1 => "Application uninstall",
        2 => "Desktop setting",
        3 => "Accessibility setting",
        4 => "OE setting",
        5 => "Application run",
        6 => "System restore",
        7 => "Checkpoint",
        8 => "Windows shutdown",
        9 => "Windows boot",
        10 => "Driver install",
        11 => "First run",
        12 => "Settings change",
        13 => "Cancelled operation",
        14 => "Backup recovery",
        16 => "Manual checkpoint",
        17 => "Windows update",
        18 => "Critical update",
        _ => "Restore point"
    };
}

public sealed record RestoreSnapshot(
    List<RestorePointRow> Points,
    long ShadowUsedBytes,
    long ShadowMaxBytes,
    string? Error,
    bool NeedsElevation)
{
    public static RestoreSnapshot Empty(string? error, bool needsElevation)
        => new([], 0, 0, error, needsElevation);
}

public sealed record RestoreActionResult(bool Success, string Message, RestoreSnapshot? Snapshot);

public sealed record RestoreHelperResult(bool Success, string Message, RestoreSnapshot? Snapshot);

// ---------------------------------------------------------------- hardware health

public sealed class PhysicalDiskRow
{
    public string Name { get; init; } = string.Empty;
    public string MediaType { get; init; } = string.Empty;
    public string BusType { get; init; } = string.Empty;
    public string HealthStatus { get; init; } = string.Empty;
    public string OperationalStatus { get; init; } = string.Empty;
    public string SerialNumber { get; init; } = string.Empty;
    public string DriveLetters { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public int? TemperatureC { get; init; }
    public int? WearPercent { get; init; }
    public int? PowerOnHours { get; init; }
    public long? ReadErrors { get; init; }
    public long? WriteErrors { get; init; }

    public string SizeText => Fmt.Bytes(SizeBytes);
    public string VolumeChipText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DriveLetters)) return "No drive letter";
            var parts = DriveLetters.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return parts.Length <= 3 ? DriveLetters : string.Join(", ", parts.Take(3)) + "…";
        }
    }

    public string VolumeChipToolTip => string.IsNullOrWhiteSpace(DriveLetters)
        ? "This disk has no mounted drive letter"
        : $"Volumes on this disk: {DriveLetters}";

    public string MediaText => string.IsNullOrWhiteSpace(MediaType) || MediaType.Equals("Unspecified", StringComparison.OrdinalIgnoreCase)
        ? "Disk"
        : MediaType;

    public string MetaText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(MediaText)) parts.Add(MediaText);
            if (!string.IsNullOrWhiteSpace(BusType) && !BusType.Equals("Unspecified", StringComparison.OrdinalIgnoreCase))
                parts.Add(BusType);
            if (!string.IsNullOrWhiteSpace(SerialNumber)) parts.Add(SerialNumber);
            return string.Join("  ·  ", parts);
        }
    }

    public bool IsHealthy => HealthStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase);

    public bool HasSmart => TemperatureC is not null || WearPercent is not null || PowerOnHours is not null
                            || ReadErrors is not null || WriteErrors is not null;

    public string SmartText
    {
        get
        {
            var parts = new List<string>();
            if (TemperatureC is not null) parts.Add($"{TemperatureC} °C");
            if (WearPercent is not null) parts.Add($"{WearPercent}% wear");
            if (PowerOnHours is not null) parts.Add($"{PowerOnHours:N0} h");
            if (ReadErrors is not null && ReadErrors > 0) parts.Add($"{ReadErrors:N0} read errors");
            if (WriteErrors is not null && WriteErrors > 0) parts.Add($"{WriteErrors:N0} write errors");
            return parts.Count > 0 ? string.Join("  ·  ", parts) : "SMART counters unavailable";
        }
    }

    public string StatusText => string.IsNullOrWhiteSpace(OperationalStatus)
        ? HealthStatus
        : $"{HealthStatus}  ·  {OperationalStatus}";
}

public sealed class VolumeRow
{
    public string DriveLetter { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string FileSystem { get; init; } = string.Empty;
    public string HealthStatus { get; init; } = string.Empty;
    public string OperationalStatus { get; init; } = string.Empty;
    public long TotalBytes { get; init; }
    public long FreeBytes { get; init; }

    public string Title => string.IsNullOrWhiteSpace(Label)
        ? $"{DriveLetter}:"
        : $"{DriveLetter}:  {Label}";

    public string SizeText => Fmt.Bytes(TotalBytes);
    public string FreeText => $"{Fmt.Bytes(FreeBytes)} free";
    public double UsagePercent => TotalBytes <= 0 ? 0 : 100.0 * (TotalBytes - FreeBytes) / TotalBytes;
    public string UsageText => $"{Fmt.Bytes(Math.Max(0, TotalBytes - FreeBytes))} used of {Fmt.Bytes(TotalBytes)}";

    /// <summary>Windows' operational status, shown only when it is not plain "OK".</summary>
    public string StatusText =>
        OperationalStatus.Length > 0 && !OperationalStatus.Equals("OK", StringComparison.OrdinalIgnoreCase)
            ? OperationalStatus
            : string.Empty;

    public string HealthChipText => StatusText.Length > 0 ? StatusText : "Health warning";
    public bool HasStatus => StatusText.Length > 0;
    public bool IsLow => UsagePercent >= 90;
    public bool IsWarning => HealthStatus.Equals("Warning", StringComparison.OrdinalIgnoreCase)
                             || HealthStatus.Equals("Unhealthy", StringComparison.OrdinalIgnoreCase);
    public bool IsCritical => IsWarning || UsagePercent >= 95;
    public bool CanOptimize => !IsWarning;
}

public sealed class BatteryRow
{
    public bool Present { get; init; }
    public string Name { get; init; } = string.Empty;
    public int? ChargePercent { get; init; }
    public int? BatteryStatus { get; init; }
    public int? DesignCapacityMWh { get; init; }
    public int? FullCapacityMWh { get; init; }
    public int? CycleCount { get; init; }

    public string ChargeText => ChargePercent is null ? "—" : $"{ChargePercent}%";
    public string StatusText => BatteryStatus switch
    {
        1 => "Discharging",
        2 => "On AC power",
        3 => "Fully charged",
        4 => "Low",
        5 => "Critical",
        6 or 7 or 8 or 9 => "Charging",
        11 => "Partially charged",
        _ => Present ? "Battery present" : "No battery"
    };

    public double? HealthPercent
    {
        get
        {
            if (DesignCapacityMWh is null or <= 0 || FullCapacityMWh is null or <= 0) return null;
            return Math.Clamp(100.0 * FullCapacityMWh.Value / DesignCapacityMWh.Value, 0, 150);
        }
    }

    public string HealthText => HealthPercent is null
        ? "Unknown"
        : $"{HealthPercent:0}%  ·  {(HealthPercent >= 80 ? "Good" : HealthPercent >= 60 ? "Fair" : "Replace")}";

    public string DesignText => CapacityText(DesignCapacityMWh);
    public string FullText => CapacityText(FullCapacityMWh);
    public string CycleText => CycleCount is null or < 0 ? "—" : $"{CycleCount:N0}";
    public string NameText => string.IsNullOrWhiteSpace(Name) ? "Battery" : Name;

    private static string CapacityText(int? mWh)
        => mWh is null or <= 0 ? "—" : $"{(mWh.Value / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)} Wh";
}

public sealed record HardwareSnapshot(
    List<PhysicalDiskRow> Disks,
    List<VolumeRow> Volumes,
    BatteryRow Battery,
    string? Error);
