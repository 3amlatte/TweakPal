using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Services;
using TweakPal.Views;

namespace TweakPal.ViewModels;

public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly AppSettings _settings;
    private readonly Action _changed;
    private readonly ScheduledTaskService _tasks = new();
    private readonly UpdateService _updateService = new();
    private CancellationTokenSource? _updateCts;
    private bool _weeklyTaskEnabled;
    private string _scheduleStatus = string.Empty;
    private bool _scheduleError;
    private bool _isMaintenanceRunning;
    private bool _isCheckingUpdates;
    private string _updateStatus = "No update check has run yet.";
    private bool _updateIsError;
    private ThemeOption _selectedTheme;

    public SettingsViewModel(AppSettings settings, Action changed)
    {
        _settings = settings;
        _changed = changed;

        Themes = new ObservableCollection<ThemeOption>(ThemeCatalog.All.Select(t => new ThemeOption(t)));
        _selectedTheme = Themes.FirstOrDefault(t => t.Definition.Id.Equals(settings.ThemeId, StringComparison.OrdinalIgnoreCase))
                         ?? Themes[0];

        OpenLogsCommand = new RelayCommand(OpenLogs);
        OpenBackupsCommand = new RelayCommand(() => BackupService.OpenFolder());
        OpenSettingsFolderCommand = new RelayCommand(OpenSettingsFolder);
        RunMaintenanceCommand = new RelayCommand(RunMaintenanceAsync, () => !IsMaintenanceRunning);
        CheckForUpdatesCommand = new RelayCommand(() => CheckForUpdatesAsync(manual: true), () => !IsCheckingUpdates);

        try { _weeklyTaskEnabled = _tasks.IsInstalled(); } catch { /* ignore */ }
        _scheduleStatus = _weeklyTaskEnabled
            ? "Weekly scan scheduled for Sundays at 12:00."
            : "No scheduled maintenance.";
    }

    public bool ScanOnStartup
    {
        get => _settings.ScanOnStartup;
        set
        {
            if (_settings.ScanOnStartup == value) return;
            _settings.ScanOnStartup = value;
            _changed();
            OnPropertyChanged();
        }
    }

    public bool CheckCatalog
    {
        get => _settings.CheckCatalog;
        set
        {
            if (_settings.CheckCatalog == value) return;
            _settings.CheckCatalog = value;
            _changed();
            OnPropertyChanged();
        }
    }

    public bool CreateRestorePoint
    {
        get => _settings.CreateRestorePoint;
        set
        {
            if (_settings.CreateRestorePoint == value) return;
            _settings.CreateRestorePoint = value;
            _changed();
            OnPropertyChanged();
        }
    }

    public bool ShowInboxDrivers
    {
        get => _settings.ShowInboxDrivers;
        set
        {
            if (_settings.ShowInboxDrivers == value) return;
            _settings.ShowInboxDrivers = value;
            _changed();
            OnPropertyChanged();
        }
    }

    public string UpdateFeedUrl
    {
        get => _settings.UpdateFeedUrl;
        set
        {
            if (_settings.UpdateFeedUrl == value) return;
            _settings.UpdateFeedUrl = value;
            _changed();
            OnPropertyChanged();
        }
    }

    public bool CheckForUpdatesOnStartup
    {
        get => _settings.CheckForUpdatesOnStartup;
        set
        {
            if (_settings.CheckForUpdatesOnStartup == value) return;
            _settings.CheckForUpdatesOnStartup = value;
            _changed();
            OnPropertyChanged();
        }
    }

    public bool InstallUpdatesAutomatically
    {
        get => _settings.InstallUpdatesAutomatically;
        set
        {
            if (_settings.InstallUpdatesAutomatically == value) return;
            _settings.InstallUpdatesAutomatically = value;
            _changed();
            OnPropertyChanged();
        }
    }

    public string UpdateFeedHint => $"Leave empty to use {Path.Combine(AppContext.BaseDirectory, "update.json")}";
    public string CurrentVersionText => $"TweakPal {AppInfo.VersionText}";

    public bool IsCheckingUpdates
    {
        get => _isCheckingUpdates;
        private set
        {
            if (!Set(ref _isCheckingUpdates, value)) return;
            OnPropertyChanged(nameof(UpdateButtonText));
            CheckForUpdatesCommand.RaiseCanExecuteChanged();
        }
    }

    public string UpdateButtonText => IsCheckingUpdates ? "Checking…" : "Check now";

    public string UpdateStatus
    {
        get => _updateStatus;
        private set => Set(ref _updateStatus, value);
    }

    public bool UpdateIsError
    {
        get => _updateIsError;
        private set => Set(ref _updateIsError, value);
    }

    public string VersionText => $"TweakPal {AppInfo.VersionText}";
    public string BuildText => "Windows 10 / 11  ·  x64 and ARM64";
    public string LogPath => AppLog.Directory;
    public string SettingsPath => AppSettings.FilePath;
    public string BackupPath => BackupService.Root;
    public string AccountLabel => ElevationService.IsElevated ? "Running as administrator" : "Running as standard user";

    public RelayCommand OpenLogsCommand { get; }
    public RelayCommand OpenBackupsCommand { get; }
    public RelayCommand OpenSettingsFolderCommand { get; }
    public RelayCommand RunMaintenanceCommand { get; }
    public RelayCommand CheckForUpdatesCommand { get; }

    public ObservableCollection<ThemeOption> Themes { get; }

    public ThemeOption SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (value is null || !Set(ref _selectedTheme, value)) return;

            ThemeService.Apply(value.Definition);
            _settings.ThemeId = value.Definition.Id;
            _changed();
            OnPropertyChanged(nameof(ThemeName));
        }
    }

    public string ThemeName => _selectedTheme.Name;

    public bool IsWeeklyTaskEnabled
    {
        get => _weeklyTaskEnabled;
        set
        {
            if (_weeklyTaskEnabled == value) return;

            try
            {
                var exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe))
                {
                    ScheduleError = true;
                    ScheduleStatus = "Could not locate TweakPal.exe.";
                    OnPropertyChanged();
                    return;
                }

                var result = value ? _tasks.Create(exe) : _tasks.Delete();
                if (!result.Ok)
                {
                    ScheduleError = true;
                    ScheduleStatus = result.Message;
                    OnPropertyChanged();
                    return;
                }

                _weeklyTaskEnabled = value;
                ScheduleError = false;
                ScheduleStatus = result.Message;
                OnPropertyChanged();
            }
            catch (Exception ex)
            {
                ScheduleError = true;
                ScheduleStatus = ex.Message;
                OnPropertyChanged();
            }
        }
    }

    public string ScheduleStatus
    {
        get => _scheduleStatus;
        private set => Set(ref _scheduleStatus, value);
    }

    public bool ScheduleError
    {
        get => _scheduleError;
        private set => Set(ref _scheduleError, value);
    }

    public bool IsMaintenanceRunning
    {
        get => _isMaintenanceRunning;
        private set
        {
            if (!Set(ref _isMaintenanceRunning, value)) return;
            OnPropertyChanged(nameof(MaintenanceButtonText));
            RunMaintenanceCommand.RaiseCanExecuteChanged();
        }
    }

    public string MaintenanceButtonText => IsMaintenanceRunning ? "Scanning…" : "Scan now";

    private async Task RunMaintenanceAsync()
    {
        if (IsMaintenanceRunning) return;

        IsMaintenanceRunning = true;
        ScheduleError = false;
        ScheduleStatus = "Running maintenance scan…";

        try
        {
            int code = await MaintenanceRunner.RunAsync();
            ScheduleError = code != 0;
            ScheduleStatus = code == 0
                ? "Maintenance scan complete. Report saved in the log folder."
                : "Maintenance scan failed. Check the log for details.";
        }
        catch (Exception ex)
        {
            ScheduleError = true;
            ScheduleStatus = ex.Message;
        }
        finally
        {
            IsMaintenanceRunning = false;
        }
    }

    public async Task CheckForUpdatesOnStartupAsync()
    {
        if (!_settings.CheckForUpdatesOnStartup) return;
        await CheckForUpdatesAsync(manual: false);
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (IsCheckingUpdates) return;

        IsCheckingUpdates = true;
        UpdateIsError = false;
        UpdateStatus = "Checking for TweakPal updates…";

        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;

        try
        {
            var result = await _updateService.CheckAsync(_settings.UpdateFeedUrl, ct);

            if (!result.Success)
            {
                UpdateIsError = manual;
                UpdateStatus = manual ? result.Message : "Automatic update check skipped.";
                if (!manual) AppLog.Warn($"Automatic update check failed: {result.Message}");
                return;
            }

            if (result.Update is null)
            {
                UpdateStatus = result.Message;
                return;
            }

            UpdateStatus = result.Message;

            if (_settings.InstallUpdatesAutomatically)
            {
                await InstallUpdateAsync(result.Update, ct);
                return;
            }

            if (UpdateDialog.Ask(Application.Current?.MainWindow, result.Update))
                await InstallUpdateAsync(result.Update, ct);
            else
                UpdateStatus = $"TweakPal {result.Update.VersionText} is available. Install it any time from Settings.";
        }
        catch (OperationCanceledException)
        {
            UpdateStatus = "Update check cancelled.";
        }
        catch (Exception ex)
        {
            UpdateIsError = manual;
            UpdateStatus = ex.Message;
            AppLog.Error("Could not check for TweakPal updates", ex);
        }
        finally
        {
            IsCheckingUpdates = false;
            _updateCts?.Dispose();
            _updateCts = null;
        }
    }

    private async Task InstallUpdateAsync(AppUpdateInfo update, CancellationToken ct)
    {
        var dialog = new UpdateProgressDialog($"Downloading TweakPal {update.VersionText}…");
        if (Application.Current?.MainWindow is { } owner)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.Show();

        try
        {
            var folder = Path.Combine(Path.GetTempPath(), "TweakPal", "update");
            var progress = new Progress<double>(fraction =>
                dialog.Report(fraction * 100, $"Downloading… {fraction:P0}"));

            var download = await _updateService.DownloadAsync(update, folder, progress, ct);
            if (!download.Success || download.PackagePath is null)
            {
                dialog.Close();
                UpdateIsError = true;
                UpdateStatus = download.Message;
                return;
            }

            dialog.Report(100, "Extracting update…");
            var staged = await _updateService.StageAsync(download.PackagePath, ct);
            if (staged is null)
            {
                dialog.Close();
                UpdateIsError = true;
                UpdateStatus = "The downloaded update package could not be read.";
                return;
            }

            if (!UpdateService.TryReadFileVersion(staged.ExecutablePath, out var stagedVersion) ||
                stagedVersion != UpdateService.NormalizeVersion(update.Version))
            {
                dialog.Close();
                UpdateIsError = true;
                UpdateStatus = "The downloaded package version does not match the update feed. Nothing was installed.";
                return;
            }

            dialog.Report(100, "Restarting TweakPal…");
            if (!_updateService.LaunchInstaller(staged, AppContext.BaseDirectory))
            {
                dialog.Close();
                UpdateIsError = true;
                UpdateStatus = "The update helper could not start. TweakPal was not changed.";
                return;
            }

            dialog.Close();
            Application.Current?.Shutdown();
        }
        catch (OperationCanceledException)
        {
            dialog.Close();
            UpdateStatus = "Update cancelled.";
        }
        catch (Exception ex)
        {
            dialog.Close();
            UpdateIsError = true;
            UpdateStatus = ex.Message;
            AppLog.Error("Could not install the TweakPal update", ex);
        }
    }

    private static void OpenLogs()
    {
        try
        {
            Directory.CreateDirectory(AppLog.Directory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppLog.Directory}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open the log folder: {ex.Message}");
        }
    }

    private static void OpenSettingsFolder()
    {
        try
        {
            var path = Path.GetDirectoryName(AppSettings.FilePath)!;
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open the settings folder: {ex.Message}");
        }
    }

    public void Dispose()
    {
        try { _updateCts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        GC.SuppressFinalize(this);
    }
}
