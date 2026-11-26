namespace Cozy.Club.Web.Components.Studio;

using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

public partial class StudioVenueContext
{
  [Inject] private ClubApiClient Api { get; set; } = default!;
  [Inject] private AuthenticationStateProvider Authentication { get; set; } = default!;
  [Parameter] public ClubPermission? Required { get; set; }
  [Parameter, EditorRequired] public RenderFragment<StudioVenue> ChildContent { get; set; } = default!;
  [SupplyParameterFromQuery(Name = "venue")] private string? RequestedVenue { get; set; }
  private StudioVenue? Venue { get; set; }
  private string? Error { get; set; }
  private bool Busy { get; set; }
  private string? _loadedQuery;
  private bool _initialized;
  private int _revision;

  protected override Task OnParametersSetAsync()
  {
    if (!RendererInfo.IsInteractive)
    {
      Busy = true;
      return Task.CompletedTask;
    }

    if (_initialized && RequestedVenue == _loadedQuery)
    {
      return Task.CompletedTask;
    }

    _initialized = true;
    _loadedQuery = RequestedVenue;
    return LoadAsync();
  }

  private async Task LoadAsync()
  {
    int revision = ++_revision;
    Busy = true;
    Error = null;
    Venue = null;
    try
    {
      var branches = await Api.GetAsync<ClubVenueSummary[]>("api/v1/club/venues/mine");

      if (_revision != revision)
      {
        return;
      }

      var principal = (await Authentication.GetAuthenticationStateAsync()).User;
      var selected = RequestedVenue is null ? ClubSignIn.SelectedVenue(principal, branches)
        : branches.FirstOrDefault(v => Guid.TryParse(RequestedVenue, out var id) && v.Id == id);

      if (selected is null)
      {
        if (RequestedVenue is not null)
        {
          Error = L["VenueAccessDenied"];
        }

        return;
      }

      var permissions = await Api.GetAsync<ClubPermission[]>($"api/v1/club/venues/{selected.Id}/permissions/me");
      if (_revision == revision)
      {
        Venue = new(selected.Id, selected.Name, permissions, selected.TimeZoneId);
      }
    }
    catch (ClubApiException ex)
    {
      if (_revision == revision)
      {
        Error = ex.Message;
      }
    }
    finally
    {
      if (_revision == revision)
      {
        Busy = false;
      }
    }
  }

}
