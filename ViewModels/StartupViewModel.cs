using System.Collections.ObjectModel;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class StartupViewModel : ObservableObject
{
    private readonly StartupService _service = new();
    private string _status = string.Empty;
    private bool _isError;

    public StartupViewModel()
    {
        RefreshCommand = new RelayCommand(Reload);
        ToggleCommand = new RelayCommand(ToggleEntry);
        Reload();
    }

    public ObservableCollection<StartupEntry> Entries { get; } = [];
    public RelayCommand RefreshCommand { get; }
    public RelayCommand ToggleCommand { get; }

    public event Action? Changed;

    public int EnabledCount => Entries.Count(e => e.IsEnabled);
    public int TotalCount => Entries.Count;
    public bool HasEntries => Entries.Count > 0;
    public string SummaryText => $"{EnabledCount} enabled of {TotalCount} entries";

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

    public void Reload()
    {
        try
        {
            Entries.Clear();
            foreach (var entry in _service.Enumerate()) Entries.Add(entry);

            IsError = false;
            Status = TotalCount == 0
                ? "No startup entries found."
                : $"Found {TotalCount} startup entries.";
            NotifyCounts();
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not enumerate startup entries", ex);
        }
    }

    private void ToggleEntry(object? parameter)
    {
        if (parameter is not StartupEntry entry) return;

        if (entry.RequiresAdmin)
        {
            IsError = true;
            Status = "All-user startup entries can only be changed with administrator rights.";
            return;
        }

        bool target = !entry.IsEnabled;

        if (_service.SetEnabled(entry, target, out var error))
        {
            IsError = false;
            Status = $"{entry.Name} {(target ? "enabled" : "disabled")}.";
            NotifyCounts();
            Changed?.Invoke();
        }
        else
        {
            IsError = true;
            Status = error;
        }
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(EnabledCount));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(HasEntries));
        OnPropertyChanged(nameof(SummaryText));
    }
}
