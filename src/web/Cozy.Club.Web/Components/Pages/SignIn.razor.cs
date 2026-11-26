namespace Cozy.Club.Web.Components.Pages;

using System.Net;
using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Components;

public partial class SignIn
{
  [CascadingParameter] private HttpContext Context { get; set; } = default!;
  [Inject] private ClubOnboardingClient Accounts { get; set; } = default!;
  [Inject] private NavigationManager Navigation { get; set; } = default!;
  [SupplyParameterFromQuery] public bool Registered { get; set; }
  [SupplyParameterFromQuery] private string? ReturnUrl { get; set; }
  [SupplyParameterFromForm(FormName = "club-password-login")] private Credentials? Input { get; set; }
  private Credentials Model => Input ??= new();
  private string? EmailError, PasswordError, Error;

  public sealed class Credentials
  {
    public string? Email { get; set; }
    public string? Password { get; set; }
  }

  private async Task SubmitAsync()
  {
    var credentials = new OnboardingLogin(Model.Email, Model.Password);
    var validation = new OnboardingLoginValidator().Validate(credentials);
    if (validation.Errors.Any(error => error.PropertyName == nameof(credentials.Email)))
    {
      EmailError = L["ClubEmailInvalid"];
    }

    if (validation.Errors.Any(error => error.PropertyName == nameof(credentials.Password)))
    {
      PasswordError = L["ClubPasswordRequired"];
    }

    if (EmailError != null || PasswordError != null)
    {
      return;
    }

    try
    {
      var status = await Accounts.SignInAsync(Context, credentials, Context.RequestAborted);
      if (status == HttpStatusCode.OK)
      {
        var target = Microsoft.AspNetCore.Http.HttpResults.RedirectHttpResult.IsLocalUrl(ReturnUrl) ? ReturnUrl : ClubSignIn.StudioHome;
        Navigation.NavigateTo(target, forceLoad: true);
        return;
      }

      Error = L[status switch
      {
        HttpStatusCode.Unauthorized => "ClubLoginInvalid",
        HttpStatusCode.TooManyRequests => "ClubLoginThrottled",
        _ => "ApiOffline"
      }];
    }
    catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException ||
      (ex is OperationCanceledException && !Context.RequestAborted.IsCancellationRequested))
    {
      Error = L["ApiOffline"];
    }
  }
}
