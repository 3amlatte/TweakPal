using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Data;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public enum AutorunFilter
{
    All,
    Services,
    Tasks,
    Drivers,
    Shell
}

public sealed class AutorunsViewModel : ObservableObject
{
    private readonly AutorunsService _service = new();
    private AutorunFilter _filter = AutorunFilter.All;
    private bool _isBusy;
    private bool _isLoaded;
    private string _status = "Reading startup services, tasks and drivers…";
    private DateTime? _lastUpdated;

    public AutorunsViewModel()
    {
        View = CollectionViewSource.GetDefaultView(Items);
        View.Filter = Matches;
        RefreshCommand = new RelayCommand(RefreshAsync, () => !IsBusy);
        OpenServicesCommand = new RelayCommand(() => Open("services.msc"));
        OpenTasksCommand = new RelayCommand(() => Open("taskschd.msc"));
    }

    public ObservableCollection<AutorunItem> Items { get; } = [];
    public ICollectionView View { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand OpenServicesCommand { get; }
    public RelayCommand OpenTasksCommand { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(RefreshText));
            RefreshCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsLoaded
    {
        get => _isLoaded;
        private set
        {
            if (!Set(ref _isLoaded, value)) return;
            OnPropertyChanged(nameof(ShowEmpty));
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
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

    public string RefreshText => IsBusy ? "Reading…" : "Refresh";
    public string LastUpdatedText => LastUpdated is null ? "Not checked yet" : $"Updated {Fmt.Ago(LastUpdated)}";
    public int VisibleCount { get; private set; }
    public bool HasResults => VisibleCount > 0;
    public bool ShowEmpty => IsLoaded && !IsBusy && VisibleCount == 0;

    public bool IsFilterAll { get => _filter == AutorunFilter.All; set { if (value) SetFilter(AutorunFilter.All); } }
    public bool IsFilterServices { get => _filter == AutorunFilter.Services; set { if (value) SetFilter(AutorunFilter.Services); } }
    public bool IsFilterTasks { get => _filter == AutorunFilter.Tasks; set { if (value) SetFilter(AutorunFilter.Tasks); } }
    public bool IsFilterDrivers { get => _filter == AutorunFilter.Drivers; set { if (value) SetFilter(AutorunFilter.Drivers); } }
    public bool IsFilterShell { get => _filter == AutorunFilter.Shell; set { if (value) SetFilter(AutorunFilter.Shell); } }

    public string AllLabel => $"All {Items.Count}";
    public string ServicesLabel => $"Services {Items.Count(i => i.Category == "Service")}";
    public string TasksLabel => $"Tasks {Items.Count(i => i.Category == "Task")}";
    public string DriversLabel => $"Drivers {Items.Count(i => i.Category == "Driver")}";
    public string ShellLabel => $"Shell {Items.Count(i => i.Category == "Shell")}";

    public Task EnsureLoadedAsync()
    {
        if (IsLoaded || IsBusy) return Task.CompletedTask;
        return RefreshAsync();
    }

    public void RefreshIfStale(TimeSpan maxAge)
    {
        if (IsBusy) return;
        if (IsLoaded && LastUpdated is { } last && DateTime.Now - last < maxAge) return;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        Status = "Reading services, scheduled tasks, drivers and shell handlers…";

        try
        {
            var items = await _service.GetItemsAsync();
            Items.Clear();
            foreach (var item in items) Items.Add(item);

            IsLoaded = true;
            LastUpdated = DateTime.Now;
            Status = $"{Items.Count} startup item{(Items.Count == 1 ? "" : "s")} found. Read-only audit; use Windows tools to disable an item.";
            View.Refresh();
            NotifyCounts();
        }
        catch (Exception ex)
        {
            IsLoaded = true;
            Status = ex.Message;
            AppLog.Error("Autoruns read failed", ex);
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(ShowEmpty));
        }
    }

    private bool Matches(object item)
    {
        if (item is not AutorunItem autorun) return false;
        return _filter switch
        {
            AutorunFilter.Services => autorun.Category == "Service",
            AutorunFilter.Tasks => autorun.Category == "Task",
            AutorunFilter.Drivers => autorun.Category == "Driver",
            AutorunFilter.Shell => autorun.Category == "Shell",
            _ => true
        };
    }

    private void SetFilter(AutorunFilter filter)
    {
        _filter = filter;
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterServices));
        OnPropertyChanged(nameof(IsFilterTasks));
        OnPropertyChanged(nameof(IsFilterDrivers));
        OnPropertyChanged(nameof(IsFilterShell));
        View.Refresh();
        NotifyCounts();
    }

    private void NotifyCounts()
    {
        VisibleCount = View.Cast<object>().Count();
        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(AllLabel));
        OnPropertyChanged(nameof(ServicesLabel));
        OnPropertyChanged(nameof(TasksLabel));
        OnPropertyChanged(nameof(DriversLabel));
        OnPropertyChanged(nameof(ShellLabel));
    }

    private static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open {target}: {ex.Message}");
        }
    }
}
