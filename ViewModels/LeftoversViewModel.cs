using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class LeftoversViewModel : ObservableObject
{
    private readonly LeftoversService _service = new();
    private string _searchText = string.Empty;
    private bool _isBusy;
    private string _status = "Type a program or publisher name to search for leftover folders and registry keys.";
    private bool _hasSearched;

    public LeftoversViewModel()
    {
        ScanCommand = new RelayCommand(ScanAsync, () => !IsBusy && SearchText.Trim().Length >= 3);
        OpenCommand = new RelayCommand(Open, _ => !IsBusy);
        DeleteCommand = new RelayCommand(Delete, p => !IsBusy && p is LeftoverItem { IsFolder: true });
        CopyCommand = new RelayCommand(Copy, p => p is LeftoverItem);
    }

    public ObservableCollection<LeftoverItem> Results { get; } = [];

    public RelayCommand ScanCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand CopyCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value)) return;
            ScanCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(ScanText));
            OnPropertyChanged(nameof(ShowEmptyState));
            ScanCommand.RaiseCanExecuteChanged();
            OpenCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
            CopyCommand.RaiseCanExecuteChanged();
        }
    }

    public string ScanText => IsBusy ? "Searching…" : "Search";
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public bool HasResults => Results.Count > 0;
    public bool ShowEmptyState => !IsBusy && (_hasSearched ? Results.Count == 0 : true);

    private async Task ScanAsync()
    {
        if (IsBusy) return;
        var query = SearchText.Trim();
        if (query.Length < 3) return;

        IsBusy = true;
        _hasSearched = true;
        Results.Clear();
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ShowEmptyState));
        Status = "Searching common install folders and registry roots…";

        try
        {
            var items = await _service.ScanAsync(query);
            foreach (var item in items) Results.Add(item);

            OnPropertyChanged(nameof(HasResults));
            OnPropertyChanged(nameof(ShowEmptyState));
            Status = Results.Count == 0
                ? "No matching folders or registry keys were found. Try a shorter or different name."
                : $"{Results.Count} possible leftover{(Results.Count == 1 ? "" : "s")} found. Review before deleting anything.";
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            AppLog.Error("Leftover scan failed", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static void Open(object? parameter)
    {
        if (parameter is not LeftoverItem item) return;
        if (!item.IsFolder) return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{item.FullPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open {item.FullPath}: {ex.Message}");
        }
    }

    private static void Copy(object? parameter)
    {
        if (parameter is not LeftoverItem item) return;
        try { Clipboard.SetText(item.FullPath); }
        catch (Exception ex) { AppLog.Warn($"Could not copy {item.FullPath}: {ex.Message}"); }
    }

    private void Delete(object? parameter)
    {
        if (parameter is not LeftoverItem { IsFolder: true } item) return;

        var answer = MessageBox.Show(
            $"Move this folder to the Recycle Bin?\n\n{item.FullPath}\n\n" +
            "Make sure it does not belong to a program you still use.",
            "Delete leftover folder", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        var result = FileOperationsService.RecycleDirectory(item.FullPath);
        Status = result.Message;
        if (!result.Success) return;

        Results.Remove(item);
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ShowEmptyState));
    }
}
