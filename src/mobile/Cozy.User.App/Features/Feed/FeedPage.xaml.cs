namespace Cozy.User.App.Features.Feed;

using Cozy.Mobile.Shared;

public partial class FeedPage : ContentPage
{
  private readonly FeedViewModel _viewModel;

  private bool _isForYou = true;

  public FeedPage()
  {
    InitializeComponent();
    _viewModel = ServiceHelper.Get<FeedViewModel>();
    BindingContext = _viewModel;
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    await _viewModel.OnAppearingAsync();
  }

  private void OnForYouTapped(object? sender, TappedEventArgs e) => SelectTab(isForYou: true);

  private void OnFollowingTapped(object? sender, TappedEventArgs e) => SelectTab(isForYou: false);

  private async void OnSeeNearbyClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//radar");

  private async void OnHeroTapped(object? sender, TappedEventArgs e) => await Shell.Current.GoToAsync("//radar");

  private async void OnSocialCardTapped(object? sender, TappedEventArgs e) => await Shell.Current.GoToAsync("//community");

  private void SelectTab(bool isForYou)
  {
    if (_isForYou == isForYou)
    {
      return;
    }

    _isForYou = isForYou;

    ForYouContent.IsVisible = isForYou;
    FollowingEmpty.IsVisible = !isForYou;

    ForYouUnderline.IsVisible = isForYou;
    FollowingUnderline.IsVisible = !isForYou;

    ForYouTabLabel.TextColor = isForYou ? Ink : Sub;
    ForYouTabLabel.FontAttributes = isForYou ? FontAttributes.Bold : FontAttributes.None;
    FollowingTabLabel.TextColor = isForYou ? Sub : Ink;
    FollowingTabLabel.FontAttributes = isForYou ? FontAttributes.None : FontAttributes.Bold;
  }

  private static Color Ink => (Color)Application.Current!.Resources["CozyInk"];

  private static Color Sub => (Color)Application.Current!.Resources["CozySub"];
}
