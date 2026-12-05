using System.Collections.ObjectModel;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class BackupViewModel : ObservableObject
{
    private readonly DriverHistoryService _historyService = new();
    private bool _isBusy;
    private string _status = "Back up the current driver store so you can roll back after an update.";
    private bool _isError;
    private bool _showHistory;

    public BackupViewModel()
    {
        CreateCommand = new RelayCommand(CreateAsync, () => !IsBusy);
        RefreshCommand = new RelayCommand(Reload, () => !IsBusy);
        RestoreCommand = new RelayCommand(RestoreAsync, _ => !IsBusy);
        DeleteCommand = new RelayCommand(Delete, _ => !IsBusy);
        OpenFolderCommand = new RelayCommand(() => BackupService.OpenFolder());
        ClearHistoryCommand = new RelayCommand(ClearHistory, () => !IsBusy);
        Reload();
    }

    public ObservableCollection<DriverBackup> Backups { get; } = [];
    public ObservableCollection<DriverHistoryEntry> History { get; } = [];

    public bool ShowBackups => !_showHistory;
    public bool ShowHistory => _showHistory;

    public bool IsBackupsTab
    {
        get => !_showHistory;
        set { if (value) SetTab(false); }
    }

    public bool IsHistoryTab
    {
        get => _showHistory;
        set { if (value) SetTab(true); }
    }

    public bool HasBackups => Backups.Count > 0;
    public string BackupCountText => Backups.Count == 0
        ? "No backups yet"
        : $"{Backups.Count} backup{(Backups.Count == 1 ? "" : "s")}";

    public bool HasHistory => History.Count > 0;
    public string HistoryCountText => History.Count == 0
        ? "No driver updates recorded yet"
        : $"{History.Count} update{(History.Count == 1 ? "" : "s")} recorded";

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            CreateCommand.RaiseCanExecuteChanged();
            RefreshCommand.RaiseCanExecuteChanged();
            RestoreCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(CanEdit));
        }
    }

    public bool CanEdit => !IsBusy;

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public RelayCommand CreateCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand RestoreCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand ClearHistoryCommand { get; }

    public void Reload()
    {
        Backups.Clear();
        foreach (var backup in BackupService.List()) Backups.Add(backup);
        OnPropertyChanged(nameof(HasBackups));
        OnPropertyChanged(nameof(BackupCountText));

        History.Clear();
        foreach (var entry in _historyService.Load()) History.Add(entry);
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HistoryCountText));
    }

    private void SetTab(bool history)
    {
        if (_showHistory == history) return;
        _showHistory = history;
        OnPropertyChanged(nameof(ShowBackups));
        OnPropertyChanged(nameof(ShowHistory));
        OnPropertyChanged(nameof(IsBackupsTab));
        OnPropertyChanged(nameof(IsHistoryTab));
    }

    private void ClearHistory()
    {
        if (History.Count == 0) return;

        var owner = Application.Current?.MainWindow;
        const string message = "Clear the driver update history?\n\nThe installed drivers are not affected.";
        var answer = owner is null
            ? MessageBox.Show(message, "Clear history", MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(owner, message, "Clear history", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes) return;

        _historyService.Clear();
        History.Clear();
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HistoryCountText));
        Status = "Driver update history cleared.";
    }

    /// <summary>Adds sample rows for screenshots only; nothing is persisted.</summary>
    public void PrepareDemoHistory()
    {
        History.Clear();
        History.Add(new DriverHistoryEntry
        {
            TimestampUtc = DateTime.UtcNow.AddDays(-1).AddHours(-2),
            Device = "NVIDIA GeForce RTX 5070 Ti",
            OldVersion = "32.0.15.6094",
            NewVersion = "32.0.16.2101",
            Success = true,
            Message = "Installed through Windows Update."
        });
        History.Add(new DriverHistoryEntry
        {
            TimestampUtc = DateTime.UtcNow.AddDays(-4),
            Device = "Realtek Gaming 2.5GbE Family Controller",
            OldVersion = "10.54.1111.2021",
            NewVersion = "1125.30.50.508",
            Success = true,
            Message = "Installed through the Microsoft Update Catalog."
        });
        History.Add(new DriverHistoryEntry
        {
            TimestampUtc = DateTime.UtcNow.AddDays(-9),
            Device = "AMD High Definition Audio Device",
            OldVersion = "10.0.1.21",
            NewVersion = "10.0.1.42",
            Success = false,
            Message = "The driver package could not be installed."
        });

        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(HistoryCountText));
    }

    private async Task CreateAsync()
    {
        IsBusy = true;
        IsError = false;
        Status = "Requesting administrator access…";

        try
        {
            var progress = new Progress<PlanStatus>(status =>
            {
                if (status.Message.Length > 0) Status = status.Message;
            });

            var result = await BackupService.CreateAsync(progress);
            if (result.Success)
            {
                var item = result.Items.FirstOrDefault();
                Status = item?.Message ?? "Driver backup created.";
                Reload();
            }
            else
            {
                IsError = true;
                Status = result.Error ?? "The driver backup could not be created.";
            }
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Driver backup failed", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RestoreAsync(object? parameter)
    {
        if (parameter is not DriverBackup backup) return;

        var owner = Application.Current?.MainWindow;
        var answer = owner is null
            ? MessageBox.Show(
                $"Restore {backup.DriverCount} driver package(s) from {backup.CreatedText}?\n\n" +
                "Windows may briefly interrupt devices while the drivers are reinstalled.",
                "Restore drivers", MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(owner,
                $"Restore {backup.DriverCount} driver package(s) from {backup.CreatedText}?\n\n" +
                "Windows may briefly interrupt devices while the drivers are reinstalled.",
                "Restore drivers", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        IsBusy = true;
        IsError = false;
        Status = "Requesting administrator access…";

        try
        {
            var result = await BackupService.RestoreAsync(backup, new Progress<PlanStatus>(s =>
            {
                if (s.Message.Length > 0) Status = s.Message;
            }));

            if (result.Success)
            {
                Status = "Driver packages restored.";
            }
            else
            {
                IsError = true;
                Status = result.Error ?? "The restore did not complete.";
            }
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Driver restore failed", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Delete(object? parameter)
    {
        if (parameter is not DriverBackup backup) return;

        var owner = Application.Current?.MainWindow;
        var answer = owner is null
            ? MessageBox.Show(
                $"Delete the backup from {backup.CreatedText}?\n\nThis removes {backup.Summary} from disk.",
                "Delete backup", MessageBoxButton.YesNo, MessageBoxImage.Warning)
            : MessageBox.Show(owner,
                $"Delete the backup from {backup.CreatedText}?\n\nThis removes {backup.Summary} from disk.",
                "Delete backup", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        BackupService.Delete(backup);
        Reload();
        IsError = false;
        Status = "Backup deleted.";
    }
}
