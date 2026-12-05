using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;
using TweakPal.Views;

namespace TweakPal.ViewModels;

public sealed class RestoreViewModel : ObservableObject, IDisposable
{
    private readonly RestoreService _service = new();
    private CancellationTokenSource? _cts;
    private bool _isBusy;
    private bool _isLoaded;
    private bool _isError;
    private bool _needsElevation;
    private bool _isOperating;
    private long _shadowUsedBytes;
    private long _shadowMaxBytes;
    private string _status = "Administrator access is required to read System Restore points.";
    private DateTime? _lastLoaded;

    public RestoreViewModel()
    {
        LoadCommand = new RelayCommand(LoadAsync, () => !IsBusy);
        CreateCommand = new RelayCommand(CreateAsync, () => !IsBusy);
        EnableCommand = new RelayCommand(EnableAsync, () => !IsBusy);
        DeleteCommand = new RelayCommand(DeleteAsync, _ => !IsBusy);
        RestoreCommand = new RelayCommand(RestorePointAsync, _ => !IsBusy);
        OpenProtectionCommand = new RelayCommand(OpenProtection);
    }

    public ObservableCollection<RestorePointRow> Points { get; } = [];

    public RelayCommand LoadCommand { get; }
    public RelayCommand CreateCommand { get; }
    public RelayCommand EnableCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand RestoreCommand { get; }
    public RelayCommand OpenProtectionCommand { get; }

