namespace Cozy.Club.Web.Components.Layout;

using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using System.Security.Claims;

public partial class CozyTopBar
{
  [CascadingParameter] private HttpContext Context { get; set; } = default!;
  [Inject] private ClubApiClient Api { get; set; } = default!;
  [Inject] private IStringLocalizer<OnboardingResource> Onboarding { get; set; } = default!;
  [SupplyParameterFromQuery(Name = "venue")] private string? RequestedVenue { get; set; }
  private ClubVenueSummary? venue;
  private string? venueMessage;
  private string? Email => Context.User.FindFirstValue(ClaimTypes.Email);
  private string? RoleLabel => venue?.RoleName switch
  {
    "Owner" => L["RoleOwner"],
    "Manager" => L["RoleManager"],
    "Scheduler" => L["RoleScheduler"],
    "FrontDesk" => L["RoleFrontDesk"],
    var name => name
  };
  private string? VenueTypeLabel => venue?.VenueType switch
  {
    "nightclub" => Onboarding["Nightclub"],
    "bar" => Onboarding["Bar"],
    "live-music" => Onboarding["LiveMusic"],
    "other" => Onboarding["Other"],
    var type => type
  };

  [Parameter, EditorRequired] public string Group { get; set; } = "";
  [Parameter, EditorRequired] public string Title { get; set; } = "";

  protected override async Task OnParametersSetAsync()
  {
    venue = null;
    if (Context.User.Identity?.IsAuthenticated != true)
    {
      return;
    }

    try
    {
      var venues = await Api.GetAsync<ClubVenueSummary[]>("api/v1/club/venues/mine", Context.RequestAborted);
      venue = RequestedVenue == null ? ClubSignIn.SelectedVenue(Context.User, venues)
        : venues.FirstOrDefault(v => Guid.TryParse(RequestedVenue, out var id) && v.Id == id);
      venueMessage = RequestedVenue == null ? L["NoVenues"] : L["VenueAccessDenied"];
    }
    catch (ClubApiException ex)
    {
      venueMessage = ex.Message;
    }
  }
}
