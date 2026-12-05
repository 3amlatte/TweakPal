using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using TweakPal.Infrastructure;
using TweakPal.Models;

namespace TweakPal.ViewModels;

public enum DriverFilter
{
    All,
    Outdated,
    UpToDate,
    Unknown
}

public enum DriversSection
{
    Drivers,
    Backup
}

public sealed class DriversViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private string _searchText = string.Empty;
    private DriverFilter _filter = DriverFilter.All;
    private DriversSection _section = DriversSection.Drivers;
    private BackupViewModel? _backup;

    public DriversViewModel(MainViewModel main)
    {
        _main = main;
        View = CollectionViewSource.GetDefaultView(main.Devices);
        View.Filter = Matches;
        TogglePinCommand = new RelayCommand(TogglePin, p => p is DeviceDriver);

        main.Devices.CollectionChanged += (_, e) =>
        {
            if (e.NewItems is not null)
            {
                foreach (DeviceDriver device in e.NewItems) device.PropertyChanged += OnDeviceChanged;
            }

            if (e.OldItems is not null)
            {
                foreach (DeviceDriver device in e.OldItems) device.PropertyChanged -= OnDeviceChanged;
            }
        };
    }

    public ICollectionView View { get; }
    public RelayCommand TogglePinCommand { get; }

    public BackupViewModel? Backup
    {
        get => _backup;
        set
        {
            if (!Set(ref _backup, value)) return;
            OnPropertyChanged(nameof(HasBackup));
        }
    }

    public bool HasBackup => _backup is not null;

    public bool IsDriversMode
    {
        get => _section == DriversSection.Drivers;
        set { if (value) SetSection(DriversSection.Drivers); }
    }

    public bool IsBackupMode
    {
        get => _section == DriversSection.Backup;
        set { if (value) SetSection(DriversSection.Backup); }
    }

    public bool ShowDrivers => _section == DriversSection.Drivers;
    public bool ShowBackup => _section == DriversSection.Backup;

    public void SetSection(DriversSection section)
    {
        if (_section == section) return;
        _section = section;
        OnPropertyChanged(nameof(IsDriversMode));
        OnPropertyChanged(nameof(IsBackupMode));
        OnPropertyChanged(nameof(ShowDrivers));
        OnPropertyChanged(nameof(ShowBackup));

        if (section == DriversSection.Backup) _backup?.Reload();
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value)) return;
            RefreshFilter();
        }
    }

    public bool IsFilterAll
    {
        get => _filter == DriverFilter.All;
        set { if (value) SetFilter(DriverFilter.All); }
    }

    public bool IsFilterOutdated
    {
        get => _filter == DriverFilter.Outdated;
        set { if (value) SetFilter(DriverFilter.Outdated); }
    }

    public bool IsFilterUpToDate
    {
        get => _filter == DriverFilter.UpToDate;
        set { if (value) SetFilter(DriverFilter.UpToDate); }
    }

    public bool IsFilterUnknown
    {
        get => _filter == DriverFilter.Unknown;
        set { if (value) SetFilter(DriverFilter.Unknown); }
    }

    public int VisibleCount { get; private set; }
    public bool HasResults => VisibleCount > 0;    public int SelectedCount => _main.Devices.Count(d => d.HasUpdate && d.IsSelected);
    public bool HasSelection => SelectedCount > 0;

    public string AllLabel => $"All {_main.Devices.Count}";
    public string OutdatedLabel => $"Outdated {_main.OutdatedCount}";
    public string UpToDateLabel => $"Up to date {_main.UpToDateCount}";
    public string UnknownLabel => $"Unknown {_main.UnknownCount}";
    public string CountText => $"{_main.Devices.Count} devices detected";
    public string UpdateSelectedText => HasSelection ? $"Update selected ({SelectedCount})" : "Update selected";

    public string EmptyTitle => _searchText.Length > 0
        ? "No drivers match your search"
        : _filter == DriverFilter.Outdated
            ? "Everything is up to date"
            : "No drivers to show";

    public string EmptyDetail => _searchText.Length > 0
        ? "Try a different device name or clear the search."
        : _filter == DriverFilter.Outdated
            ? "None of your devices need a new driver right now."
            : "Run a scan to populate the device list.";

    public RelayCommand UpdateAllCommand => _main.UpdateAllCommand;
    public RelayCommand UpdateSelectedCommand => _main.UpdateSelectedCommand;
    public RelayCommand UpdateOneCommand => _main.UpdateOneCommand;
    public RelayCommand ScanCommand => _main.ScanCommand;
    public bool IsScanning => _main.IsScanning;
    public string ScanCtaText => _main.ScanCtaText;

    public void SetFilter(DriverFilter filter)
    {
        _filter = filter;
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterOutdated));
        OnPropertyChanged(nameof(IsFilterUpToDate));
        OnPropertyChanged(nameof(IsFilterUnknown));
        RefreshFilter();
    }

    public void Refresh()
    {
        View.Refresh();
        UpdateCounts();
        OnPropertyChanged(nameof(AllLabel));
        OnPropertyChanged(nameof(OutdatedLabel));
        OnPropertyChanged(nameof(UpToDateLabel));
        OnPropertyChanged(nameof(UnknownLabel));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(UpdateSelectedText));
    }

    public void RefreshFilter()
    {
        View.Refresh();
        UpdateCounts();
    }

    private void UpdateCounts()
    {
        VisibleCount = View.Cast<object>().Count();
        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyDetail));
    }

    private void TogglePin(object? parameter)
    {
        if (parameter is not DeviceDriver device) return;
        if (device.IsPinned) _main.UnpinDriver(device);
        else _main.PinDriver(device);
    }

    private bool Matches(object item)
    {
        if (item is not DeviceDriver device) return false;

        if (!_main.Settings.ShowInboxDrivers && device.IsInbox) return false;

        switch (_filter)
        {
            case DriverFilter.Outdated when !device.HasUpdate:
            case DriverFilter.UpToDate when device.HasUpdate || device.IsUnknown:
            case DriverFilter.Unknown when !device.IsUnknown:
                return false;
        }

        if (_searchText.Length == 0) return true;

        return device.Name.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
               || device.ClassDisplay.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
               || device.ProviderDisplay.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
               || device.NewVersion.Contains(_searchText, StringComparison.OrdinalIgnoreCase);
    }

    private void OnDeviceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DeviceDriver.IsSelected) or nameof(DeviceDriver.HasUpdate))
        {
            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(UpdateSelectedText));
            _main.UpdateSelectedCommand.RaiseCanExecuteChanged();
        }
    }
}
