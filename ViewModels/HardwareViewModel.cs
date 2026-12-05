using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class HardwareViewModel : ObservableObject, IDisposable
{
    private readonly HardwareService _service = new();
    private CancellationTokenSource? _cts;
    private bool _isBusy;
    private bool _isLoaded;
    private bool _isError;
    private bool _smartLoaded;
    private string _status = "Reading disk and battery information…";
    private DateTime? _lastUpdated;
    private BatteryRow _battery = new() { Present = false };

    public HardwareViewModel()
    {
        RefreshCommand = new RelayCommand(RefreshAsync, () => !IsBusy);
        ReadSmartCommand = new RelayCommand(ReadSmartAsync, () => !IsBusy && HasDisks);
        BatteryReportCommand = new RelayCommand(CreateBatteryReportAsync, () => !IsBusy && HasBattery);
        OpenPowerSettingsCommand = new RelayCommand(OpenPowerSettings);
    }

    public ObservableCollection<PhysicalDiskRow> Disks { get; } = [];
    public ObservableCollection<VolumeRow> Volumes { get; } = [];
    public ObservableCollection<VolumeRow> ProblemVolumes { get; } = [];

    public RelayCommand RefreshCommand { get; }
    public RelayCommand ReadSmartCommand { get; }
    public RelayCommand BatteryReportCommand { get; }
    public RelayCommand OpenPowerSettingsCommand { get; }

    public BatteryRow Battery
    {
        get => _battery;
        private set
        {
            if (!Set(ref _battery, value)) return;
            OnPropertyChanged(nameof(HasBattery));
            OnPropertyChanged(nameof(ShowNoBattery));
            OnPropertyChanged(nameof(BatteryTitle));
            OnPropertyChanged(nameof(BatteryHealthValue));
            OnPropertyChanged(nameof(BatteryStatusText));
            OnPropertyChanged(nameof(BatteryPageStatus));
            BatteryReportCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(CanInteract));
            OnPropertyChanged(nameof(RefreshText));
            OnPropertyChanged(nameof(ShowNoProblems));
            OnPropertyChanged(nameof(ShowProblemLoading));
            RaiseCommandStates();
        }
    }

    public bool IsLoaded
    {
        get => _isLoaded;
        private set
        {
            if (!Set(ref _isLoaded, value)) return;
            OnPropertyChanged(nameof(ShowNoBattery));
            OnPropertyChanged(nameof(ShowNoProblems));
            OnPropertyChanged(nameof(ShowProblemLoading));
            OnPropertyChanged(nameof(ShowProblemError));
            OnPropertyChanged(nameof(ProblemSummary));
            OnPropertyChanged(nameof(ProblemDetail));
        }
    }

    public bool IsError
    {
        get => _isError;
        private set
        {
            if (!Set(ref _isError, value)) return;
            OnPropertyChanged(nameof(BatteryPageStatus));
            OnPropertyChanged(nameof(ShowNoProblems));
            OnPropertyChanged(nameof(ShowProblemError));
            OnPropertyChanged(nameof(ProblemSummary));
            OnPropertyChanged(nameof(ProblemDetail));
        }
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (!Set(ref _status, value)) return;
            OnPropertyChanged(nameof(BatteryPageStatus));
        }
    }

    public DateTime? LastUpdated
    {
        get => _lastUpdated;
        private set
        {
            if (!Set(ref _lastUpdated, value)) return;
            OnPropertyChanged(nameof(LastUpdatedText));
        }
    }

    public string LastUpdatedText => LastUpdated is null ? "Not read yet" : $"Updated {Fmt.Ago(LastUpdated)}";
    public string RefreshText => IsBusy ? "Reading…" : "Refresh";
    public bool CanInteract => !IsBusy;

    public bool IsElevated => ElevationService.IsElevated;
    public bool HasDisks => Disks.Count > 0;
    public bool HasBattery => Battery.Present;
    public bool ShowNoBattery => IsLoaded && !Battery.Present;
    public double BatteryHealthValue => Battery.HealthPercent ?? 0;

    public bool ShowReadSmart => HasDisks && !_smartLoaded;
    public string ReadSmartButtonText => IsElevated ? "Read SMART" : "Read SMART (admin)";
    public string ReadSmartText => IsElevated
        ? "SMART counters are read on demand; some drives do not expose them."
        : "Temperature, wear and errors need administrator access on many PCs.";

    public string DiskCountText => Disks.Count == 1 ? "1 physical disk" : $"{Disks.Count} physical disks";
    public string VolumeCountText => Volumes.Count == 1 ? "1 volume" : $"{Volumes.Count} volumes";
    public string BatteryTitle => Battery.Present ? Battery.NameText : "Desktop PC";
    public string BatteryStatusText => Battery.Present
        ? $"{Battery.ChargeText} · {Battery.StatusText}"
        : "No battery detected — this looks like a desktop PC.";
    public string BatteryPageStatus => IsError ? Status : BatteryStatusText;

    public bool HasProblemVolumes => ProblemVolumes.Count > 0;
    public bool ShowNoProblems => IsLoaded && !IsBusy && !IsError && ProblemVolumes.Count == 0;
    public bool ShowProblemLoading => !IsLoaded || (IsBusy && ProblemVolumes.Count == 0);
    public bool ShowProblemError => IsLoaded && IsError;
    public string ProblemSummary => !IsLoaded
        ? "Checking volumes…"
        : IsError
            ? "Could not read volume health"
            : ProblemVolumes.Count switch
            {
                0 => "All volumes are healthy",
                1 => "1 volume needs repair",
                _ => $"{ProblemVolumes.Count} volumes need repair"
            };
    public string ProblemDetail => !IsLoaded
        ? "Reading disk and volume status from Windows…"
        : IsError
            ? Status
            : ProblemVolumes.Count == 0
                ? $"Checked {Volumes.Count} volumes. Windows has not flagged any for repair."
                : string.Join("  ·  ", ProblemVolumes.Select(v =>
                    $"{v.Title} — {(v.StatusText.Length > 0 ? v.StatusText : "health warning")}"));

    public Task EnsureLoadedAsync()
    {
        if (IsLoaded || IsBusy) return Task.CompletedTask;
        return RefreshAsync();
    }

    /// <summary>Re-reads volumes when a page opens if the snapshot is older than <paramref name="maxAge"/>.</summary>
    public void RefreshIfStale(TimeSpan maxAge)
    {
        if (IsBusy) return;

        // If issues are already visible, keep them on screen instead of re-querying on every visit.
        if (IsLoaded && ProblemVolumes.Count > 0) return;

        if (IsLoaded && LastUpdated is { } last && DateTime.Now - last < maxAge) return;
        _ = RefreshAsync();
    }

    /// <summary>Forces a volume check when the Repair section is opened.</summary>
    public void RefreshRepairStatus()
    {
        if (IsBusy) return;
        _ = RefreshAsync();
    }

    /// <summary>Refreshes battery data without being blocked by an existing volume alert.</summary>
    public void RefreshBatteryIfStale(TimeSpan maxAge)
    {
        if (IsBusy) return;
        if (IsLoaded && LastUpdated is { } last && DateTime.Now - last < maxAge) return;
        _ = RefreshAsync();
    }

    public Task RefreshForRenderAsync() => RefreshAsync();

    private async Task RefreshAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        IsError = false;
        Status = "Reading physical disks, volumes and battery information…";

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var snapshot = await _service.GetSnapshotAsync(ct);
            Apply(snapshot);

            _smartLoaded = false;
            IsLoaded = true;
            IsError = snapshot.Error is not null;
            LastUpdated = DateTime.Now;
            Status = snapshot.Error ??
                     $"{DiskCountText} · {VolumeCountText}" +
                     (snapshot.Battery.Present ? " · battery detected" : string.Empty);
        }
        catch (OperationCanceledException)
        {
            Status = "Hardware read cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not read hardware health", ex);
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            NotifyCounts();
        }
    }

    private async Task ReadSmartAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        IsError = false;
        Status = IsElevated
            ? "Reading SMART counters…"
            : "Reading SMART counters. Approve the administrator prompt if it appears…";

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var snapshot = await _service.GetSmartSnapshotAsync(ct);

            if (snapshot.Error is null)
            {
                Apply(snapshot);
                _smartLoaded = true;
                IsError = false;
                LastUpdated = DateTime.Now;
                Status = "SMART counters refreshed.";
            }
            else
            {
                // Keep the fast disk list visible if elevation or the drive query fails.
                IsError = true;
                Status = snapshot.Error;
            }

            IsLoaded = true;
        }
        catch (OperationCanceledException)
        {
            Status = "SMART read cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not read SMART counters", ex);
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            NotifyCounts();
        }
    }

    private async Task CreateBatteryReportAsync()
    {
        if (IsBusy) return;

        if (!HasBattery)
        {
            IsError = true;
            Status = "No battery was detected, so Windows cannot create a battery report.";
            return;
        }

        IsBusy = true;
        IsError = false;
        Status = "Generating the Windows battery report…";

        try
        {
            var (success, message) = await _service.CreateBatteryReportAsync();
            IsError = !success;
            Status = message;
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not generate the battery report", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OpenPowerSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:batterysaver") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open battery settings: {ex.Message}");
            IsError = true;
            Status = ex.Message;
        }
    }

    private void Apply(HardwareSnapshot snapshot)
    {
        Disks.Clear();
        foreach (var disk in snapshot.Disks) Disks.Add(disk);

        Volumes.Clear();
        foreach (var volume in snapshot.Volumes) Volumes.Add(volume);

        ProblemVolumes.Clear();
        foreach (var volume in snapshot.Volumes.Where(v => v.IsWarning)) ProblemVolumes.Add(volume);

        Battery = snapshot.Battery;
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(HasDisks));
        OnPropertyChanged(nameof(DiskCountText));
        OnPropertyChanged(nameof(VolumeCountText));
        OnPropertyChanged(nameof(ShowReadSmart));
        OnPropertyChanged(nameof(ReadSmartText));
        OnPropertyChanged(nameof(HasProblemVolumes));
        OnPropertyChanged(nameof(ShowNoProblems));
        OnPropertyChanged(nameof(ShowProblemLoading));
        OnPropertyChanged(nameof(ShowProblemError));
        OnPropertyChanged(nameof(ProblemSummary));
        OnPropertyChanged(nameof(ProblemDetail));
        RaiseCommandStates();
    }

    private void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        ReadSmartCommand.RaiseCanExecuteChanged();
        BatteryReportCommand.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        GC.SuppressFinalize(this);
    }
}
