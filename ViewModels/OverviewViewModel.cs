using System.Collections.ObjectModel;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Views;

namespace TweakPal.ViewModels;

public sealed class OverviewViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public OverviewViewModel(MainViewModel main)
    {
        _main = main;
        OpenSectionCommand = new RelayCommand(OpenSection);
    }

    public RelayCommand OpenSectionCommand { get; }

    public string Eyebrow => IsScanning
        ? "SCAN IN PROGRESS"
        : _main.OutdatedCount > 0 ? "DRIVERS NEED ATTENTION" : "SYSTEM HEALTH";

    public string Headline => IsScanning
        ? "Scanning your PC…"
        : !_main.HasScanned
            ? "Scan your PC for outdated drivers"
            : _main.OutdatedCount > 0
                ? $"{_main.OutdatedCount} driver update{(_main.OutdatedCount == 1 ? "" : "s")} available"
                : "Your drivers are up to date";

    public string HeadlineDetail => IsScanning
        ? "Checking Windows Update and the Microsoft Update Catalog for newer, signed driver packages."
        : !_main.HasScanned
            ? "TweakPal compares every device on this PC with Windows Update and the Microsoft Update Catalog."
            : _main.OutdatedCount > 0
                ? "Newer, vendor-signed drivers are available. Installing them can improve stability, performance and security."
                : "Every device is running the newest driver published for this version of Windows.";

    public string GaugeBig => _main.GaugeBig;
    public string GaugeUnit => _main.GaugeUnit;
    public string GaugeLabel => _main.GaugeLabel;
    public double GaugeValue => _main.GaugeValue;
    public bool IsScanning => _main.IsScanning;
    public bool IsBusy => _main.IsBusy;
    public string ScanCtaText => _main.ScanCtaText;
    public string ScanMessage => _main.ScanMessage;
    public string StatusText => _main.StatusText;
    public string LastScanText => _main.LastScanText;
    public string LastScanDurationText => _main.LastScanDurationText;
    public string DeviceCountText => _main.DeviceCountText;
    public string SourceText => _main.SourceText;

    public int OutdatedCount => _main.OutdatedCount;
    public int UpToDateCount => _main.UpToDateCount;
    public int UnknownCount => _main.UnknownCount;
    public int DeviceCount => _main.DeviceCount;
    public bool HasDevices => DeviceCount > 0;
    public bool HasUpdates => _main.OutdatedCount > 0;

    public string UpdatesSubtitle => !_main.HasScanned
        ? "Run a scan to see available driver updates"
        : _main.OutdatedCount > 0
            ? $"{_main.OutdatedCount} package{(_main.OutdatedCount == 1 ? "" : "s")} ready to install"
            : "Nothing to install";

    public bool HasScanned => _main.HasScanned;

    public string EmptyUpdatesTitle => IsScanning
        ? "Scanning your devices…"
        : !_main.HasScanned ? "No scan yet" : "Nothing to install";

    public string EmptyUpdatesDetail => IsScanning
        ? _main.ScanMessage
        : !_main.HasScanned
            ? "Run a scan to see which devices have newer drivers."
            : "Your device drivers match the newest packages Microsoft publishes.";

    public bool ShowScanNowButton => !_main.HasScanned && !IsScanning;

    public ObservableCollection<DeviceDriver> TopUpdates => _main.TopUpdates;

    public RelayCommand ScanCommand => _main.ScanCommand;
    public RelayCommand UpdateAllCommand => _main.UpdateAllCommand;
    public RelayCommand UpdateOneCommand => _main.UpdateOneCommand;
    public RelayCommand ViewDriversCommand => _main.ViewDriversCommand;

    public string Os => _main.PcInfo.Os;
    public string Cpu => _main.PcInfo.Cpu;
    public string Gpu => _main.PcInfo.Gpu;
    public string Memory => _main.PcInfo.Memory;
    public string Board => _main.PcInfo.Board;
    public string Model => _main.PcInfo.Model;
    public string Uptime => _main.PcInfo.Uptime;
    public string Disk => _main.PcInfo.Disk;
    public string ComputerName => _main.PcInfo.ComputerName;
    public bool IsElevated => _main.IsElevated;
    public string AccountLabel => _main.AccountLabel;
    public string AppVersion => _main.AppVersion;
    public int HealthScore => _main.HealthScore;
    public string HealthLabel => _main.HealthLabel;
    public string HealthDetail => _main.HealthDetail;

    public string HealthHeadline => IsScanning
        ? "Scanning your PC…"
        : HasVolumeIssues ? HealthIssueHeadline
        : HealthScore >= 85 ? "Your PC is in excellent shape"
        : HealthScore >= 70 ? "Your PC is in good shape"
        : HealthScore >= 50 ? "A few things need attention"
        : "Your PC needs attention";

    public int VolumeIssueCount => _main.Tools.Hardware.Volumes.Count(v => v.IsWarning);
    public bool HasVolumeIssues => VolumeIssueCount > 0;

    private string HealthIssueHeadline => VolumeIssueCount == 1
        ? "A drive needs your attention"
        : $"{VolumeIssueCount} drives need attention";

    public string VolumeIssueTitle
    {
        get
        {
            var issues = _main.Tools.Hardware.Volumes.Where(v => v.IsWarning).ToList();
            if (issues.Count == 0) return string.Empty;
            return issues.Count == 1 ? issues[0].Title : $"{issues.Count} drives need attention";
        }
    }

    public string VolumeIssueDetail
    {
        get
        {
            var issues = _main.Tools.Hardware.Volumes.Where(v => v.IsWarning).ToList();
            if (issues.Count == 0) return string.Empty;

            if (issues.Count == 1)
                return issues[0].StatusText.Length > 0 ? issues[0].StatusText : "Volume health warning";

            return string.Join("  ·  ", issues.Select(v =>
                $"{v.DriveLetter}: {(v.StatusText.Length > 0 ? v.StatusText : "health warning")}"));
        }
    }

    public string VolumeIssueToolTip => HasVolumeIssues
        ? $"{VolumeIssueTitle}\n{VolumeIssueDetail}\nOpen the repair dialog to check or fix this drive."
        : string.Empty;

    public string HealthSummary
    {
        get
        {
            var parts = new List<string>();

            if (OutdatedCount > 0)
                parts.Add($"{OutdatedCount} driver update{(OutdatedCount == 1 ? "" : "s")}");

            if (_main.Cleaner.HasAnalyzed && _main.Cleaner.TotalMeasuredBytes > 0)
                parts.Add($"{Fmt.Bytes(_main.Cleaner.TotalMeasuredBytes)} reclaimable");

            if (_main.Tools.Startup.EnabledCount > 0)
                parts.Add($"{_main.Tools.Startup.EnabledCount} startup item{(_main.Tools.Startup.EnabledCount == 1 ? "" : "s")}");

            if (_main.Tools.Security.IssueCount > 0)
                parts.Add($"{_main.Tools.Security.IssueCount} security warning{(_main.Tools.Security.IssueCount == 1 ? "" : "s")}");

            if (_main.PcInfo.DiskFreeBytes > 0)
                parts.Add($"{Fmt.Bytes(_main.PcInfo.DiskFreeBytes)} free");

            return parts.Count > 0
                ? string.Join("  ·  ", parts)
                : "Run a driver scan or cleaner analysis to see what needs attention.";
        }
    }

    public string DriverUpdatesValue => DriverScanPending
        ? "—"
        : OutdatedCount.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public string DriverUpdatesDetail => DriverScanPending
        ? "scan to check"
        : OutdatedCount == 0 ? "all drivers current" : "updates available";

    private bool DriverScanPending => !_main.HasScanned && _main.DeviceCount == 0;

    public string SoftwareUpdatesValue => _main.Tools.Updates.IsLoaded
        ? _main.Tools.Updates.Updates.Count.ToString(System.Globalization.CultureInfo.CurrentCulture)
        : "Check";
    public string SoftwareUpdatesDetail => _main.Tools.Updates.IsLoaded ? "updates available" : "open to check";

    public string JunkValue => _main.Cleaner.HasAnalyzed ? Fmt.Bytes(_main.Cleaner.TotalMeasuredBytes) : "—";
    public string JunkDetail => _main.Cleaner.HasAnalyzed ? "reclaimable" : "open cleaner";

    public string StartupValue => _main.Tools.Startup.EnabledCount.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public string StartupDetail => "enabled items";

    public string StorageValue => Fmt.Bytes(_main.PcInfo.DiskFreeBytes);
    public string StorageDetail => $"{_main.PcInfo.DiskCount} drive{(_main.PcInfo.DiskCount == 1 ? "" : "s")}";

    public string CleanerSummary => _main.Cleaner.HasAnalyzed
        ? $"{Fmt.Bytes(_main.Cleaner.TotalMeasuredBytes)} reclaimable"
        : "Analyze junk and caches";

    public string StartupSummary => $"{_main.Tools.Startup.EnabledCount} enabled · {_main.Tools.Startup.TotalCount} total";
    public string ProgramsSummary => $"{_main.Tools.Programs.Programs.Count} installed";

    public string UpdatesSummary => _main.Tools.Updates.IsLoaded
        ? $"{_main.Tools.Updates.Updates.Count} available"
        : "Check installed apps";

    public string StorageSummary => $"{Fmt.Bytes(_main.PcInfo.DiskFreeBytes)} free · {_main.PcInfo.DiskCount} drives";
    public string HardwareSummary => _main.Tools.Hardware.IsLoaded
        ? HasVolumeIssues
            ? VolumeIssueCount == 1
                ? "1 volume needs attention"
                : $"{VolumeIssueCount} volumes need attention"
            : $"{_main.Tools.Hardware.Disks.Count} disks · {_main.Tools.Hardware.Volumes.Count} volumes"
        : "Disk health & battery";

    public string PerformanceSummary => "CPU, memory, network";
    public string RestoreSummary => "System Restore points";
    public string BackupSummary => _main.Backup.BackupCountText;
    public string SettingsSummary => "Themes & updates";

    private void OpenSection(object? parameter)
    {
        switch (parameter as string)
        {
            case "Drivers":
                _main.SelectedPage = _main.DriversPage;
                break;
            case "Cleaner":
                _main.SelectedPage = _main.NavPages.First(p => p.Title == "Cleaner");
                break;
            case "Storage":
                _main.SelectedPage = _main.StoragePage;
                _main.Tools.Storage.SetSection(StorageSection.Analyze);
                break;
            case "Hardware":
            case "Disks":
                _main.SelectedPage = _main.StoragePage;
                _main.Tools.Storage.SetSection(StorageSection.Disks);
                break;
            case "RepairDisks":
            {
                _main.SelectedPage = _main.StoragePage;
                _main.Tools.Storage.SetSection(StorageSection.Repair);

                var volume = _main.Tools.Hardware.Volumes.FirstOrDefault(v => v.IsWarning);
                if (volume is not null)
                {
                    DriveRepairDialog.Show(Application.Current?.MainWindow, volume,
                        () => _main.Tools.Hardware.RefreshCommand.Execute(null));
                }

                break;
            }
            case "Repair":
                _main.SelectedPage = _main.StoragePage;
                _main.Tools.Storage.SetSection(StorageSection.Repair);
                break;
            case "Battery":
                _main.OpenTool("Battery");
                break;
            case "Backup":
                _main.OpenTool("Backup");
                break;
            case "Settings":
                _main.SelectedPage = _main.NavPages.First(p => p.Title == "Settings");
                break;
            case "Tools":
                _main.SelectedPage = _main.ToolsPage;
                break;
            case { } title:
                _main.OpenTool(title);
                break;
        }
    }

    public void Refresh() => OnPropertyChanged(string.Empty);
}
