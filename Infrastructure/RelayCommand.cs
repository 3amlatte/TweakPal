using System.Windows.Input;

namespace TweakPal.Infrastructure;

/// <summary>Small command that supports sync or async handlers with a re-entrancy guard.</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Func<Task>? _asyncExecute;
    private readonly Func<object?, Task>? _asyncExecuteParameterized;
    private readonly Action? _execute;
    private readonly Action<object?>? _executeParameterized;
    private readonly Func<bool>? _canExecute;
    private readonly Func<object?, bool>? _canExecuteParameterized;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public RelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        _asyncExecute = execute;
        _canExecute = canExecute;
    }

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _executeParameterized = execute;
        _canExecuteParameterized = canExecute;
    }

    public RelayCommand(Func<object?, Task> execute, Func<object?, bool>? canExecute = null)
    {
        _asyncExecuteParameterized = execute;
        _canExecuteParameterized = canExecute;
    }

    public bool IsRunning { get; private set; }

    public bool CanExecute(object? parameter)
    {
        if (IsRunning) return false;
        if (_canExecuteParameterized is not null) return _canExecuteParameterized(parameter);
        return _canExecute?.Invoke() ?? true;
    }

    public event EventHandler? CanExecuteChanged;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        IsRunning = true;
        RaiseCanExecuteChanged();
        try
        {
            if (_asyncExecuteParameterized is not null) await _asyncExecuteParameterized(parameter);
            else if (_asyncExecute is not null) await _asyncExecute();
            else if (_executeParameterized is not null) _executeParameterized(parameter);
            else _execute?.Invoke();
        }
        catch (Exception ex)
        {
            AppLog.Error("Command execution failed", ex);
        }
        finally
        {
            IsRunning = false;
            RaiseCanExecuteChanged();
        }
    }
}
