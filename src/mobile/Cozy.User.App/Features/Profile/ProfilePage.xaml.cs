namespace Cozy.User.App.Features.Profile;

using Cozy.Mobile.Shared;
using Cozy.Mobile.Core.Social;

public partial class ProfilePage : ContentPage, IDisposable
{
  private readonly ProfileViewModel _viewModel;
  private bool _disposed;

  public ProfilePage()
  {
    InitializeComponent();
    _viewModel = ServiceHelper.Get<ProfileViewModel>();
    BindingContext = _viewModel;
  }

  private async void OnBookingsTapped(object? sender, TappedEventArgs e) =>
    await Navigation.PushAsync(new Cozy.User.App.Features.Bookings.BookingsPage());

  private async void OnEditClicked(object? sender, EventArgs e)
  {
    if (!_disposed && _viewModel.IsSignedIn)
      await Navigation.PushAsync(ServiceHelper.Get<ProfileEditorPage>());
  }

  private async void OnSocialSettingsClicked(object? sender, EventArgs e)
  {
    if (!_disposed && _viewModel.IsSignedIn)
    {
      var action = await DisplayActionSheetAsync(SocialText.Get("social.profile"), SocialText.Get("social.cancel"), null,
        SocialText.Get("social.public_photos"), SocialText.Get("social.notifications"));
      if (action == SocialText.Get("social.public_photos")) await Navigation.PushAsync(new Features.Community.ProfileGalleryPage());
      else if (action == SocialText.Get("social.notifications"))
      {
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
          await Permissions.RequestAsync<Permissions.PostNotifications>();
#endif
        var push = ServiceHelper.Get<Features.Community.NativePushCoordinator>();
        await push.ActivateAsync();
        await DisplayAlertAsync(SocialText.Get("social.notifications"), push.State, SocialText.Get("social.ok"));
      }
    }
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    if (!_disposed) await _viewModel.OnAppearingAsync();
  }

  protected override void OnDisappearing()
  {
    _viewModel.Deactivate();
    base.OnDisappearing();
  }

  public void Dispose()
  {
    if (_disposed) return;
    _disposed = true;
    _viewModel.Dispose();
    BindingContext = null;
  }
}