    public bool IsElevated => _service.IsElevated;
    public string AccessText => IsElevated ? "Administrator" : "Standard user";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(CanInteract));
            OnPropertyChanged(nameof(LoadButtonText));
            RaiseCommandStates();
        }
    }

    public bool IsLoaded
    {
        get => _isLoaded;
        private set
        {
            if (!Set(ref _isLoaded, value)) return;
            NotifyVisibility();
        }
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public bool NeedsElevation
    {
        get => _needsElevation;
        private set
        {
            if (!Set(ref _needsElevation, value)) return;
            NotifyVisibility();
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public DateTime? LastLoaded
    {
        get => _lastLoaded;
        private set
        {
            if (!Set(ref _lastLoaded, value)) return;
            OnPropertyChanged(nameof(LastLoadedText));
        }
    }

    public string LastLoadedText => LastLoaded is null ? "Not loaded" : $"Read {Fmt.Ago(LastLoaded)}";
    public string LoadButtonText => IsBusy ? "Reading…" : IsLoaded ? "Refresh (admin)" : "Load restore points";

    public bool CanInteract => !IsBusy;

    public string PointsCountText => Points.Count == 1 ? "1 restore point" : $"{Points.Count} restore points";
    public string StorageText => _shadowMaxBytes > 0
        ? $"{Fmt.Bytes(_shadowUsedBytes)} used of {Fmt.Bytes(_shadowMaxBytes)}"
        : Fmt.Bytes(_shadowUsedBytes);
    public string OldestText => Points.Count == 0 ? "—" : Points.Min(p => p.CreationTimeUtc).ToLocalTime()
        .ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture);
    public string NewestText => Points.Count == 0 ? "—" : Points.Max(p => p.CreationTimeUtc).ToLocalTime()
        .ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture);

    public bool HasPoints => Points.Count > 0;
    public bool ShowLoadPrompt => !HasPoints && !IsBusy && (!IsLoaded || NeedsElevation);
    public bool ShowEmpty => IsLoaded && !NeedsElevation && !HasPoints && !IsBusy && !IsError;
    public bool ShowError => IsLoaded && IsError && !NeedsElevation && !HasPoints && !IsBusy;
    public bool ShowList => HasPoints && !IsBusy;

    public Task EnsureLoadedAsync()
    {
        if (IsLoaded || IsBusy) return Task.CompletedTask;

        if (IsElevated) return LoadAsync();

        NeedsElevation = true;
        Status = "Administrator access is required to read System Restore points.";
        return Task.CompletedTask;
    }

    public Task LoadForRenderAsync() => LoadAsync();

    public void PrepareDemo()
    {
        ClearPoints();
        var now = DateTime.UtcNow;

        Points.Add(new RestorePointRow
        {
            SequenceNumber = 42,
            Description = "TweakPal manual restore point",
            CreationTimeUtc = now.AddHours(-3),
            RestorePointType = 12
        });
        Points.Add(new RestorePointRow
        {
            SequenceNumber = 41,
            Description = "Windows Update",
            CreationTimeUtc = now.AddDays(-1).AddHours(-4),
            RestorePointType = 0
        });
        Points.Add(new RestorePointRow
        {
            SequenceNumber = 40,
            Description = "TweakPal driver update · Intel Wi-Fi 6 AX201",
            CreationTimeUtc = now.AddDays(-2).AddHours(-2),
            RestorePointType = 10
        });

        _shadowUsedBytes = 3_420_000_000;
        _shadowMaxBytes = 42_950_000_000;
        IsLoaded = true;
        NeedsElevation = false;
        IsError = false;
        LastLoaded = DateTime.Now;
        Status = "3 restore points loaded.";
        NotifySnapshot();
    }

    private async Task LoadAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        IsError = false;
        Status = "Reading System Restore points. Approve the administrator prompt if it appears…";

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var snapshot = await _service.QueryAsync(allowElevation: true, ct);
            ApplySnapshot(snapshot);

            if (snapshot.Error is null)
            {
                IsLoaded = true;
                NeedsElevation = false;
                LastLoaded = DateTime.Now;
                Status = snapshot.Points.Count == 0
                    ? "No restore points found. System Protection may be turned off."
                    : $"{PointsCountText} loaded.";
            }
            else
            {
                IsLoaded = !snapshot.NeedsElevation;
                NeedsElevation = snapshot.NeedsElevation;
                IsError = true;
                Status = snapshot.Error;
            }
        }
        catch (OperationCanceledException)
        {
            Status = "Loading restore points was cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not load restore points", ex);
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task CreateAsync()
    {
        if (IsBusy) return;

        var description = RestorePointDialog.Ask(Application.Current?.MainWindow);
        if (description is null) return;

        IsBusy = true;
        IsError = false;
        _isOperating = true;
        Status = "Creating a restore point. Approve the administrator prompt if it appears…";

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var result = await _service.CreateAsync(description, ct);
            if (result.Snapshot is not null) ApplySnapshot(result.Snapshot);

            IsError = !result.Success;
            Status = result.Message;

            if (result.Success)
            {
                IsLoaded = true;
                NeedsElevation = false;
                LastLoaded = DateTime.Now;
            }
        }
        catch (OperationCanceledException)
        {
            Status = "Creating the restore point was cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not create a restore point", ex);
        }
        finally
        {
            _isOperating = false;
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task DeleteAsync(object? parameter)
    {
        if (IsBusy || parameter is not RestorePointRow point) return;

        if (!Confirm($"Delete restore point #{point.SequenceNumber} from {point.WhenText}?\n\n" +
                     "This cannot be undone. Other restore points are not affected.",
                "Delete restore point", MessageBoxImage.Warning))
            return;

        await RunOperationAsync(
            token => _service.DeleteAsync(point.SequenceNumber, token),
            "Deleting the restore point. Approve the administrator prompt if it appears…");
    }

    private async Task RestorePointAsync(object? parameter)
    {
        if (IsBusy || parameter is not RestorePointRow point) return;

        if (!Confirm($"Restore this PC to the point created on {point.WhenText}?\n\n" +
                     "Windows will restart and changes made after that point may be undone.",
                "System Restore", MessageBoxImage.Warning))
            return;

        if (!Confirm("Start System Restore now?\n\n" +
                     "Save your work first. The PC will restart automatically to finish.",
                "Start System Restore", MessageBoxImage.Warning))
            return;

        await RunOperationAsync(
            token => _service.RestoreAsync(point.SequenceNumber, token),
            "Starting System Restore. Approve the administrator prompt if it appears…");
    }

    private async Task EnableAsync()
    {
        if (IsBusy) return;

        if (!Confirm("Enable System Protection for the system drive?\n\n" +
                     "This lets Windows create restore points before driver and app changes.",
                "Enable System Protection", MessageBoxImage.Question))
            return;

        await RunOperationAsync(
            token => _service.EnableAsync(token),
            "Enabling System Protection. Approve the administrator prompt if it appears…");
    }

    private async Task RunOperationAsync(Func<CancellationToken, Task<RestoreActionResult>> operation,
        string busyStatus)
    {
        IsBusy = true;
        IsError = false;
        _isOperating = true;
        Status = busyStatus;

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var result = await operation(ct);
            if (result.Snapshot is not null) ApplySnapshot(result.Snapshot);

            IsError = !result.Success;
            Status = result.Message;

            if (result.Success)
            {
                IsLoaded = true;
                NeedsElevation = false;
                LastLoaded = DateTime.Now;
            }
        }
        catch (OperationCanceledException)
        {
            Status = "The operation was cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("System Restore operation failed", ex);
        }
        finally
        {
            _isOperating = false;
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void ApplySnapshot(RestoreSnapshot snapshot)
    {
        ClearPoints();
        foreach (var point in snapshot.Points) Points.Add(point);

        _shadowUsedBytes = snapshot.ShadowUsedBytes;
        _shadowMaxBytes = snapshot.ShadowMaxBytes;
        NotifySnapshot();
    }

    private void ClearPoints()
    {
        Points.Clear();
        NotifySnapshot();
    }

    private void NotifySnapshot()
    {
        OnPropertyChanged(nameof(PointsCountText));
        OnPropertyChanged(nameof(StorageText));
        OnPropertyChanged(nameof(OldestText));
        OnPropertyChanged(nameof(NewestText));
        OnPropertyChanged(nameof(HasPoints));
        NotifyVisibility();
    }

    private void NotifyVisibility()
    {
        OnPropertyChanged(nameof(ShowLoadPrompt));
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(ShowError));
        OnPropertyChanged(nameof(ShowList));
    }

    private void RaiseCommandStates()
    {
        LoadCommand.RaiseCanExecuteChanged();
        CreateCommand.RaiseCanExecuteChanged();
        EnableCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
        RestoreCommand.RaiseCanExecuteChanged();
    }

    private void OpenProtection()
    {
        try
        {
            Process.Start(new ProcessStartInfo("SystemPropertiesProtection.exe") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open System Protection: {ex.Message}");
            try
            {
                Process.Start(new ProcessStartInfo("rundll32.exe", "shell32.dll,Control_RunDLL sysdm.cpl,,4")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception inner)
            {
                IsError = true;
                Status = inner.Message;
            }
        }
    }

    private static bool Confirm(string message, string title, MessageBoxImage icon)
    {
        var owner = Application.Current?.MainWindow;
        var answer = owner is null
            ? MessageBox.Show(message, title, MessageBoxButton.YesNo, icon)
            : MessageBox.Show(owner, message, title, MessageBoxButton.YesNo, icon);
        return answer == MessageBoxResult.Yes;
    }

    public void Dispose()
    {
        // Do not interrupt a restore-point create/delete/apply that is already running.
        if (_isOperating) return;

        try { _cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        GC.SuppressFinalize(this);
    }
}
