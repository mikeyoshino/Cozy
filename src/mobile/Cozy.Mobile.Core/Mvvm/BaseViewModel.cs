namespace Cozy.Mobile.Core.Mvvm;

/// <summary>Shared loading/error state and a safe async runner for every screen.</summary>
public abstract class BaseViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
  private bool _isBusy;
  private string? _error;

  public bool IsBusy
  {
    get => _isBusy;
    // Protected so a screen with its own request pipeline can own the busy flag; RunAsync below
    // keeps working exactly as before for every view model that uses it.
    protected set
    {
      if (SetProperty(ref _isBusy, value))
      {
        OnPropertyChanged(nameof(IsNotBusy));
      }
    }
  }

  public bool IsNotBusy => !IsBusy;

  public string? Error
  {
    get => _error;
    protected set
    {
      if (SetProperty(ref _error, value))
      {
        OnPropertyChanged(nameof(HasError));
      }
    }
  }

  public bool HasError => !string.IsNullOrWhiteSpace(Error);

  /// <summary>Called by the page when it appears; override to load data once.</summary>
  public virtual Task OnAppearingAsync() => Task.CompletedTask;

  protected async Task RunAsync(Func<Task> action)
  {
    if (IsBusy)
    {
      return;
    }

    IsBusy = true;
    Error = null;

    try
    {
      await action().ConfigureAwait(true);
    }
    catch (Exception exception)
    {
      Error = exception.Message;
    }
    finally
    {
      IsBusy = false;
    }
  }
}
