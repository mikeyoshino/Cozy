namespace Cozy.Club.Web.Components.UI.Forms;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

public partial class CozyLocationPicker
{
  [Parameter] public string Id { get; set; } = $"location-{Guid.NewGuid():N}";
  [Parameter] public string? Label { get; set; }
  [Parameter] public string? Error { get; set; }
  [Parameter] public CozyLocation? Value { get; set; }
  [Parameter] public EventCallback<CozyLocation?> ValueChanged { get; set; }

  [Inject] private IConfiguration Configuration { get; set; } = default!;
  [Inject] private IJSRuntime JS { get; set; } = default!;
  [Inject] private IStringLocalizer<MapResource> L { get; set; } = default!;

  private ElementReference _dialog;
  private IJSObjectReference? _module;
  private DotNetObjectReference<CozyLocationPicker>? _reference;
  private string? _address, _latitude, _longitude;
  private bool _open, _initialize, _submitted;
  private int _session;
  private string _status = "Loading";

  private bool Manual => _status is "NoKey" or "LoadFailed" or "AccessDenied";
  private bool Busy => _status is "Loading" or "Searching";
  private string? AddressError => _submitted && (string.IsNullOrWhiteSpace(_address) || _address.Trim().Length > 500)
    ? L["AddressError"].Value : null;
  private string? LatitudeError => _submitted && !TryCoordinate(_latitude, 90, out _) ? L["LatitudeError"].Value : null;
  private string? LongitudeError => _submitted && !TryCoordinate(_longitude, 180, out _) ? L["LongitudeError"].Value : null;

  private string Coordinates(double latitude, double longitude) => L["Coordinates", latitude, longitude];

  private static bool TryCoordinate(string? text, int limit, out double value) =>
    double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && Math.Abs(value) <= limit;

  private bool TryCoordinates(out double latitude, out double longitude)
  {
    var hasLatitude = TryCoordinate(_latitude, 90, out latitude);
    return TryCoordinate(_longitude, 180, out longitude) && hasLatitude;
  }

  private void Open()
  {
    _open = true;
    _submitted = false;
    _address = Value?.Address;
    _latitude = Value?.Latitude.ToString("R", CultureInfo.InvariantCulture);
    _longitude = Value?.Longitude.ToString("R", CultureInfo.InvariantCulture);
    StartMap();
  }

  private void StartMap()
  {
    _session++;
    _status = string.IsNullOrWhiteSpace(Configuration["GoogleMaps:BrowserKey"]) ? "NoKey" : "Loading";
    _initialize = true;
  }

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (!_initialize)
    {
      return;
    }

    _initialize = false;
    var session = _session;
    _module ??= await JS.InvokeAsync<IJSObjectReference>("import", $"./{Assets["Components/UI/Forms/CozyLocationPicker.razor.js"]}");
    if (!_open || session != _session)
    {
      return;
    }

    _reference ??= DotNetObjectReference.Create(this);
    var position = TryCoordinates(out var lat, out var lng) ? new { lat, lng } : null;
    await _module.InvokeVoidAsync("open", Id, _dialog, _reference, session, new
    {
      browserKey = Configuration["GoogleMaps:BrowserKey"]?.Trim(),
      mapId = Configuration["GoogleMaps:MapId"],
      language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
      frameUrl = Assets["location-map.html"],
      mapLabel = L["Map"].Value,
      search = L["Search"].Value,
      marker = L["Marker"].Value,
      position
    });
  }

  [JSInvokable]
  public Task UpdateMap(int session, string status, bool replace, double? latitude, double? longitude, string? address)
  {
    if (!_open || session != _session)
    {
      return Task.CompletedTask;
    }

    _status = status;
    if (replace)
    {
      _latitude = latitude?.ToString("R", CultureInfo.InvariantCulture);
      _longitude = longitude?.ToString("R", CultureInfo.InvariantCulture);
      _address = address;
    }

    return InvokeAsync(StateHasChanged);
  }

  private async Task SaveAsync()
  {
    _submitted = true;
    if (!_open || Busy || AddressError is not null || !TryCoordinates(out var latitude, out var longitude))
    {
      return;
    }

    var location = new CozyLocation(_address!.Trim(), latitude, longitude);
    await CloseAsync();
    await ValueChanged.InvokeAsync(location);
  }

  private async Task CloseAsync()
  {
    _session++;
    _open = false;
    _initialize = false;
    if (_module is not null)
    {
      await _module.InvokeVoidAsync("close", Id);
    }
  }

  public async ValueTask DisposeAsync()
  {
    try
    {
      await CloseAsync();
      if (_module is not null)
      {
        await _module.DisposeAsync();
      }
    }
    catch (JSDisconnectedException)
    {
      // The browser already disposed the map when the circuit disconnected.
    }
    finally
    {
      _reference?.Dispose();
    }
  }
}
