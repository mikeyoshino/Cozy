namespace Cozy.Mobile.Tests.Fakes;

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
using Cozy.Mobile.Core.Api;

/// <summary>
/// Scriptable <see cref="ICozyApi"/> for view-model tests: records every radar query and lets each
/// test choose the radar/genres/schedule response. Endpoints the radar screen does not use throw,
/// so an accidental call shows up as a test failure instead of a silent success.
/// </summary>
public sealed class FakeCozyApi : ICozyApi
{
  private readonly List<SearchRadarQuery> _searchRadarQueries = [];
  private readonly List<GetVenueScheduleQuery> _scheduleQueries = [];

  /// <summary>Response for the radar search; defaults to an empty successful payload.</summary>
  public Func<SearchRadarQuery, ApiResult<SearchRadarResponse>> SearchRadarHandler { get; set; } =
    _ => ApiResult<SearchRadarResponse>.Ok(new SearchRadarResponse([]));

  /// <summary>Response for the genres call; defaults to an empty successful payload.</summary>
  public ApiResult<GetGenresResponse> GenresResult { get; set; } =
    ApiResult<GetGenresResponse>.Ok(new GetGenresResponse([]));

  /// <summary>Response for the venue schedule call; defaults to an empty successful payload.</summary>
  public ApiResult<GetVenueScheduleResponse> ScheduleResult { get; set; } =
    ApiResult<GetVenueScheduleResponse>.Ok(new GetVenueScheduleResponse(Guid.Empty, string.Empty, []));

  /// <summary>
  /// When set, radar searches wait for this source before returning, so a test can hold a search
  /// open and prove that another user action is not dropped while it is in flight.
  /// </summary>
  public TaskCompletionSource<bool>? SearchGate { get; set; }

  /// <summary>Snapshot of every radar query the view model sent, in call order.</summary>
  public IReadOnlyList<SearchRadarQuery> SearchRadarQueries
  {
    get
    {
      lock (_searchRadarQueries)
      {
        return _searchRadarQueries.ToArray();
      }
    }
  }

  /// <summary>Snapshot of every venue schedule query the view model sent, in call order.</summary>
  public IReadOnlyList<GetVenueScheduleQuery> ScheduleQueries
  {
    get
    {
      lock (_scheduleQueries)
      {
        return _scheduleQueries.ToArray();
      }
    }
  }

  public Task<ApiResult<GetGenresResponse>> GetGenresAsync(CancellationToken cancellationToken = default) =>
    Task.FromResult(GenresResult);

  public async Task<ApiResult<SearchRadarResponse>> SearchRadarAsync(SearchRadarQuery query, CancellationToken cancellationToken = default)
  {
    // The debounce may complete continuations on different threads, so the capture must be safe.
    lock (_searchRadarQueries)
    {
      _searchRadarQueries.Add(query);
    }

    if (SearchGate is not null)
    {
      await SearchGate.Task.ConfigureAwait(false);
    }

    return SearchRadarHandler(query);
  }

  public Task<ApiResult<GetVenueScheduleResponse>> GetVenueScheduleAsync(GetVenueScheduleQuery query, CancellationToken cancellationToken = default)
  {
    lock (_scheduleQueries)
    {
      _scheduleQueries.Add(query);
    }

    return Task.FromResult(ScheduleResult);
  }

  public Task<ApiResult<VerifyOtpResponse>> VerifyOtpAsync(VerifyOtpCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(VerifyOtpAsync));

  public Task<ApiResult<GetMeResponse>> GetMeAsync(CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(GetMeAsync));

  public Task<ApiResult<GetFeedResponse>> GetFeedAsync(GetFeedQuery query, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(GetFeedAsync));

  public Task<ApiResult<CreatePostResponse>> CreatePostAsync(CreatePostCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(CreatePostAsync));

  public Task<ApiResult<GetVenueResponse>> GetVenueAsync(GetVenueQuery query, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(GetVenueAsync));

  public Task<ApiResult<CreateVenueResponse>> CreateVenueAsync(CreateVenueCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(CreateVenueAsync));

  public Task<ApiResult<CreateGigResponse>> CreateGigAsync(CreateGigCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(CreateGigAsync));

  public Task<ApiResult<PurchaseTicketResponse>> PurchaseTicketAsync(PurchaseTicketCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(PurchaseTicketAsync));

  public Task<ApiResult<CheckInTicketResponse>> CheckInTicketAsync(CheckInTicketCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(CheckInTicketAsync));

  public Task<ApiResult<CreateListingResponse>> CreateListingAsync(CreateListingCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(CreateListingAsync));

  public Task<ApiResult<BuyListingResponse>> BuyListingAsync(BuyListingCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(BuyListingAsync));
}
