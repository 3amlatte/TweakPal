using System.Collections.ObjectModel;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;
using TweakPal.Views;

namespace TweakPal.ViewModels;

public sealed class CleanerViewModel : ObservableObject, IDisposable
{
    private readonly CleanerService _service;
    private readonly AppSettings? _settings;
    private readonly List<CleanCategory> _all;

    private CancellationTokenSource? _cts;
    private bool _isAnalyzing;
    private bool _isCleaning;
    private bool _hasAnalyzed;
    private bool _hasResult;
    private double _progress;
    private string _status = "Run an analysis to see how much space you can reclaim.";
    private string _resultText = string.Empty;

    public CleanerViewModel(AppSettings? settings = null)
    {
        _settings = settings;
        _service = new CleanerService(settings?.CleanerExclusions);
        _all = _service.CreateCategories().ToList();
        WindowsCategories = new ObservableCollection<CleanCategory>(_all.Where(c => c.Group == "Windows"));
        ApplicationsCategories = new ObservableCollection<CleanCategory>(_all.Where(c => c.Group != "Windows"));

        foreach (var category in _all) category.PropertyChanged += OnCategoryChanged;

        AnalyzeCommand = new RelayCommand(AnalyzeAsync, () => !IsBusy);
        CleanCommand = new RelayCommand(CleanAsync, () => CanClean);
        CancelCommand = new RelayCommand(Cancel, () => IsBusy);
        SelectAllCommand = new RelayCommand(() => SetAllSelected(true), () => !IsBusy);
        ClearAllCommand = new RelayCommand(() => SetAllSelected(false), () => !IsBusy);
        ExclusionsCommand = new RelayCommand(OpenExclusions, () => !IsBusy && _settings is not null);
    }

    public ObservableCollection<CleanCategory> WindowsCategories { get; }
    public ObservableCollection<CleanCategory> ApplicationsCategories { get; }

    public RelayCommand AnalyzeCommand { get; }
    public RelayCommand CleanCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand ClearAllCommand { get; }
    public RelayCommand ExclusionsCommand { get; }

    public bool IsAnalyzing
    {
        get => _isAnalyzing;
        private set
        {
            if (!Set(ref _isAnalyzing, value)) return;
            RaiseBusyStates();
        }
    }

    public bool IsCleaning
    {
        get => _isCleaning;
        private set
        {
            if (!Set(ref _isCleaning, value)) return;
            RaiseBusyStates();
        }
    }

    public bool IsBusy => IsAnalyzing || IsCleaning;

    public bool HasAnalyzed
    {
        get => _hasAnalyzed;
        private set
        {
            if (!Set(ref _hasAnalyzed, value)) return;
            OnPropertyChanged(nameof(TotalText));
            OnPropertyChanged(nameof(FileCountText));
            OnPropertyChanged(nameof(AnalyzeText));
            OnPropertyChanged(nameof(CanClean));
        }
    }

    public bool HasResult
    {
        get => _hasResult;
        private set => Set(ref _hasResult, value);
    }

    public double Progress
    {
        get => _progress;
        private set => Set(ref _progress, value);
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string ResultText
    {
        get => _resultText;
        private set => Set(ref _resultText, value);
    }

    public long SelectedBytes => _all.Where(c => c.IsSelected).Sum(c => c.SizeBytes);
    public int SelectedFiles => _all.Where(c => c.IsSelected).Sum(c => c.FileCount);
    public int SelectedCategoryCount => _all.Count(c => c.IsSelected && c.SizeBytes > 0);

    /// <summary>Measured junk excluding the Recycle Bin, used for the health score.</summary>
    public long TotalMeasuredBytes => _all
        .Where(c => !c.Id.Equals("recycle-bin", StringComparison.OrdinalIgnoreCase))
        .Sum(c => c.SizeBytes);

    public string TotalText => !HasAnalyzed
        ? "—"
        : SelectedBytes > 0 ? Fmt.Bytes(SelectedBytes) : "0 B";

    public string FileCountText => !HasAnalyzed
        ? "Run an analysis to get started"
        : $"{SelectedFiles:N0} files selected";

    public string SelectionText => $"{_all.Count(c => c.IsSelected)} of {_all.Count} categories selected";

    public string AnalyzeText => HasAnalyzed ? "Analyze again" : "Analyze now";

    public string CleanButtonText => IsCleaning ? "Cleaning…" : "Run cleaner";

    public bool CanClean => HasAnalyzed && !IsBusy && SelectedBytes > 0;

    /// <summary>Used by the screenshot tool so the page has real numbers.</summary>
    public Task AnalyzeForRenderAsync() => AnalyzeAsync();

    public async Task AnalyzeAsync()
    {
        if (IsBusy) return;

        IsAnalyzing = true;
        HasResult = false;
        Progress = 0;
        Status = "Starting analysis…";
        _cts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<CleanProgress>(update =>
            {
                Progress = update.Percent;
                Status = update.Message;
            });

            var report = await _service.ScanAsync(_all, progress, _cts.Token);
            ApplyMeasurements(report);
            HasAnalyzed = true;
            Progress = 100;
            Status = SelectedBytes > 0
                ? $"Analysis complete · {Fmt.Bytes(SelectedBytes)} selected"
                : "Analysis complete · nothing selected";
        }
        catch (OperationCanceledException)
        {
            Status = "Analysis cancelled";
        }
        catch (Exception ex)
        {
            Status = $"Analysis failed: {ex.Message}";
            AppLog.Error("Cleaner analysis failed", ex);
        }
        finally
        {
            IsAnalyzing = false;
            _cts?.Dispose();
            _cts = null;
            RaiseCommandStates();
        }
    }

