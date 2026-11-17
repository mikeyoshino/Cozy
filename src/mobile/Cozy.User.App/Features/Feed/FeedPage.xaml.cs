namespace Cozy.User.App.Features.Feed;

using Cozy.Mobile.Shared;

public partial class FeedPage : ContentPage
{
  private readonly FeedViewModel _viewModel;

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
}
