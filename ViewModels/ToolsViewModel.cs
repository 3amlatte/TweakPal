using System.Collections.ObjectModel;
using TweakPal.Infrastructure;

namespace TweakPal.ViewModels;

public sealed class ToolTab : ObservableObject
{
    private bool _isSelected;

    public string Title { get; init; } = string.Empty;
    public string Glyph { get; init; } = string.Empty;
    public object Content { get; init; } = new();

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

public sealed class ToolsViewModel : ObservableObject, IDisposable
{
    private ToolTab _selectedTab;

    public ToolsViewModel()
    {
        Startup = new StartupViewModel();
        Programs = new ProgramsViewModel();
        Updates = new UpdatesViewModel();
        Storage = new StorageViewModel();
        Hardware = new HardwareViewModel();
        Security = new SecurityViewModel();
        Performance = new PerformanceViewModel();
        Restore = new RestoreViewModel();
        SystemRepair = new SystemRepairViewModel();
        Network = new NetworkViewModel();
        Leftovers = new LeftoversViewModel();
        Autoruns = new AutorunsViewModel();

        Tabs =
        [
            new ToolTab { Title = "Startup", Glyph = "\uE7F8", Content = Startup },
            new ToolTab { Title = "Programs", Glyph = "\uE71D", Content = Programs },
            new ToolTab { Title = "Updates", Glyph = "\uE896", Content = Updates },
            new ToolTab { Title = "Battery", Glyph = "\uE83F", Content = Hardware },
            new ToolTab { Title = "Security", Glyph = "\uEA18", Content = Security },
            new ToolTab { Title = "Performance", Glyph = "\uE9D9", Content = Performance },
            new ToolTab { Title = "Restore", Glyph = "\uE81C", Content = Restore },
            new ToolTab { Title = "System repair", Glyph = "\uE90F", Content = SystemRepair },
            new ToolTab { Title = "Network", Glyph = "\uE774", Content = Network },
            new ToolTab { Title = "Leftovers", Glyph = "\uE74D", Content = Leftovers },
            new ToolTab { Title = "Autoruns", Glyph = "\uE7F4", Content = Autoruns }
        ];

        _selectedTab = Tabs[0];
        _selectedTab.IsSelected = true;

        SelectTabCommand = new RelayCommand(parameter =>
        {
            if (parameter is ToolTab tab) SelectedTab = tab;
        });
    }

    public StartupViewModel Startup { get; }
    public ProgramsViewModel Programs { get; }
    public UpdatesViewModel Updates { get; }
    public StorageViewModel Storage { get; }
    public HardwareViewModel Hardware { get; }
    public SecurityViewModel Security { get; }
    public PerformanceViewModel Performance { get; }
    public RestoreViewModel Restore { get; }
    public SystemRepairViewModel SystemRepair { get; }
    public NetworkViewModel Network { get; }
    public LeftoversViewModel Leftovers { get; }
    public AutorunsViewModel Autoruns { get; }

    public ObservableCollection<ToolTab> Tabs { get; }
    public RelayCommand SelectTabCommand { get; }

    public ToolTab SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (ReferenceEquals(_selectedTab, value)) return;
            _selectedTab.IsSelected = false;
            _selectedTab = value;
            value.IsSelected = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Current));
            Activate(value.Content);
        }
    }

    public object Current => SelectedTab.Content;

    public void OnActivated() => Activate(SelectedTab.Content);

    private void Activate(object content)
    {
        if (content is PerformanceViewModel performance) performance.Start();
        else Performance.Stop();

        if (content is UpdatesViewModel updates) _ = updates.EnsureLoadedAsync();
        if (content is RestoreViewModel restore) _ = restore.EnsureLoadedAsync();
        if (content is HardwareViewModel hardware) hardware.RefreshBatteryIfStale(TimeSpan.FromSeconds(30));
        if (content is SecurityViewModel security) _ = security.EnsureLoadedAsync();
        if (content is NetworkViewModel network) _ = network.EnsureLoadedAsync();
        if (content is AutorunsViewModel autoruns) _ = autoruns.EnsureLoadedAsync();
    }

    public void Dispose()
    {
        Storage.Dispose();
        Performance.Stop();
        Updates.Dispose();
        Hardware.Dispose();
        Security.Dispose();
        Network.Dispose();
        Restore.Dispose();
        GC.SuppressFinalize(this);
    }
}
