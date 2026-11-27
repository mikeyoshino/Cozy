namespace Cozy.User.App.Features.Authentication;

using Cozy.User.App.Features.Startup;

public partial class AuthBootstrapPage : ContentPage
{
  private bool _introPlayed;

  public AuthBootstrapPage()
  {
    InitializeComponent();
    ShowChecking();
  }

  public event EventHandler? RetryRequested;

  public void ShowChecking()
  {
    StatusTitle.Text = AuthText.Get("auth.state.checking");
    StatusMessage.Text = string.Empty;
    RetryButton.Text = AuthText.Retry;
    RetryButton.IsVisible = false;
  }

  public void ShowRetry(string message)
  {
    StatusTitle.Text = AuthText.Get("auth.state.retry.title");
    StatusMessage.Text = string.IsNullOrWhiteSpace(message) ? AuthText.Get("auth.state.retry.message.default") : message;
    RetryButton.Text = AuthText.Retry;
    RetryButton.IsVisible = true;
  }

  public async Task PlaySplashAsync(Task readinessTask)
  {
    if (_introPlayed || Splash is not StartupSplash splash)
    {
      return;
    }

    _introPlayed = true;
    await splash.ShowUntilReadyAsync(readinessTask);
    SplashHost.Remove(splash);
    splash.Handler?.DisconnectHandler();
  }

  private void OnRetryClicked(object? sender, EventArgs e) => RetryRequested?.Invoke(this, EventArgs.Empty);
}
