namespace Cozy.User.App.Features.Radar;

using System.Collections.ObjectModel;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Mvvm;

public sealed class RadarViewModel : BaseViewModel
{
  // Bangkok city centre until the device location service is wired.
  private const double Latitude = 13.7563;
  private const double Longitude = 100.5018;
  private const double RadiusKm = 10;

  private readonly ICozyApi _api;

  public RadarViewModel(ICozyApi api)
  {
    _api = api;
    SearchCommand = new AsyncCommand(LoadAsync);
  }

  public ObservableCollection<RadarVenue> Venues { get; } = [];

  public AsyncCommand SearchCommand { get; }

  public override Task OnAppearingAsync() => Venues.Count == 0 ? LoadAsync() : Task.CompletedTask;

  private Task LoadAsync() => RunAsync(async () =>
  {
    var result = await _api.SearchRadarAsync(new SearchRadarQuery(Latitude, Longitude, RadiusKm, null));

    if (!result.Success || result.Data is null)
    {
      Error = result.Message ?? "ค้นหาร้านไม่สำเร็จ";
      return;
    }

    Venues.Clear();

    foreach (var venue in result.Data.Venues)
    {
      Venues.Add(venue);
    }
  });
}
