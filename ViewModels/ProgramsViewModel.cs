using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Data;
using TweakPal.Infrastructure;
using TweakPal.Models;
using TweakPal.Services;
using TweakPal.Views;

namespace TweakPal.ViewModels;

public sealed class ProgramsViewModel : ObservableObject
{
    private readonly UninstallService _service = new();
    private string _searchText = string.Empty;
    private string _status = "Loading installed programs…";
    private bool _isError;
    private bool _isUninstalling;

    public ProgramsViewModel()
    {
        View = CollectionViewSource.GetDefaultView(Programs);
        View.Filter = Matches;

        RefreshCommand = new RelayCommand(Reload, () => !IsUninstalling);
        UninstallCommand = new RelayCommand(UninstallAsync, _ => !IsUninstalling);
        Reload();
    }

    public ObservableCollection<InstalledProgram> Programs { get; } = [];
    public ICollectionView View { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand UninstallCommand { get; }

    public bool IsUninstalling
    {
        get => _isUninstalling;
        private set
        {
            if (!Set(ref _isUninstalling, value)) return;
            OnPropertyChanged(nameof(CanInteract));
            RefreshCommand.RaiseCanExecuteChanged();
            UninstallCommand.RaiseCanExecuteChanged();
        }
    }

    public bool CanInteract => !IsUninstalling;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value)) return;
            View.Refresh();
            OnPropertyChanged(nameof(VisibleCount));
            OnPropertyChanged(nameof(HasResults));
            OnPropertyChanged(nameof(CountText));
        }
    }

    public int VisibleCount => View.Cast<object>().Count();
    public bool HasResults => VisibleCount > 0;

    public string CountText => Programs.Count == 0
        ? "No programs found"
        : $"{VisibleCount:N0} of {Programs.Count:N0} programs";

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
            Programs.Clear();
            foreach (var program in _service.Enumerate()) Programs.Add(program);
            View.Refresh();

            IsError = false;
            Status = $"Loaded {Programs.Count:N0} installed programs.";
            OnPropertyChanged(nameof(VisibleCount));
            OnPropertyChanged(nameof(HasResults));
            OnPropertyChanged(nameof(CountText));
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error("Could not enumerate installed programs", ex);
        }
    }

    private bool Matches(object item)
    {
        if (item is not InstalledProgram program) return false;
        if (_searchText.Length == 0) return true;

        return program.Name.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
               || program.Publisher.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
               || program.Version.Contains(_searchText, StringComparison.OrdinalIgnoreCase);
    }

    private async Task UninstallAsync(object? parameter)
    {
        if (IsUninstalling) return;
        if (parameter is not InstalledProgram program) return;

        if (!program.CanUninstall)
        {
            IsError = true;
            Status = $"{program.Name} does not provide an uninstall command.";
            return;
        }

        var silent = _service.GetSilentUninstall(program);
        var choice = UninstallDialog.Ask(
            Application.Current?.MainWindow,
            program,
            silent.Supported,
            silent.Description);

        if (choice == UninstallChoice.Cancel) return;

        if (choice == UninstallChoice.Manual)
        {
            LaunchManual(program);
            return;
        }

        if (!silent.Supported)
        {
            IsError = true;
            Status = silent.Description;
            return;
        }

        IsUninstalling = true;
        IsError = false;
        Status = $"Uninstalling {program.Name}…";

        try
        {
            var (success, message) = await _service.RunSilentAsync(program);
            Reload();
            IsError = !success;
            Status = message;
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error($"Could not uninstall {program.Name}", ex);
        }
        finally
        {
            IsUninstalling = false;
        }
    }

    private void LaunchManual(InstalledProgram program)
    {
        try
        {
            if (!TryLaunch(program, out var error))
            {
                IsError = true;
                Status = error;
                return;
            }

            IsError = false;
            Status = $"Launched the uninstaller for {program.Name}.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error($"Could not uninstall {program.Name}", ex);
        }
    }

    private static bool TryLaunch(InstalledProgram program, out string error)
    {
        error = string.Empty;
        var command = program.UninstallString.Trim();

        if (command.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            var match = Regex.Match(command, @"\{[0-9A-Fa-f\-]{36}\}");
            if (match.Success)
            {
                Process.Start(new ProcessStartInfo("msiexec.exe", $"/x {match.Value}") { UseShellExecute = true });
                return true;
            }
        }

        if (command.Contains(".msi", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo("msiexec.exe", $"/x \"{command.Trim('"')}\"") { UseShellExecute = true });
            return true;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c {command}",
            UseShellExecute = false,
            CreateNoWindow = true
        });

        return true;
    }
}
