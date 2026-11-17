namespace Cozy.Mobile.Core.Mvvm;

using System.Windows.Input;

/// <summary>Fire-and-forget safe async command (exceptions are surfaced through the view model).</summary>
public sealed class AsyncCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
{
  private bool _isRunning;

  public event EventHandler? CanExecuteChanged;

  public bool CanExecute(object? parameter) => !_isRunning && (canExecute?.Invoke() ?? true);

  public async void Execute(object? parameter)
  {
    if (!CanExecute(parameter))
    {
      return;
    }

    _isRunning = true;
    RaiseCanExecuteChanged();

    try
    {
      await execute().ConfigureAwait(true);
    }
    finally
    {
      _isRunning = false;
      RaiseCanExecuteChanged();
    }
  }

  public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
