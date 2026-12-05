using System.Windows;
using TweakPal.Infrastructure;
using TweakPal.Services;

namespace TweakPal.ViewModels;

public sealed class SystemRepairViewModel : ObservableObject
{
    private readonly ElevatedToolService _service = new();
    private bool _isBusy;
    private string _status = "System File Checker and DISM can repair damaged Windows files.";
    private string _logText = string.Empty;
    private bool _isError;
    private string _activeTask = string.Empty;

    public SystemRepairViewModel()
    {
        RunSfcCommand = new RelayCommand(() => RunAsync(ElevatedTool.Sfc), () => !IsBusy);
        RunDismCommand = new RelayCommand(() => RunAsync(ElevatedTool.Dism), () => !IsBusy);
    }

    public RelayCommand RunSfcCommand { get; }
    public RelayCommand RunDismCommand { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            OnPropertyChanged(nameof(CanRun));
            OnPropertyChanged(nameof(SfcText));
            OnPropertyChanged(nameof(DismText));
            RunSfcCommand.RaiseCanExecuteChanged();
            RunDismCommand.RaiseCanExecuteChanged();
        }
    }

    public bool CanRun => !IsBusy;

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string LogText
    {
        get => _logText;
        private set => Set(ref _logText, value);
    }

    public bool IsError
    {
        get => _isError;
        private set => Set(ref _isError, value);
    }

    public string SfcText => IsBusy && _activeTask == "SFC" ? "Running SFC…" : "Run SFC";
    public string DismText => IsBusy && _activeTask == "DISM" ? "Running DISM…" : "Run DISM";

    private async Task RunAsync(ElevatedTool tool)
    {
        if (IsBusy) return;

        var name = tool == ElevatedTool.Sfc ? "System File Checker" : "DISM image repair";
        var answer = MessageBox.Show(
            $"{name} needs administrator approval and can take a long time.\n\n" +
            "Keep the PC powered on and avoid closing TweakPal until it finishes. " +
            "It does not delete personal files.\n\nContinue?",
            "TweakPal", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        IsBusy = true;
        IsError = false;
        _activeTask = tool == ElevatedTool.Sfc ? "SFC" : "DISM";
        Status = tool == ElevatedTool.Sfc
            ? "Running System File Checker. Approve the administrator prompt if it appears…"
            : "Running DISM image repair. Approve the administrator prompt if it appears…";
        LogText = string.Empty;
        OnPropertyChanged(nameof(SfcText));
        OnPropertyChanged(nameof(DismText));

        try
        {
            var progress = new Progress<string>(text => LogText = text);
            var result = await _service.RunAsync(tool, null, progress);
            IsError = !result.Success;
            Status = result.Message;
            if (!string.IsNullOrEmpty(result.Log)) LogText = result.Log;
        }
        catch (Exception ex)
        {
            IsError = true;
            Status = ex.Message;
            AppLog.Error($"System repair {tool} failed", ex);
        }
        finally
        {
            IsBusy = false;
            _activeTask = string.Empty;
        }
    }
}
