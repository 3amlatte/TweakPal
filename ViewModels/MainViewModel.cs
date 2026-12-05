using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using Microsoft.Win32;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly ScanService _scanService = new();
    private readonly CatalogService _catalogService = new();
    private readonly HealthService _healthService = new();
    private readonly DriverHistoryService _driverHistory = new();

    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _updateCts;
    private bool _isScanning;
    private bool _isBusy;
    private double _scanProgress;
    private string _scanMessage = "Ready to scan";
    private NavPage? _selectedPage;
    private SystemInfo _pcInfo = new();
    private bool _hasScanned;
    private bool _hasInitialized;
    private string _statusText = "Ready to scan";
    private bool _isOverlayVisible;
    private string _overlayTitle = "Updating drivers";
    private string _overlaySubtitle = string.Empty;
    private double _overlayProgress;
    private bool _updateFinished;
    private bool _overlayCanCancel = true;
    private bool _rebootRequired;
    private string? _lastError;
    private TimeSpan _lastScanDuration;
    private int _healthScore = 50;
    private string _healthLabel = "Checking…";
    private string _healthDetail = string.Empty;

    public MainViewModel(AppSettings settings)
    {
        Settings = settings;
        Overview = new OverviewViewModel(this);
        Drivers = new DriversViewModel(this);
        Cleaner = new CleanerViewModel(settings);
        Tools = new ToolsViewModel();
        Tools.Storage.Hardware = Tools.Hardware;
        Backup = new BackupViewModel();
        Drivers.Backup = Backup;
        SettingsPage = new SettingsViewModel(settings, OnSettingsChanged);

        NavPages =
        [
            new NavPage("Overview", "\uE80F", Overview),
            new NavPage("Drivers", "\uE7F4", Drivers),
            new NavPage("Cleaner", "\uE74D", Cleaner),
            new NavPage("Storage", "\uEDA2", Tools.Storage),
            new NavPage("Tools", "\uE950", Tools),
            new NavPage("Settings", "\uE713", SettingsPage)
        ];

        DriversPage = NavPages[1];
        StoragePage = NavPages[3];
        ToolsPage = NavPages[4];
        SelectedPage = NavPages[0];

        PcInfo = SystemInfo.Collect();

        Cleaner.PropertyChanged += OnCleanerChanged;
        Tools.Startup.Changed += RefreshHealth;
        Tools.Hardware.PropertyChanged += OnHardwareChanged;
        Tools.Security.PropertyChanged += OnSecurityChanged;

        ScanCommand = new RelayCommand(() => ScanAsync(), () => !IsScanning && !IsBusy);
        UpdateAllCommand = new RelayCommand(
            () => UpdateDevicesAsync(Devices.Where(d => d.HasUpdate).ToList()),
            () => !IsScanning && !IsBusy && Devices.Any(d => d.HasUpdate));
        UpdateSelectedCommand = new RelayCommand(
            () => UpdateDevicesAsync(Devices.Where(d => d.HasUpdate && d.IsSelected).ToList()),
            () => !IsScanning && !IsBusy && Drivers.SelectedCount > 0);
        UpdateOneCommand = new RelayCommand(
            async parameter =>
            {
                if (parameter is DeviceDriver device && device.HasUpdate)
                    await UpdateDevicesAsync([device]);
            },
            _ => !IsScanning && !IsBusy);
        CancelUpdateCommand = new RelayCommand(
            () =>
            {
                _updateCts?.Cancel();
                OverlayCanCancel = false;
                OverlaySubtitle = "Cancelling…";
            },
            () => IsBusy);
        CloseOverlayCommand = new RelayCommand(CloseOverlay, () => !IsBusy);
        ViewDriversCommand = new RelayCommand(() =>
        {
            if (DriversPage is not null) SelectedPage = DriversPage;
        });
        NavigateCommand = new RelayCommand(parameter =>
        {
            if (parameter is not string title) return;
            var page = NavPages.FirstOrDefault(p => p.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
            if (page is not null) SelectedPage = page;
        });
        ExportHtmlCommand = new RelayCommand(() => ExportReport(html: true));
        ExportJsonCommand = new RelayCommand(() => ExportReport(html: false));

        IsElevated = ElevationService.IsElevated;
    }

    // ------------------------------------------------------------- services/state
    public AppSettings Settings { get; }
    public OverviewViewModel Overview { get; }
    public DriversViewModel Drivers { get; }
    public CleanerViewModel Cleaner { get; }
    public ToolsViewModel Tools { get; }
    public BackupViewModel Backup { get; }
    public SettingsViewModel SettingsPage { get; }
    public ObservableCollection<NavPage> NavPages { get; }
    public NavPage DriversPage { get; }
    public NavPage StoragePage { get; }
    public NavPage ToolsPage { get; }

    public int HealthScore
    {
        get => _healthScore;
        private set => Set(ref _healthScore, value);
    }

    public string HealthLabel
    {
        get => _healthLabel;
        private set => Set(ref _healthLabel, value);
    }

    public string HealthDetail
    {
        get => _healthDetail;
        private set => Set(ref _healthDetail, value);
    }

    public ObservableCollection<DeviceDriver> Devices { get; } = [];
    public ObservableCollection<DeviceDriver> TopUpdates { get; } = [];
    public ObservableCollection<UpdateItemViewModel> UpdateItems { get; } = [];

    public RelayCommand ScanCommand { get; }
    public RelayCommand UpdateAllCommand { get; }
    public RelayCommand UpdateSelectedCommand { get; }
    public RelayCommand UpdateOneCommand { get; }
    public RelayCommand CancelUpdateCommand { get; }
    public RelayCommand CloseOverlayCommand { get; }
    public RelayCommand ViewDriversCommand { get; }
    public RelayCommand NavigateCommand { get; }
    public RelayCommand ExportHtmlCommand { get; }
    public RelayCommand ExportJsonCommand { get; }

    public bool IsElevated { get; }
    public string AccountLabel => IsElevated ? "Administrator" : "Standard user";
    public string AppVersion => AppInfo.VersionText;

    public NavPage? SelectedPage
    {
        get => _selectedPage;
        set
        {
            if (!Set(ref _selectedPage, value)) return;
            OnPropertyChanged(nameof(CurrentPage));
            if (ReferenceEquals(value, DriversPage)) Drivers.RefreshFilter();

            if (ReferenceEquals(value, StoragePage))
            {
                if (Tools.Storage.IsRepairMode) Tools.Hardware.RefreshRepairStatus();
                else Tools.Hardware.RefreshIfStale(TimeSpan.FromSeconds(30));
            }

            if (ReferenceEquals(value, ToolsPage))
            {
                Tools.OnActivated();
            }
            else
            {
                Tools.Performance.Stop();
            }

            if (value?.Title == "Overview") Overview.Refresh();
        }
    }

    public void OpenTool(string title)
    {
        if (title.Equals("Storage", StringComparison.OrdinalIgnoreCase))
        {
            SelectedPage = StoragePage;
            Tools.Storage.SetSection(StorageSection.Analyze);
            return;
        }

        if (title.Equals("Hardware", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Disks", StringComparison.OrdinalIgnoreCase))
        {
            SelectedPage = StoragePage;
            Tools.Storage.SetSection(StorageSection.Disks);
            return;
        }

        if (title.Equals("Repair", StringComparison.OrdinalIgnoreCase))
        {
            SelectedPage = StoragePage;
            Tools.Storage.SetSection(StorageSection.Repair);
            return;
        }

        if (title.Equals("Backup", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Backups", StringComparison.OrdinalIgnoreCase))
        {
            SelectedPage = DriversPage;
            Drivers.SetSection(DriversSection.Backup);
            return;
        }

        var tab = Tools.Tabs.FirstOrDefault(t => t.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
        if (tab is not null) Tools.SelectedTab = tab;
        SelectedPage = ToolsPage;
    }

    public object? CurrentPage => SelectedPage?.Content;

    private void ExportReport(bool html)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export TweakPal report",
            Filter = html ? "HTML report|*.html" : "JSON report|*.json",
            FileName = $"TweakPal-report-{DateTime.Now:yyyyMMdd-HHmm}.{(html ? "html" : "json")}"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var content = html ? ReportService.BuildHtml(this) : ReportService.BuildJson(this);
            File.WriteAllText(dialog.FileName, content);
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not write the report:\n\n{ex.Message}", "TweakPal",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public SystemInfo PcInfo
    {
        get => _pcInfo;
        private set => Set(ref _pcInfo, value);
    }

    public bool HasScanned
    {
        get => _hasScanned;
        private set
        {
            if (Set(ref _hasScanned, value)) OnPropertyChanged(nameof(GaugeValue));
        }
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (!Set(ref _isScanning, value)) return;
            OnPropertyChanged(nameof(CanInteract));
            OnPropertyChanged(nameof(GaugeValue));
            OnPropertyChanged(nameof(LastScanText));
            Overview?.Refresh();
            RaiseCommandStates();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(CanInteract));
            RaiseCommandStates();
        }
    }

    public bool CanInteract => !IsScanning && !IsBusy;

    public double ScanProgress
    {
        get => _scanProgress;
        private set
        {
            if (!Set(ref _scanProgress, value)) return;
            OnPropertyChanged(nameof(GaugeValue));
            OnPropertyChanged(nameof(GaugeBig));
            Overview?.Refresh();
        }
    }

    public string ScanMessage
    {
        get => _scanMessage;
        private set
        {
            if (!Set(ref _scanMessage, value)) return;
            OnPropertyChanged(nameof(GaugeLabel));
            Overview?.Refresh();
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public int OutdatedCount => Devices.Count(d => d.HasUpdate);
    public int UpToDateCount => Devices.Count(d => !d.HasUpdate && !d.IsUnknown);
    public int UnknownCount => Devices.Count(d => d.IsUnknown);
    public int DeviceCount => Devices.Count;

    public double GaugeValue => IsScanning
        ? ScanProgress
        : Devices.Count == 0
            ? 0
            : 100.0 * UpToDateCount / Math.Max(1, Devices.Count);

    public string GaugeBig => IsScanning
        ? ((int)Math.Round(ScanProgress)).ToString(CultureInfo.CurrentCulture)
        : OutdatedCount.ToString(CultureInfo.CurrentCulture);

    public string GaugeLabel => IsScanning
        ? ScanMessage
        : Devices.Count == 0
            ? "Run a scan to begin"
            : OutdatedCount == 0
                ? "all drivers are up to date"
                : OutdatedCount == 1
                    ? "driver needs updating"
                    : "drivers need updating";

    public string GaugeUnit => IsScanning ? "%" : string.Empty;

    public string ScanCtaText => IsScanning ? "SCANNING…" : HasScanned ? "SCAN AGAIN" : "SCAN NOW";

    public string LastScanText => Settings.LastScanUtc is null
        ? "Never scanned"
        : $"Last scan {Fmt.Ago(Settings.LastScanUtc.Value.ToLocalTime())}";
    public string LastScanDurationText => _lastScanDuration.TotalSeconds < 1
        ? string.Empty
        : $"Completed in {_lastScanDuration.TotalSeconds:0.0}s";

    public string DeviceCountText => DeviceCount switch
    {
        0 when Settings.LastScanUtc is not null => "Drivers not loaded",
        0 => "No devices scanned yet",
        1 => "1 device checked",
        _ => $"{DeviceCount} devices checked"
    };

    public string SourceText => Settings.CheckCatalog
        ? "Windows Update + Microsoft Update Catalog"
        : "Windows Update";

    // ------------------------------------------------------------- overlay state
    public bool IsOverlayVisible
    {
        get => _isOverlayVisible;
        private set => Set(ref _isOverlayVisible, value);
    }

    public string OverlayTitle
    {
        get => _overlayTitle;
        private set => Set(ref _overlayTitle, value);
    }

    public string OverlaySubtitle
    {
        get => _overlaySubtitle;
        private set => Set(ref _overlaySubtitle, value);
    }

    public double OverlayProgress
    {
        get => _overlayProgress;
        private set => Set(ref _overlayProgress, value);
    }

    public bool UpdateFinished
    {
        get => _updateFinished;
        private set
        {
            if (Set(ref _updateFinished, value)) OnPropertyChanged(nameof(CanCloseOverlay));
        }
    }

    public bool OverlayCanCancel
    {
        get => _overlayCanCancel;
        private set => Set(ref _overlayCanCancel, value);
    }

    public bool RebootRequired
    {
        get => _rebootRequired;
        private set => Set(ref _rebootRequired, value);
    }

    public string? LastError
    {
        get => _lastError;
        private set
        {
            if (Set(ref _lastError, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(_lastError);
    public bool CanCloseOverlay => UpdateFinished && !IsBusy;

    // ------------------------------------------------------------- lifecycle
    public async Task InitializeAsync()
    {
        if (_hasInitialized) return;
        _hasInitialized = true;
        RefreshDerived();

        // Volume health is cheap now that SMART reads are opt-in, and the Overview needs it
        // to surface drives that Windows has flagged for repair.
        _ = Tools.Hardware.EnsureLoadedAsync();
        _ = Tools.Security.EnsureLoadedAsync();

        if (Settings.ScanOnStartup) await ScanAsync();
        if (Settings.CheckForUpdatesOnStartup) _ = SettingsPage.CheckForUpdatesOnStartupAsync();
    }

    public Task ScanForRenderAsync() => ScanAsync(maxCatalogDevices: 12);

    private void OnSettingsChanged()
    {
        Settings.Save();
        Drivers.RefreshFilter();
        OnPropertyChanged(nameof(SourceText));
        Overview.Refresh();
    }

    // ------------------------------------------------------------- scanning
    public async Task ScanAsync(int maxCatalogDevices = 90)
    {
        if (IsScanning || IsBusy) return;

        IsScanning = true;
        LastError = null;
        _scanCts = new CancellationTokenSource();
        ScanProgress = 0;
        ScanMessage = "Starting scan…";
        StatusText = "Scanning for outdated drivers…";

        try
        {
            var progress = new Progress<ScanProgress>(update =>
            {
                ScanProgress = update.Percent;
                ScanMessage = update.Message;
            });

            var options = new ScanOptions
            {
                CheckCatalog = Settings.CheckCatalog,
                CheckWindowsUpdate = true,
                MaxCatalogDevices = maxCatalogDevices
            };

            var result = await _scanService.ScanAsync(options, progress, _scanCts.Token);

            Devices.Clear();
            foreach (var device in result.Devices) Devices.Add(device);
            ApplyPins();

            HasScanned = true;
            _lastScanDuration = result.Duration;
            ScanProgress = 100;
            ScanMessage = result.Warning is null ? "Scan complete" : "Scan complete with warnings";
            PcInfo = SystemInfo.Collect(result.Devices);
            Settings.LastScanUtc = result.StartedAt.ToUniversalTime();
            Settings.Save();

            var outdated = Devices.Count(d => d.HasUpdate);
            StatusText = outdated > 0
                ? $"{outdated} driver update{(outdated == 1 ? "" : "s")} available"
                : "All drivers are up to date";

            if (result.Warning is not null) AppLog.Warn($"Scan warning: {result.Warning}");
        }
        catch (OperationCanceledException)
        {
            StatusText = "Scan cancelled";
            ScanMessage = "Scan cancelled";
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            StatusText = "Scan failed";
            AppLog.Error("Scan failed", ex);
        }
        finally
        {
            IsScanning = false;
            _scanCts?.Dispose();
            _scanCts = null;
            OnPropertyChanged(nameof(LastScanDurationText));
            RefreshDerived();
        }
    }

    private void ApplyPins()
    {
        var pins = Settings.PinnedDriverVersions;
        foreach (var device in Devices)
        {
            var key = device.PinnedKey;
            key = string.IsNullOrWhiteSpace(key) ? string.Empty : key.ToUpperInvariant();
            var pinned = key.Length > 0 && pins is not null &&
                         pins.TryGetValue(key, out var version) &&
                         string.Equals(version, device.NewVersion, StringComparison.OrdinalIgnoreCase);
            device.SetPinned(pinned);
        }
    }

    public void PinDriver(DeviceDriver device)
    {
        if (!device.HasUpdate) return;
        var key = device.PinnedKey;
        if (string.IsNullOrWhiteSpace(key)) return;

        var pins = Settings.PinnedDriverVersions;
        if (pins is null)
        {
            pins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Settings.PinnedDriverVersions = pins;
        }

        pins[key.ToUpperInvariant()] = device.NewVersion;
        Settings.Save();
        device.SetPinned(true);
        RefreshDerived();
    }

    public void UnpinDriver(DeviceDriver device)
    {
        var key = device.PinnedKey;
        if (!string.IsNullOrWhiteSpace(key))
            Settings.PinnedDriverVersions?.Remove(key.ToUpperInvariant());

        Settings.Save();
        device.SetPinned(false);
        RefreshDerived();
    }

    private void RefreshDerived()
    {
        TopUpdates.Clear();
        foreach (var device in Devices.Where(d => d.HasUpdate).Take(4)) TopUpdates.Add(device);
        OnPropertyChanged(nameof(OutdatedCount));
        OnPropertyChanged(nameof(UpToDateCount));
        OnPropertyChanged(nameof(UnknownCount));
        OnPropertyChanged(nameof(DeviceCount));
        OnPropertyChanged(nameof(DeviceCountText));
        OnPropertyChanged(nameof(GaugeValue));
        OnPropertyChanged(nameof(GaugeBig));
        OnPropertyChanged(nameof(GaugeLabel));
        OnPropertyChanged(nameof(ScanCtaText));
        OnPropertyChanged(nameof(LastScanText));

        DriversPage.Badge = OutdatedCount > 0
            ? OutdatedCount.ToString(CultureInfo.CurrentCulture)
            : string.Empty;

        RefreshHealth();
        Drivers.Refresh();
        RaiseCommandStates();
    }

    public void RefreshHealth()
    {
        long free = 0;
        long total = 0;

        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(root);
            if (drive.IsReady)
            {
                free = drive.AvailableFreeSpace;
                total = drive.TotalSize;
            }
        }
        catch { /* ignore */ }

        long? junk = Cleaner.HasAnalyzed ? Cleaner.TotalMeasuredBytes : null;
        int startupCount = Tools.Startup.Entries.Count(e => e.IsEnabled);
        int volumeIssues = Tools.Hardware.Volumes.Count(v => v.IsWarning);
        int securityIssues = Tools.Security.IsLoaded ? Tools.Security.IssueCount : 0;

        var health = _healthService.Compute(DeviceCount, OutdatedCount, junk, startupCount, free, total,
            volumeIssues, securityIssues);
        HealthScore = health.Score;
        HealthLabel = health.Label;
        HealthDetail = health.JunkBytes > 0
            ? $"{Fmt.Bytes(health.JunkBytes)} reclaimable"
            : "No junk measured";

        Overview.Refresh();
    }

    private void OnCleanerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CleanerViewModel.HasAnalyzed) or nameof(CleanerViewModel.TotalMeasuredBytes))
            RefreshHealth();
    }

    private void OnHardwareChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(HardwareViewModel.IsLoaded) or nameof(HardwareViewModel.LastUpdated))
            RefreshHealth();
    }

    private void OnSecurityChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SecurityViewModel.IssueCount) or nameof(SecurityViewModel.IsLoaded))
            RefreshHealth();
    }

    private void RaiseCommandStates()
    {
        ScanCommand.RaiseCanExecuteChanged();
        UpdateAllCommand.RaiseCanExecuteChanged();
        UpdateSelectedCommand.RaiseCanExecuteChanged();
        UpdateOneCommand.RaiseCanExecuteChanged();
        CancelUpdateCommand.RaiseCanExecuteChanged();
        CloseOverlayCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanCloseOverlay));
    }

    // ------------------------------------------------------------- updates
    private async Task UpdateDevicesAsync(List<DeviceDriver> devices)
    {
        if (devices.Count == 0 || IsBusy || IsScanning) return;

        IsBusy = true;
        LastError = null;
        RebootRequired = false;
        UpdateFinished = false;
        OverlayCanCancel = true;
        UpdateItems.Clear();

        foreach (var device in devices)
        {
            UpdateItems.Add(new UpdateItemViewModel(device));
            device.UpdateState = UpdateState.Queued;
            device.UpdateMessage = string.Empty;
            device.UpdateProgress = 0;
        }

        IsOverlayVisible = true;
        OverlayTitle = devices.Count == 1 ? "Updating driver" : $"Updating {devices.Count} drivers";
        OverlaySubtitle = "Preparing driver packages…";
        OverlayProgress = 0;

        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;
        var plan = new InstallPlan { Kind = PlanKind.Install, CreateRestorePoint = Settings.CreateRestorePoint };
        var workRoot = Path.Combine(Path.GetTempPath(), "TweakPal", "packages",
            DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        int prepared = 0;

        try
        {
            foreach (var item in UpdateItems)
            {
                ct.ThrowIfCancellationRequested();

                var device = item.Device;
                item.State = "downloading";
                item.Status = device.Source == UpdateSource.Catalog ? "Downloading…" : "Preparing package…";
                device.UpdateState = UpdateState.Downloading;

                if (device.Source == UpdateSource.Catalog)
                {
                    var info = await _catalogService.GetDownloadInfoAsync(device.UpdateId, ct);
                    var directory = Path.Combine(workRoot, device.UpdateId);

                    var downloadProgress = new Progress<double>(fraction =>
                    {
                        item.Progress = fraction;
                        item.Status = $"Downloading… {fraction:P0}";
                        device.UpdateProgress = fraction;
                        OverlayProgress = (prepared + fraction) / UpdateItems.Count * 60;
                    });

                    var package = await _catalogService.DownloadAsync(info, directory, downloadProgress, ct);
                    item.Status = "Extracting…";
                    var extracted = CatalogService.Extract(package, directory, device.HardwareIds);

                    plan.Items.Add(new PlanItem
                    {
                        Id = device.InstanceId,
                        Name = device.Name,
                        Kind = "catalog",
                        InfPath = extracted.InfPath,
                        PackageDir = directory,
                        NewVersion = device.NewVersion
                    });
                }
                else
                {
                    plan.Items.Add(new PlanItem
                    {
                        Id = device.InstanceId,
                        Name = device.Name,
                        Kind = "wua",
                        WuaUpdateId = device.UpdateId,
                        NewVersion = device.NewVersion
                    });
                }

                item.State = "ready";
                item.Status = "Ready to install";
                device.UpdateState = UpdateState.Ready;

                prepared++;
                OverlayProgress = prepared / (double)UpdateItems.Count * 60;
            }

            if (plan.Items.Count == 0)
                throw new InvalidOperationException("No driver packages could be prepared.");

            OverlayCanCancel = false;
            OverlayTitle = "Installing drivers";
            OverlaySubtitle = ElevationService.IsElevated
                ? "Installing the selected drivers…"
                : "Waiting for administrator approval…";
            OverlayProgress = 60;

            var installStatus = new Progress<PlanStatus>(status =>
            {
                if (status.Message.Length > 0) OverlaySubtitle = status.Message;

                if (status.Total > 0 && status.Index > 0)
                {
                    OverlayProgress = 60 + 40.0 * (status.Index - 1) / status.Total;

                    int index = Math.Clamp(status.Index - 1, 0, UpdateItems.Count - 1);
                    for (int i = 0; i < index; i++)
                    {
                        if (UpdateItems[i].State is "ready" or "downloading" or "installing")
                        {
                            UpdateItems[i].State = "done";
                            UpdateItems[i].Status = "Installed";
                        }
                    }

                    var current = UpdateItems[index];
                    current.State = "installing";
                    current.Status = status.Message;
                    current.Device.UpdateState = UpdateState.Installing;
                }
            });

            var result = await ElevationService.ExecuteAsync(plan, installStatus, ct);
            RebootRequired = result.RebootRequired;

            foreach (var item in UpdateItems)
            {
                var match = result.Items.FirstOrDefault(r => r.Id == item.Device.InstanceId);
                if (match is null) continue;

                item.State = match.Success ? "done" : "failed";
                item.Status = match.Success
                    ? match.RebootRequired ? "Installed · restart needed" : "Installed"
                    : match.Message;

                string newVersion = item.Device.NewVersionText;

                if (match.Success)
                {
                    // Clear the update locally instead of triggering another automatic scan.
                    item.Device.ClearUpdate();
                    item.Device.UpdateState = UpdateState.Done;
                }
                else
                {
                    item.Device.UpdateState = UpdateState.Failed;
                }

                item.Device.UpdateMessage = match.Message;
                item.Device.UpdateProgress = match.Success ? 1 : 0;

                _driverHistory.Append(new DriverHistoryEntry
                {
                    TimestampUtc = DateTime.UtcNow,
                    Device = item.Device.Name,
                    OldVersion = item.Device.VersionText,
                    NewVersion = newVersion,
                    Success = match.Success,
                    Message = match.RebootRequired ? match.Message + " (restart required)" : match.Message
                });
            }

            foreach (var item in UpdateItems.Where(i => i.State is not ("done" or "failed")))
            {
                item.State = result.Success ? "done" : "failed";
                item.Status = result.Success ? "Installed" : "Not installed";
                item.Device.UpdateState = result.Success ? UpdateState.Done : UpdateState.Failed;
            }

            int ok = UpdateItems.Count(i => i.State == "done");
            int failed = UpdateItems.Count(i => i.State == "failed");

            UpdateFinished = true;
            OverlayProgress = 100;

            if (result.Success)
            {
                OverlayTitle = "Update complete";
                OverlaySubtitle = $"{ok} driver{(ok == 1 ? "" : "s")} installed"
                                  + (RebootRequired ? "  ·  Restart required" : string.Empty);
                StatusText = $"{ok} driver{(ok == 1 ? "" : "s")} updated";
            }
            else
            {
                LastError = result.Error;
                OverlayTitle = "Update finished with errors";
                OverlaySubtitle = failed > 0
                    ? $"{ok} succeeded  ·  {failed} failed"
                    : result.Error ?? "The update could not be completed.";
                StatusText = "Driver update finished with errors";
                if (!string.IsNullOrWhiteSpace(result.Error)) AppLog.Warn($"Update error: {result.Error}");
            }
        }
        catch (OperationCanceledException)
        {
            foreach (var item in UpdateItems.Where(i => i.State is not ("done" or "failed")))
            {
                item.State = "failed";
                item.Status = "Cancelled";
                item.Device.UpdateState = UpdateState.Failed;
            }

            UpdateFinished = true;
            OverlayTitle = "Update cancelled";
            OverlaySubtitle = "No further drivers were installed.";
            StatusText = "Update cancelled";
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            UpdateFinished = true;
            OverlayTitle = "Update failed";
            OverlaySubtitle = ex.Message;
            StatusText = "Driver update failed";
            AppLog.Error("Driver update failed", ex);
        }
        finally
        {
            IsBusy = false;
            OverlayCanCancel = false;
            try
            {
                if (Directory.Exists(workRoot)) Directory.Delete(workRoot, recursive: true);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Could not remove temporary packages: {ex.Message}");
            }

            _updateCts?.Dispose();
            _updateCts = null;
            RefreshDerived();
            Backup.Reload();
            RaiseCommandStates();
        }
    }

    private void CloseOverlay()
    {
        if (IsBusy) return;

        IsOverlayVisible = false;
        UpdateItems.Clear();
        UpdateFinished = false;
        // No automatic rescan: the user starts a new scan with the Scan button.
    }

    /// <summary>Fills the update overlay with sample rows for screenshots.</summary>
    public void PrepareDemoOverlay()
    {
        UpdateItems.Clear();
        foreach (var device in Devices.Where(d => d.HasUpdate).Take(3))
            UpdateItems.Add(new UpdateItemViewModel(device));

        if (UpdateItems.Count >= 1)
        {
            UpdateItems[0].State = "done";
            UpdateItems[0].Status = "Installed";
            UpdateItems[0].Progress = 1;
        }

        if (UpdateItems.Count >= 2)
        {
            UpdateItems[1].State = "installing";
            UpdateItems[1].Status = "Installing driver…";
        }

        if (UpdateItems.Count >= 3)
        {
            UpdateItems[2].State = "downloading";
            UpdateItems[2].Status = "Downloading… 42%";
            UpdateItems[2].Progress = 0.42;
        }

        if (UpdateItems.Count == 0) return;

        IsOverlayVisible = true;
        OverlayTitle = "Updating drivers";
        OverlaySubtitle = "Installing 2 of 3 — 1 completed";
        OverlayProgress = 72;
        OverlayCanCancel = true;
        UpdateFinished = false;
        IsBusy = true;
    }

    public void Dispose()
    {
        try { _scanCts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        try { _updateCts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }

        Cleaner.Dispose();
        Tools.Dispose();
        SettingsPage.Dispose();
        GC.SuppressFinalize(this);
    }
}
