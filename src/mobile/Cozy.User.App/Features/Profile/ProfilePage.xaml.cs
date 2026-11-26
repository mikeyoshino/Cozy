namespace Cozy.User.App.Features.Profile;

using Cozy.Mobile.Shared;

public partial class ProfilePage : ContentPage
{
  private readonly ProfileViewModel _viewModel;

  public ProfilePage()
  {
    InitializeComponent();
    _viewModel = ServiceHelper.Get<ProfileViewModel>();
    BindingContext = _viewModel;
  }

  private async void OnBookingsTapped(object? sender, TappedEventArgs e) =>
    await Navigation.PushAsync(new Cozy.User.App.Features.Bookings.BookingsPage());

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    await _viewModel.OnAppearingAsync();
  }
}
