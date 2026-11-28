namespace Cozy.User.App.Features.Profile;

using Cozy.Mobile.Core.Profiles;
using Cozy.Contracts.Features.Profiles;

public partial class ProfileEditorPage : ContentPage, IDisposable
{
  private readonly ProfileEditorViewModel _viewModel;
  private Window? _attachedWindow;
  private bool _isCompletion;
  private bool _disposed;

  public ProfileEditorPage(ProfileEditorViewModel viewModel)
  {
    InitializeComponent();
    _viewModel = viewModel;
    BindingContext = viewModel;
    _viewModel.Saved += OnSaved;
  }

  public event EventHandler<ProfileSavedEventArgs>? Saved;
  public event EventHandler? Cancelled;

  public void ConfigureCompletion(string expectedToken)
  {
    _isCompletion = true;
    _viewModel.ConfigureCompletion(expectedToken);
    TitleLabel.Text = Title = ProfileText.Complete;
    CancelButton.Text = ProfileText.SignOut;
  }

  public void ShowRemainingRequirements(OwnProfileDto profile) => _viewModel.ShowRemainingRequirements(profile);

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    if (_disposed) return;
    if (_attachedWindow is null && Window is { } window)
    {
      _attachedWindow = window;
      window.Destroying += OnWindowDestroying;
    }
    await _viewModel.OnAppearingAsync();
  }

  private void OnNameCompleted(object? sender, EventArgs args) => BioEditor.Focus();

  private async void OnSaved(object? sender, ProfileSavedEventArgs args)
  {
    if (_disposed) return;
    if (_isCompletion) { Saved?.Invoke(this, args); return; }
    if (Navigation.NavigationStack.LastOrDefault() == this)
    {
      await Navigation.PopAsync();
      Dispose();
    }
  }

  private async void OnCancelClicked(object? sender, EventArgs args)
  {
    if (_disposed) return;
    if (_isCompletion) { Cancelled?.Invoke(this, EventArgs.Empty); return; }
    _viewModel.CancelPendingWork();
    await Navigation.PopAsync();
    Dispose();
  }

  protected override bool OnBackButtonPressed()
  {
    if (_isCompletion) return true;
    Dispose();
    return base.OnBackButtonPressed();
  }

  private void OnWindowDestroying(object? sender, EventArgs args) => Dispose();

  public void Dispose()
  {
    if (_disposed) return;
    _disposed = true;
    if (_attachedWindow is not null) _attachedWindow.Destroying -= OnWindowDestroying;
    _attachedWindow = null;
    NameField.Completed -= OnNameCompleted;
    CancelButton.Clicked -= OnCancelClicked;
    _viewModel.Saved -= OnSaved;
    _viewModel.Dispose();
    Saved = null;
    Cancelled = null;
    BindingContext = null;
    NameField.Text = "";
    BioEditor.Text = "";
    ArtistsField.Text = "";
    BirthDatePicker.Date = null;
    BindableLayout.SetItemsSource(GenresLayout, null);
    NameField.Handler?.DisconnectHandler();
    BioEditor.Handler?.DisconnectHandler();
    ArtistsField.Handler?.DisconnectHandler();
    BirthDatePicker.Handler?.DisconnectHandler();
  }
}
