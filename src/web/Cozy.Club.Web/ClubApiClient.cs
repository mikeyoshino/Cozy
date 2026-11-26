namespace Cozy.Club.Web;

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Localization;
using System.Globalization;
using Cozy.Contracts.Club;
using Cozy.Presentation;
using Cozy.Contracts.Common;

public sealed class ClubApiClient(HttpClient http, AuthenticationStateProvider authentication, IStringLocalizer<SharedResource> text)
{
  internal const string TokenClaim = "cozy.club.server-access-token";

  public Task<T> GetAsync<T>(string path, CancellationToken ct = default) =>
    SendAsync<T>(HttpMethod.Get, path, ct: ct);

  public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null,
    string? idempotencyKey = null, CancellationToken ct = default)
  {
    var principal = (await authentication.GetAuthenticationStateAsync()).User;
    var token = principal.FindFirst(TokenClaim)?.Value;

    if (principal.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(token))
    {
      throw new ClubApiException(HttpStatusCode.Unauthorized, text["ApiLogin"]);
    }

    using var request = new HttpRequestMessage(method, path);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    if (idempotencyKey is not null)
    {
      request.Headers.Add("Idempotency-Key", idempotencyKey);
    }

    if (body is not null)
    {
      request.Content = body as HttpContent ?? JsonContent.Create(body);
    }

    try
    {
      using var response = await http.SendAsync(request, ct);

      if (response.IsSuccessStatusCode)
      {
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(ct);

        if (envelope is { Success: true, Data: not null })
        {
          return envelope.Data;
        }

        throw new ClubApiException(response.StatusCode, Translate(envelope?.Message, text["ApiIncomplete"]));
      }

      ApiResponse<JsonElement>? failure = null;
      if (response.Content.Headers.ContentType?.MediaType?.Contains("json") == true)
      {
        failure = await response.Content.ReadFromJsonAsync<ApiResponse<JsonElement>>(ct);
      }

      var fields = failure?.Errors?.ToDictionary(pair => pair.Key,
        pair => pair.Value.Select(message => Translate(message, text["InvalidText"])).ToArray());
      var details = fields?.Values.SelectMany(values => values) ?? [];
      string fallback = response.StatusCode switch
      {
        HttpStatusCode.Forbidden => text["ApiForbidden"],
        HttpStatusCode.Unauthorized => text["ApiLogin"],
        HttpStatusCode.Conflict => text["ApiConflict"],
        HttpStatusCode.RequestEntityTooLarge => text["ImageTooLarge"],
        _ => text["ApiFailed"]
      };
      throw new ClubApiException(response.StatusCode,
        string.Join(" · ", new[] { Translate(failure?.Message, fallback) }.Concat(details).Distinct()), fields);
    }
    catch (HttpRequestException)
    {
      throw new ClubApiException(HttpStatusCode.ServiceUnavailable, text["ApiOffline"]);
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      throw new ClubApiException(HttpStatusCode.RequestTimeout, text["ApiTimeout"]);
    }
    catch (JsonException)
    {
      throw new ClubApiException(HttpStatusCode.BadGateway, text["ApiUnreadable"]);
    }
  }

  private string Translate(string? message, string fallback)
  {
    return message switch
    {
      "Select a JPG or PNG image up to 5 MB." => text["ImageTooLarge"],
      "The image must be a valid JPG or PNG file." => text["ImageInvalid"],
      "The stored artist image is invalid." => text["StoredImageInvalid"],
      "The artist details are invalid." or "The text is invalid." => text["InvalidText"],
      "An artist with this name already exists in the catalog." => text["ArtistNameDuplicate"],
      "Enter a color in #RRGGBB format." => text["CalendarInvalidColor"],
      "This artist is linked to a performance." => text["ArtistInUse"],
      "Past calendar dates are read-only." => text["SchedulePastDate"],
      "Another performance is scheduled on this stage at that time." => text["ScheduleStageConflict"],
      "An artist is already scheduled at this venue at that time." => text["ScheduleArtistConflict"],
      "The image URL must use HTTP or HTTPS." => text["InvalidImageUrl"],
      "Enter a genre name of 1 to 120 characters without control characters." => text["GenreNameInvalid"],
      null or "" => fallback,
      _ when CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "th" => ThaiApiMessages.Translate(message, fallback),
      _ => message
    };
  }

  public async Task<ClubAccount?> GetAccountAsync(string accessToken, CancellationToken cancellationToken)
  {
    using var request = new HttpRequestMessage(HttpMethod.Get, ClubAccount.Route);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    using var response = await http.SendAsync(request, cancellationToken);

    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
    {
      return null;
    }

    response.EnsureSuccessStatusCode();
    var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<ClubAccount>>(cancellationToken);
    return envelope?.Data;
  }
}
