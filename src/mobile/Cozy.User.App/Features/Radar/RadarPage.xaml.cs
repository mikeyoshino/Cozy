namespace Cozy.User.App.Features.Radar;

using Cozy.Mobile.Shared;

public partial class RadarPage : ContentPage
{
  private readonly RadarViewModel _viewModel;

  public RadarPage()
  {
    InitializeComponent();
    _viewModel = ServiceHelper.Get<RadarViewModel>();
    BindingContext = _viewModel;
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    await _viewModel.OnAppearingAsync();
  }
}
