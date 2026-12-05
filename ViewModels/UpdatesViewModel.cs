using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class UpdatesViewModel : ObservableObject, IDisposable
{
    private readonly WingetService _service = new();
    private CancellationTokenSource? _cts;
    private string _searchText = string.Empty;
    private string _status = "Checking winget for available updates…";
    private bool _isBusy;
    private bool _isError;
    private bool _isLoaded;
    private bool _isAvailable;
    private bool _suppressSelection;
    private bool _allSelected = true;
    private bool _isUpdating;
    private string _wingetVersion = string.Empty;
    private DateTime? _lastChecked;

    public UpdatesViewModel()
    {
        View = CollectionViewSource.GetDefaultView(Updates);
        View.Filter = Matches;

        RefreshCommand = new RelayCommand(RefreshAsync, () => !IsBusy);
        UpdateSelectedCommand = new RelayCommand(UpdateSelectedAsync, () => !IsBusy && SelectedCount > 0);
        UpdateAllCommand = new RelayCommand(UpdateAllAsync, () => !IsBusy && HasUpdatable);
        UpdateAllElevatedCommand = new RelayCommand(UpdateAllElevatedAsync, () => !IsBusy && HasUpdatable);
    }

    public ObservableCollection<WingetUpdate> Updates { get; } = [];
    public ICollectionView View { get; }

    public RelayCommand RefreshCommand { get; }
    public RelayCommand UpdateSelectedCommand { get; }
    public RelayCommand UpdateAllCommand { get; }
    public RelayCommand UpdateAllElevatedCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value)) return;
            View.Refresh();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(CanInteract));
            OnPropertyChanged(nameof(ShowLoading));
            RaiseCommandStates();
        }
    }

    public bool IsError
    {
        get => _isError;
        private set
        {
            if (!Set(ref _isError, value)) return;
            OnPropertyChanged(nameof(ShowNoUpdates));
            OnPropertyChanged(nameof(ShowErrorState));
        }
    }

    public bool IsLoaded
    {
        get => _isLoaded;
        private set
        {
            if (!Set(ref _isLoaded, value)) return;
            OnPropertyChanged(nameof(ShowLoading));
            OnPropertyChanged(nameof(ShowNoUpdates));
            OnPropertyChanged(nameof(ShowNotInstalled));
            OnPropertyChanged(nameof(ShowErrorState));
        }
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        private set
        {
            if (!Set(ref _isAvailable, value)) return;
            OnPropertyChanged(nameof(ShowNoUpdates));
            OnPropertyChanged(nameof(ShowNotInstalled));
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string WingetVersion
    {
        get => _wingetVersion;
        private set
        {
            if (!Set(ref _wingetVersion, value)) return;
            OnPropertyChanged(nameof(WingetVersionText));
        }
    }

    public string WingetVersionText => WingetVersion.Length > 0 ? $"winget {WingetVersion}" : "winget";

    public DateTime? LastChecked
    {
        get => _lastChecked;
        private set
        {
            if (!Set(ref _lastChecked, value)) return;
            OnPropertyChanged(nameof(LastCheckedText));
        }
    }

    public string LastCheckedText => LastChecked is null ? "Not checked yet" : $"Checked {Fmt.Ago(LastChecked)}";

    public int SelectedCount => Updates.Count(u => u.IsSelected);
    public string SelectedCountText => SelectedCount == 1 ? "1 selected" : $"{SelectedCount} selected";
    public string CountText => Updates.Count == 1 ? "1 update available" : $"{Updates.Count} updates available";

    public bool HasUpdates => Updates.Count > 0;
    public bool HasUpdatable => Updates.Any(u => u.State != WingetUpdateState.Done);
    public bool CanInteract => !IsBusy;

    public bool AllSelected
    {
        get => _allSelected;
        set
        {
            if (!Set(ref _allSelected, value)) return;
            if (_suppressSelection) return;

            _suppressSelection = true;
            try
            {
                foreach (var update in Updates.Where(u => !u.IsBusy && u.State != WingetUpdateState.Done))
                    update.IsSelected = value;
            }
            finally
            {
                _suppressSelection = false;
            }

            NotifySelection();
        }
    }

    public bool ShowLoading => !IsLoaded && IsBusy;
    public bool ShowNotInstalled => IsLoaded && !IsAvailable;
    public bool ShowNoUpdates => IsLoaded && IsAvailable && !IsError && Updates.Count == 0;
    public bool ShowErrorState => IsLoaded && IsAvailable && IsError && Updates.Count == 0;
    public bool ShowList => Updates.Count > 0;

    public Task EnsureLoadedAsync()
    {
        if (IsLoaded || IsBusy) return Task.CompletedTask;
        return RefreshAsync();
    }

    public Task RefreshForRenderAsync() => RefreshAsync();

    private async Task RefreshAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        IsError = false;
        Status = "Checking winget for available updates…";

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var result = await _service.GetUpdatesAsync(ct);

            ClearUpdates();
            foreach (var update in result.Updates) AddUpdate(update);

            IsAvailable = result.Available;
            WingetVersion = result.Version;
            IsLoaded = true;
            LastChecked = DateTime.Now;
            IsError = !result.Success;
            Status = result.Message;

            _suppressSelection = true;
            _allSelected = Updates.Count > 0 && Updates.All(u => u.IsSelected);
            _suppressSelection = false;
            OnPropertyChanged(nameof(AllSelected));
            NotifyCounts();
        }
        catch (OperationCanceledException)
        {
            Status = "Update check cancelled.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not check winget for updates", ex);
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            NotifyCounts();
        }
    }

    private async Task UpdateSelectedAsync()
    {
        var selected = Updates.Where(u => u.IsSelected && !u.IsBusy && u.State != WingetUpdateState.Done).ToList();
        if (selected.Count == 0) return;

        if (!Confirm($"Update {selected.Count} selected package{(selected.Count == 1 ? "" : "s")} now?\n\n" +
                     "Some installers may ask for administrator approval."))
            return;

        await RunUpdatesAsync(selected);
    }

    private async Task UpdateAllAsync()
    {
        var all = Updates.Where(u => !u.IsBusy && u.State != WingetUpdateState.Done).ToList();
        if (all.Count == 0) return;

        if (!Confirm($"Update all {all.Count} package{(all.Count == 1 ? "" : "s")} now?\n\n" +
                     "Some installers may ask for administrator approval."))
            return;

        await RunUpdatesAsync(all);
    }

    private async Task RunUpdatesAsync(List<WingetUpdate> items)
    {
        if (IsBusy || items.Count == 0) return;

        IsBusy = true;
        IsError = false;
        _isUpdating = true;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        foreach (var item in items)
        {
            item.State = WingetUpdateState.Queued;
            item.Message = string.Empty;
        }

        int done = 0, failed = 0;

        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var item = items[i];

                item.State = WingetUpdateState.Running;
                item.Message = "Updating…";
                Status = $"Updating {item.Name} ({i + 1} of {items.Count})…";

                var (success, message) = await _service.UpgradeAsync(item, ct);
                item.State = success ? WingetUpdateState.Done : WingetUpdateState.Failed;
                item.Message = message;
                if (success) item.IsSelected = false;

                if (success) done++;
                else failed++;
            }

            IsError = failed > 0;
            Status = failed == 0
                ? $"Updated {done} package{(done == 1 ? "" : "s")}. Refresh to check for anything new."
                : $"Updated {done}, failed {failed}. Hover a failed row for details; refresh to retry.";
        }
        catch (OperationCanceledException)
        {
            Status = $"Update cancelled. {done} completed, {failed} failed.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("winget update failed", ex);
        }
        finally
        {
            _isUpdating = false;
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
            NotifyCounts();
        }
    }

    private async Task UpdateAllElevatedAsync()
    {
        if (IsBusy || Updates.Count == 0) return;

        if (!Confirm($"Start an elevated winget update for all {Updates.Count} available packages?\n\n" +
                     "A winget console window will open and may take several minutes. " +
                     "TweakPal refreshes the list when it finishes."))
            return;

        var process = _service.StartElevatedUpgradeAll(out var message);
        if (process is null)
        {
            IsError = true;
            Status = message;
            return;
        }

        IsBusy = true;
        IsError = false;
        Status = message;
        int exitCode = -1;

        try
        {
            using (process)
            {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(45));
                exitCode = process.ExitCode;
            }

            Status = $"Elevated winget finished (exit code {exitCode}). Refreshing…";
        }
        catch (TimeoutException)
        {
            IsError = true;
            Status = "The elevated winget process is still running. Refresh when it finishes.";
            return;
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Warn($"Elevated winget failed: {ex.Message}");
            return;
        }
        finally
        {
            IsBusy = false;
        }

        await RefreshAsync();
    }

    private bool Matches(object item)
    {
        if (item is not WingetUpdate update) return false;
        if (_searchText.Length == 0) return true;

        return update.Name.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
               || update.Id.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
               || update.Source.Contains(_searchText, StringComparison.OrdinalIgnoreCase);
    }

    private void AddUpdate(WingetUpdate update)
    {
        update.PropertyChanged += OnUpdateChanged;
        Updates.Add(update);
    }

    private void ClearUpdates()
    {
        foreach (var update in Updates) update.PropertyChanged -= OnUpdateChanged;
        Updates.Clear();
    }

    private void OnUpdateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WingetUpdate.State))
        {
            OnPropertyChanged(nameof(HasUpdatable));
            RaiseCommandStates();
            return;
        }

        if (e.PropertyName != nameof(WingetUpdate.IsSelected) || _suppressSelection) return;

        _suppressSelection = true;
        try
        {
            var selectable = Updates.Where(u => u.State != WingetUpdateState.Done).ToList();
            _allSelected = selectable.Count > 0 && selectable.All(u => u.IsSelected);
            OnPropertyChanged(nameof(AllSelected));
            NotifySelection();
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedCountText));
        RaiseCommandStates();
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(HasUpdates));
        OnPropertyChanged(nameof(HasUpdatable));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(ShowLoading));
        OnPropertyChanged(nameof(ShowNoUpdates));
        OnPropertyChanged(nameof(ShowNotInstalled));
        OnPropertyChanged(nameof(ShowErrorState));
        OnPropertyChanged(nameof(ShowList));
        NotifySelection();
    }

    private void RaiseCommandStates()
    {
        RefreshCommand.RaiseCanExecuteChanged();
        UpdateSelectedCommand.RaiseCanExecuteChanged();
        UpdateAllCommand.RaiseCanExecuteChanged();
        UpdateAllElevatedCommand.RaiseCanExecuteChanged();
    }

    private static bool Confirm(string message)
    {
        var owner = Application.Current?.MainWindow;
        var answer = owner is null
            ? MessageBox.Show(message, "Software updates", MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(owner, message, "Software updates", MessageBoxButton.YesNo, MessageBoxImage.Question);
        return answer == MessageBoxResult.Yes;
    }

    public void Dispose()
    {
        // Do not kill a winget installer that is already running; let it finish after the window closes.
        if (_isUpdating) return;

        try { _cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        ClearUpdates();
        GC.SuppressFinalize(this);
    }
}
