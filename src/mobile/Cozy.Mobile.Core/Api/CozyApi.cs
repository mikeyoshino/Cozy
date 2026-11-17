namespace Cozy.Mobile.Core.Api;

using System.Net.Http.Json;
using System.Text.Json;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Feed.CreatePost;
using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Gigs.CreateGig;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Contracts.Features.Marketplace.BuyListing;
using Cozy.Contracts.Features.Marketplace.CreateListing;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Contracts.Features.Ticketing.CheckInTicket;
using Cozy.Contracts.Features.Ticketing.PurchaseTicket;
using Cozy.Contracts.Features.Venues.CreateVenue;
using Cozy.Contracts.Features.Venues.GetVenue;

/// <summary>
/// HTTP implementation on top of the shared contracts: routes come from each query/command's
/// <c>Path</c> and the <c>{ success, code, data }</c> envelope is unwrapped into <see cref="ApiResult{T}"/>.
/// </summary>
public sealed class CozyApi(HttpClient httpClient) : ICozyApi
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

  public Task<ApiResult<SearchRadarResponse>> SearchRadarAsync(SearchRadarQuery query, CancellationToken cancellationToken = default) =>
    GetAsync<SearchRadarResponse>(query.Path, cancellationToken);

  public Task<ApiResult<GetVenueResponse>> GetVenueAsync(GetVenueQuery query, CancellationToken cancellationToken = default) =>
    GetAsync<GetVenueResponse>(query.Path, cancellationToken);

  public Task<ApiResult<CreateVenueResponse>> CreateVenueAsync(CreateVenueCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<CreateVenueResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<GetVenueScheduleResponse>> GetVenueScheduleAsync(GetVenueScheduleQuery query, CancellationToken cancellationToken = default) =>
    GetAsync<GetVenueScheduleResponse>(query.Path, cancellationToken);

  public Task<ApiResult<CreateGigResponse>> CreateGigAsync(CreateGigCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<CreateGigResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<PurchaseTicketResponse>> PurchaseTicketAsync(PurchaseTicketCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<PurchaseTicketResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<CheckInTicketResponse>> CheckInTicketAsync(CheckInTicketCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<CheckInTicketResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<CreateListingResponse>> CreateListingAsync(CreateListingCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<CreateListingResponse>(command.Path, command, cancellationToken);

  public Task<ApiResult<BuyListingResponse>> BuyListingAsync(BuyListingCommand command, CancellationToken cancellationToken = default) =>
    PostAsync<BuyListingResponse>(command.Path, command, cancellationToken);

  private Task<ApiResult<T>> GetAsync<T>(string path, CancellationToken cancellationToken) =>
    SendAsync<T>(HttpMethod.Get, path, null, cancellationToken);

  private Task<ApiResult<T>> PostAsync<T>(string path, object body, CancellationToken cancellationToken) =>
    SendAsync<T>(HttpMethod.Post, path, body, cancellationToken);

  private async Task<ApiResult<T>> SendAsync<T>(
    HttpMethod method,
    string path,
    object? body,
    CancellationToken cancellationToken)
  {
    using var request = new HttpRequestMessage(method, path);

    if (body is not null)
    {
      request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);
    }

    using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

    try
    {
      var envelope = await response.Content
        .ReadFromJsonAsync<ApiResponse<T>>(JsonOptions, cancellationToken)
        .ConfigureAwait(false);

      if (envelope is null)
      {
        return ApiResult<T>.Fail((int)response.StatusCode, "ไม่สามารถอ่านข้อมูลจากเซิร์ฟเวอร์ได้");
      }

      return envelope.Success
        ? ApiResult<T>.Ok(envelope.Data!)
        : ApiResult<T>.Fail(envelope.Code, envelope.Message, envelope.Errors);
    }
    catch (JsonException)
    {
      return ApiResult<T>.Fail((int)response.StatusCode, $"การเชื่อมต่อผิดพลาด ({(int)response.StatusCode})");
    }
  }
}
