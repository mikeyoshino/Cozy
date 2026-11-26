namespace Cozy.Club.Web;

using System.Net;
using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Antiforgery;

internal static class ClubRegistrationEndpoints
{
  public static void MapClubRegistration(this WebApplication app)
  {
    app.MapPost("/account/register", RegisterAsync);
  }

  private static async Task<IResult> RegisterAsync(OnboardingRegistration input, HttpContext context,
    IAntiforgery antiforgery, ClubOnboardingClient accounts, CancellationToken ct)
  {
    if (!await antiforgery.IsRequestValidAsync(context))
    {
      return Results.BadRequest();
    }

    var created = false;
    try
    {
      var status = await accounts.RegisterAsync(input, ct);
      if (status is not (HttpStatusCode.OK or HttpStatusCode.Created))
      {
        return Results.StatusCode((int)status);
      }

      created = true;
      var login = await accounts.SignInAsync(context, new OnboardingLogin(input.Email, input.Password), ct);
      return Results.StatusCode(login == HttpStatusCode.OK ? StatusCodes.Status200OK : StatusCodes.Status201Created);
    }
    catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException ||
      (ex is OperationCanceledException && !ct.IsCancellationRequested))
    {
      return Results.StatusCode(created ? StatusCodes.Status201Created : StatusCodes.Status503ServiceUnavailable);
    }
  }
}
