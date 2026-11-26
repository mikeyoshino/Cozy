namespace Cozy.Club.Web.Components.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using System.Security.Claims;
using Cozy.Contracts.Club;
using Cozy.Club.Web.Components.UI.Forms;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

public partial class Account
{
  [Inject] private IConfiguration Configuration { get; set; } = default!;
  [Inject] private ClubApiClient Api { get; set; } = default!;
  [Inject] private NavigationManager Navigation { get; set; } = default!;
  [CascadingParameter] private HttpContext Context { get; set; } = default!;
  [SupplyParameterFromQuery] private string? Access { get; set; }
  [SupplyParameterFromQuery] private string? ReturnUrl { get; set; }
  [SupplyParameterFromForm(FormName = "account-branch")] private BranchSelection? Input { get; set; }
  private BranchSelection Branch => Input ??= new();
  public sealed class BranchSelection
  {
    public string? VenueId { get; set; }
  }

  private ClubVenueSummary[] Venues = [];
  private CozySelectOption[] Options = [];
  private string? BranchError;
  private string? AccountEmail => Context.User.FindFirstValue(ClaimTypes.Email) ?? Context.User.Identity?.Name;

  protected override async Task OnInitializedAsync()
  {
    if (Context.User.Identity?.IsAuthenticated != true)
    {
      return;
    }

    try
    {
      Venues = await Api.GetAsync<ClubVenueSummary[]>("api/v1/club/venues/mine", Context.RequestAborted);
      Options = Venues.Select(venue => new CozySelectOption(venue.Id.ToString(), venue.Name)).ToArray();
      Branch.VenueId ??= ClubSignIn.SelectedVenue(Context.User, Venues)?.Id.ToString();
    }
    catch (ClubApiException ex)
    {
      BranchError = ex.Message;
    }
  }

  private async Task ApplyBranchAsync()
  {
    if (!Venues.Any(venue => venue.Id.ToString() == Branch.VenueId))
    {
      BranchError = L["VenueAccessDenied"];
      return;
    }

    var scheme = CookieAuthenticationDefaults.AuthenticationScheme;
    var ticket = await Context.AuthenticateAsync(scheme);
    if (ticket.Principal?.Identity is not ClaimsIdentity existing)
    {
      Navigation.NavigateTo("/account/sign-in", forceLoad: true);
      return;
    }

    var identity = new ClaimsIdentity(existing.Claims.Where(claim =>
      claim.Type != ClubSignIn.VenueClaim && claim.Type != ClubApiClient.TokenClaim), scheme, existing.NameClaimType, existing.RoleClaimType);
    identity.AddClaim(new Claim(ClubSignIn.VenueClaim, Branch.VenueId!));
    await Context.SignInAsync(scheme, new ClaimsPrincipal(identity), ticket.Properties);
    Navigation.NavigateTo(ClubSignIn.StudioHome, forceLoad: true);
  }

  private string SignInUrl(string path) => ReturnUrl is null ? path : QueryHelpers.AddQueryString(path, "returnUrl", ReturnUrl);
}
