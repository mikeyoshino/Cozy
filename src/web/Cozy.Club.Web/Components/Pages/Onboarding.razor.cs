namespace Cozy.Club.Web.Components.Pages;

using Cozy.Club.Web.Components.UI.Forms;
using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

public partial class Onboarding
{
  [Inject] private IStringLocalizer<OnboardingResource> L { get; set; } = default!;
  [Inject] private NavigationManager Navigation { get; set; } = default!;
  [Inject] private IJSRuntime Js { get; set; } = default!;

  private readonly OnboardingRegistrationValidator validator = new();
  private HashSet<string> invalidFields = [];
  private bool interactive, venueStep, accountAttempted, venueAttempted, busy, focusTitle;
  private string? email, password, confirmation, venueName, venueType, duplicateEmail, submissionError;
  private CozyLocation? location;
  private ElementReference stepTitle;

  private OnboardingRegistration Registration => new(email?.Trim(), password, confirmation, venueName?.Trim(),
    venueType, location?.Address.Trim(), location?.Latitude, location?.Longitude);

  private CozySelectOption[] VenueTypes => [
    new("", L["SelectVenueType"]), new("nightclub", L["Nightclub"]), new("bar", L["Bar"]),
    new("live-music", L["LiveMusic"]), new("other", L["Other"])
  ];

  private string? EmailError => duplicateEmail != null && string.Equals(duplicateEmail, email?.Trim(), StringComparison.OrdinalIgnoreCase)
    ? L["DuplicateEmail"].Value : AccountError(nameof(OnboardingRegistration.Email));
  private string? ConfirmationError => !string.IsNullOrEmpty(confirmation) && confirmation != password
    ? L["InvalidConfirmPassword"].Value : AccountError(nameof(OnboardingRegistration.ConfirmPassword));
  private string? LocationError => venueAttempted &&
    (invalidFields.Contains(nameof(OnboardingRegistration.Address)) || invalidFields.Contains(nameof(OnboardingRegistration.Latitude))
      || invalidFields.Contains(nameof(OnboardingRegistration.Longitude))) ? L["InvalidAddress"].Value : null;

  private string? AccountError(string field) => accountAttempted && invalidFields.Contains(field) ? L["Invalid" + field].Value : null;
  private string? VenueError(string field) => venueAttempted && invalidFields.Contains(field) ? L["Invalid" + field].Value : null;

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (firstRender)
    {
      interactive = true;
      StateHasChanged();
    }

    if (focusTitle)
    {
      focusTitle = false;
      await stepTitle.FocusAsync();
    }
  }

  private void RefreshValidation()
  {
    submissionError = null;
    if (accountAttempted || venueAttempted)
    {
      invalidFields = validator.Validate(Registration).Errors.Select(e => e.PropertyName).ToHashSet(StringComparer.Ordinal);
    }
  }

  private void GoBack()
  {
    venueStep = false;
    focusTitle = true;
    submissionError = null;
  }

  private async Task SubmitAsync()
  {
    if (!interactive || busy)
    {
      return;
    }

    accountAttempted = true;
    venueAttempted |= venueStep;
    RefreshValidation();

    if (EmailError != null || AccountError(nameof(OnboardingRegistration.Password)) != null || ConfirmationError != null)
    {
      if (venueStep)
      {
        GoBack();
      }

      return;
    }

    if (!venueStep)
    {
      venueStep = true;
      focusTitle = true;
      return;
    }

    if (invalidFields.Count != 0)
    {
      return;
    }

    busy = true;
    try
    {
      var status = await Js.InvokeAsync<int>("cozyOnboarding.register", Registration);
      switch (status)
      {
        case 200:
        case 201:
          password = confirmation = null;
          Navigation.NavigateTo(status == 200 ? ClubSignIn.StudioHome : "/account/sign-in?registered=true", forceLoad: true);
          break;
        case 409:
          duplicateEmail = email?.Trim();
          GoBack();
          break;
        case 400:
          submissionError = L["Rejected"];
          break;
        case 429:
          submissionError = L["RateLimited"];
          break;
        default:
          submissionError = L["Unavailable"];
          break;
      }
    }
    catch (Exception ex) when (ex is JSException or OperationCanceledException)
    {
      submissionError = L["Unavailable"];
    }
    finally
    {
      busy = false;
    }
  }
}