    private async Task CleanAsync()
    {
        if (!CanClean) return;

        var selected = _all.Where(c => c.IsSelected).ToList();
        var message =
            $"Permanently remove {Fmt.Bytes(SelectedBytes)} ({SelectedFiles:N0} items) from {selected.Count} categories?\n\n" +
            "Only temporary files, caches and traces are removed. Personal documents, downloads and installed " +
            "applications are never touched, and files that are in use are skipped.\n\n" +
            "This cannot be undone.";

        var owner = Application.Current?.MainWindow;
        var answer = owner is null
            ? MessageBox.Show(message, "Run cleaner", MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(owner, message, "Run cleaner", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes) return;

        IsCleaning = true;
        HasResult = false;
        Progress = 0;
        Status = "Cleaning…";
        _cts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<CleanProgress>(update =>
            {
                Progress = update.Percent;
                Status = update.Message;
            });

            var report = await _service.CleanAsync(selected, progress, _cts.Token);

            HasResult = true;
            ResultText = report.FreedBytes > 0
                ? $"{Fmt.Bytes(report.FreedBytes)} freed  ·  {report.DeletedItems:N0} items removed"
                  + (report.SkippedItems > 0 ? $"  ·  {report.SkippedItems:N0} in use" : string.Empty)
                : "Nothing could be removed — the files may be in use.";

            Status = "Cleanup complete";
            Progress = 100;

            // refresh the categories so whatever is still locked is shown accurately
            Status = "Recalculating…";
            var rescan = await _service.ScanAsync(selected, progress, _cts.Token);
            ApplyMeasurements(rescan);
            Status = "Cleanup complete";
        }
        catch (OperationCanceledException)
        {
            Status = "Cleanup cancelled";
        }
        catch (Exception ex)
        {
            Status = $"Cleanup failed: {ex.Message}";
            AppLog.Error("Cleaner failed", ex);
        }
        finally
        {
            IsCleaning = false;
            _cts?.Dispose();
            _cts = null;
            RaiseCommandStates();
        }
    }

    private void Cancel()
    {
        _cts?.Cancel();
        Status = IsAnalyzing ? "Cancelling analysis…" : "Cancelling cleanup…";
    }

    private void OpenExclusions()
    {
        if (_settings is null) return;

        CleanerExclusionsDialog.Show(Application.Current?.MainWindow, _settings, () =>
        {
            _service.SetExclusions(_settings.CleanerExclusions);
            Status = "Exclusions updated. Run an analysis again to refresh the sizes.";
        });
    }

    private void ApplyMeasurements(CleanScanReport report)
    {
        foreach (var category in _all)
        {
            if (report.Measurements.TryGetValue(category.Id, out var measurement))
                category.Measure(measurement.Bytes, measurement.Files);
        }
    }

    private void SetAllSelected(bool selected)
    {
        foreach (var category in _all) category.IsSelected = selected;
    }

    private void OnCategoryChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(CleanCategory.IsSelected) or nameof(CleanCategory.SizeBytes)
            or nameof(CleanCategory.FileCount) or nameof(CleanCategory.Measured)))
        {
            return;
        }

        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectedFiles));
        OnPropertyChanged(nameof(SelectedCategoryCount));
        OnPropertyChanged(nameof(TotalMeasuredBytes));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(FileCountText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(CanClean));
        CleanCommand.RaiseCanExecuteChanged();
    }

    private void RaiseBusyStates()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CanClean));
        OnPropertyChanged(nameof(CleanButtonText));
        RaiseCommandStates();
    }

    private void RaiseCommandStates()
    {
        AnalyzeCommand.RaiseCanExecuteChanged();
        CleanCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        SelectAllCommand.RaiseCanExecuteChanged();
        ClearAllCommand.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
        GC.SuppressFinalize(this);
    }
}
