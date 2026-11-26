namespace Cozy.Mobile.Core.Api;

using System.Net.Http.Json;
using System.Text.Json;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Feed.CreatePost;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Contracts.Features.Marketplace.BuyListing;
using Cozy.Contracts.Features.Marketplace.CreateListing;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Contracts.Features.Promotions;
using Cozy.Contracts.Features.Ticketing.PurchaseTicket;
using Cozy.Contracts.Features.Venues.GetVenue;

/// <summary>
/// HTTP implementation on top of the shared contracts: routes come from each query/command's
/// <c>Path</c> and the <c>{ success, code, data }</c> envelope is unwrapped into <see cref="ApiResult{T}"/>.
/// </summary>
public sealed partial class CozyApi(HttpClient httpClient, Cozy.Mobile.Core.Feed.PublicImageCache? imageCache = null) : ICozyApi
{
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

  public Task<ApiResult<VerifyOtpResponse>> VerifyOtpAsync(VerifyOtpCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<VerifyOtpResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<GetMeResponse>> GetMeAsync(CancellationToken cancellationToken = default) =>
    GetAsync<GetMeResponse>(new GetMeQuery().Path, cancellationToken);

  public Task<ApiResult<GetFeedResponse>> GetFeedAsync(GetFeedQuery query, CancellationToken cancellationToken = default) =>
    GetAsync<GetFeedResponse>(query.Path, cancellationToken);

  public Task<ApiResult<CreatePostResponse>> CreatePostAsync(CreatePostCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<CreatePostResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<GetGenresResponse>> GetGenresAsync(CancellationToken cancellationToken = default) =>
    GetAsync<GetGenresResponse>(new GetGenresQuery().Path, cancellationToken);

  public async Task<ApiResult<SearchRadarResponse>> SearchRadarAsync(SearchRadarQuery query, CancellationToken cancellationToken = default)
  {
    var result = await GetAsync<SearchRadarResponse>(query.Path, cancellationToken);
    if (result.Data is not { } data)
    {
      return result;
    }

    var events = data.Events.Select(item => item with { ArtistImageUrl = ResolveArtistImage(item.ArtistImageUrl) }).ToArray();
    var nearby = data.NearbyVenues?.Select(venue => venue.FeaturedArtist is { } artist
      ? venue with { FeaturedArtist = artist with { ArtistImageUrl = ResolveArtistImage(artist.ArtistImageUrl) } }
      : venue).ToArray();
    return result with { Data = data with { Events = events, NearbyVenues = nearby } };
  }

  public Task<ApiResult<GetVenueResponse>> GetVenueAsync(GetVenueQuery query, CancellationToken cancellationToken = default) =>
    GetAsync<GetVenueResponse>(query.Path, cancellationToken);

  public async Task<ApiResult<GetVenueScheduleResponse>> GetVenueScheduleAsync(GetVenueScheduleQuery query, CancellationToken cancellationToken = default)
  {
    var range = new List<string>();
    if (query.From is { } from)
    {
      range.Add(FormattableString.Invariant($"from={from:yyyy-MM-dd}"));
    }

    if (query.To is { } to)
    {
      range.Add(FormattableString.Invariant($"to={to:yyyy-MM-dd}"));
    }

    var path = range.Count == 0 ? query.Path : $"{query.Path}?{string.Join("&", range)}";
    var result = await GetAsync<GetVenueScheduleResponse>(path, cancellationToken);
    if (result.Data is not { } data)
    {
      return result;
    }

    var gigs = data.Gigs.Select(item => item with
    {
      ImageUrl = ResolveArtistImage(item.ImageUrl),
      Artists = item.Artists.Select(artist => artist with { ImageUrl = ResolveArtistImage(artist.ImageUrl) }).ToArray(),
    }).ToArray();
    return result with { Data = data with { Gigs = gigs } };
  }

  private string? ResolveArtistImage(string? path)
  {
    if (path?.StartsWith("/media/artists/", StringComparison.Ordinal) == true && httpClient.BaseAddress is { } address)
    {
      return new Uri(address, path).AbsoluteUri;
    }

    return path;
  }

  public Task<ApiResult<PurchaseTicketResponse>> PurchaseTicketAsync(PurchaseTicketCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<PurchaseTicketResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<CreateListingResponse>> CreateListingAsync(CreateListingCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<CreateListingResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<BuyListingResponse>> BuyListingAsync(BuyListingCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<BuyListingResponse>(command.Path, command, cancellationToken);


  public Task<ApiResult<PublicOffer[]>> GetOffersAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    GetAsync<PublicOffer[]>($"api/v1/venues/{venueId}/offers", cancellationToken);

  public Task<ApiResult<BookingItem>> HoldAsync(HoldInput hold, CancellationToken cancellationToken = default) =>
    PostAsync<BookingItem>("api/v1/bookings/holds", hold, cancellationToken);

  public Task<ApiResult<BookingItem>> CheckoutAsync(Guid bookingId, CancellationToken cancellationToken = default) =>
    PostAsync<BookingItem>($"api/v1/me/bookings/{bookingId}/checkout", new { }, cancellationToken);

  public Task<ApiResult<BookingCalendar>> BookingCalendarAsync(Guid venue, DateOnly? from = null, CancellationToken cancellationToken = default) =>
    GetAsync<BookingCalendar>($"api/v1/venues/{venue}/booking-calendar" +
      (from.HasValue ? FormattableString.Invariant($"?from={from:yyyy-MM-dd}&to={from.Value.AddDays(13):yyyy-MM-dd}") : ""), cancellationToken);

  public Task<ApiResult<BookingOptions>> BookingOptionsAsync(Guid venue, DateOnly date, int? party, CancellationToken cancellationToken = default) =>
    GetAsync<BookingOptions>(FormattableString.Invariant($"api/v1/venues/{venue}/booking-options?serviceDate={date:yyyy-MM-dd}") +
      (party.HasValue ? FormattableString.Invariant($"&partySize={party}") : ""), cancellationToken);

  public Task<ApiResult<BookingItem>> GetBookingAsync(Guid id, CancellationToken cancellationToken = default) =>
    GetAsync<BookingItem>($"api/v1/me/bookings/{id}", cancellationToken);

  public Task<ApiResult<BookingItem>> CheckoutAsync(Guid id, BookingCheckoutInput input, CancellationToken cancellationToken = default) =>
    PostAsync<BookingItem>($"api/v1/me/bookings/{id}/checkout", input, cancellationToken);

  public Task<ApiResult<BookingItem>> ReleaseAsync(Guid id, CancellationToken cancellationToken = default) =>
    PostAsync<BookingItem>($"api/v1/me/bookings/{id}/release", new { }, cancellationToken);

  public Task<ApiResult<BookingItem[]>> GetBookingsAsync(CancellationToken cancellationToken = default) =>
    GetAsync<BookingItem[]>("api/v1/me/bookings", cancellationToken);

  public Task<ApiResult<bool>> RecordEngagementAsync(Guid dealId, EngagementInput engagement, CancellationToken cancellationToken = default) =>
    PostAsync<bool>($"api/v1/deals/{dealId}/engagement", engagement, cancellationToken);


  public Task<ApiResult<OfferTable[]>> GetTablesAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    GetAsync<OfferTable[]>($"api/v1/venues/{venueId}/tables", cancellationToken);

  public Task<ApiResult<TicketOption[]>> GetTicketsAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    GetAsync<TicketOption[]>($"api/v1/venues/{venueId}/tickets", cancellationToken);

  public Task<ApiResult<NotificationPreference>> GetNotificationPreferenceAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    GetAsync<NotificationPreference>($"api/v1/me/notification-preferences/{venueId}", cancellationToken);

  public Task<ApiResult<NotificationPreference>> SetNotificationPreferenceAsync(Guid venueId, SetNotificationPreference preference, CancellationToken cancellationToken = default) =>
    SendAsync<NotificationPreference>(HttpMethod.Put, $"api/v1/me/notification-preferences/{venueId}", preference, cancellationToken);

  public Task<ApiResult<BookingNotification[]>> GetBookingNotificationsAsync(CancellationToken cancellationToken = default) =>
    GetAsync<BookingNotification[]>("api/v1/me/notifications", cancellationToken);

  public Task<ApiResult<BookingNotification>> ReadBookingNotificationAsync(Guid id, CancellationToken cancellationToken = default) =>
    PostAsync<BookingNotification>($"api/v1/me/notifications/{id}/read", new { }, cancellationToken);

  private Task<ApiResult<T>> GetAsync<T>(string path, CancellationToken cancellationToken) =>
    SendAsync<T>(HttpMethod.Get, path, null, cancellationToken);

  private Task<ApiResult<T>> PostAsync<T>(string path, object body, CancellationToken cancellationToken) =>
    SendAsync<T>(HttpMethod.Post, path, body, cancellationToken);

  private async Task<ApiResult<T>> SendAsync<T>(
    HttpMethod method,
    string path,
    object? body,
    CancellationToken cancellationToken,
    string? idempotencyKey = null)
  {
    using var request = new HttpRequestMessage(method, path);

    if (idempotencyKey is not null)
    {
      request.Headers.Add("Idempotency-Key", idempotencyKey);
    }

    if (body is HttpContent content)
    {
      request.Content = content;
    }
    else if (body is not null)
    {
      request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
    }

    using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    var status = (int)response.StatusCode;

    if (response.StatusCode == System.Net.HttpStatusCode.NoContent && typeof(T) == typeof(bool))
    {
      return ApiResult<T>.Ok((T)(object)true);
    }

    try
    {
      var envelope = await response.Content
        .ReadFromJsonAsync<ApiResponse<T>>(JsonOptions, cancellationToken)
        .ConfigureAwait(false);

      if (envelope is null)
      {
        return ApiResult<T>.Fail(status, "The server response could not be read.", httpStatus: status);
      }

      return envelope.Success
        ? ApiResult<T>.Ok(envelope.Data!)
        : ApiResult<T>.Fail(envelope.Code, envelope.Message, envelope.Errors, status);
    }
    catch (JsonException)
    {
      return ApiResult<T>.Fail(status, "The server returned an invalid response.", httpStatus: status);
    }
  }
}
