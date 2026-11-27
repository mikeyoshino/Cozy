namespace Cozy.Mobile.Tests.Fakes;

using Cozy.Contracts.Features.Media;

using Cozy.Contracts.Features.Feed.V2;

using System.Text.Json;

using Cozy.Contracts.Features.Feed.CreatePost;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Marketplace.BuyListing;
using Cozy.Contracts.Features.Marketplace.CreateListing;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Contracts.Features.Promotions;
using Cozy.Contracts.Features.Ticketing.PurchaseTicket;
using Cozy.Contracts.Features.Venues.GetVenue;
using Cozy.Mobile.Core.Api;

/// <summary>
/// Scriptable <see cref="ICozyApi"/> for view-model tests: records every radar query and lets each
/// test choose the radar/genres/schedule response. Endpoints the radar screen does not use throw,
/// so an accidental call shows up as a test failure instead of a silent success.
/// </summary>
public sealed class FakeCozyApi : ICozyApi
{
  public Func<FeedQuery, CancellationToken, Task<ApiResult<CursorPage<PostDetails>>>> FeedPage { get; set; } =
    (_, _) => Task.FromResult(ApiResult<CursorPage<PostDetails>>.Ok(new([], null, false)));

  public Task<ApiResult<CursorPage<PostDetails>>> GetFeedPageAsync(FeedQuery query, CancellationToken ct = default) =>
    FeedPage(query, ct);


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

  public Func<Guid, Task<ApiResult<GetVenueResponse>>> VenueHandler { get; set; } =
    id => Task.FromResult(ApiResult<GetVenueResponse>.Ok(new(id, "Venue", "", 0, 0, [])));

  /// <summary>
  /// When set, radar searches wait for this source before returning, so a test can hold a search
  /// open and prove that another user action is not dropped while it is in flight.
  /// </summary>
  public TaskCompletionSource<bool>? SearchGate { get; set; }
  public TaskCompletionSource<bool>? ScheduleGate { get; set; }
  public TaskCompletionSource<bool>? GenreGate { get; set; }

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

  public async Task<ApiResult<GetGenresResponse>> GetGenresAsync(CancellationToken cancellationToken = default)
  {
    if (GenreGate is not null)
    {
      await GenreGate.Task.WaitAsync(cancellationToken);
    }
    return GenresResult;
  }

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

  public async Task<ApiResult<GetVenueScheduleResponse>> GetVenueScheduleAsync(GetVenueScheduleQuery query, CancellationToken cancellationToken = default)
  {
    lock (_scheduleQueries)
    {
      _scheduleQueries.Add(query);
    }

    var result = ScheduleResult;
    if (ScheduleGate is not null)
    {
      await ScheduleGate.Task.ConfigureAwait(false);
    }

    return result;
  }

  public ApiResult<AuthSessionResponse> LoginEmailResult { get; set; } = ApiResult<AuthSessionResponse>.Fail(401, "Authentication not configured", httpStatus: 401);
  public ApiResult<AuthSessionResponse> RegisterEmailResult { get; set; } = ApiResult<AuthSessionResponse>.Fail(401, "Authentication not configured", httpStatus: 401);
  public ApiResult<RequestOtpResponse> RequestOtpResult { get; set; } = ApiResult<RequestOtpResponse>.Fail(503, "SMS delivery unavailable", httpStatus: 503);
  public ApiResult<VerifyOtpResponse> VerifyOtpResult { get; set; } = ApiResult<VerifyOtpResponse>.Fail(401, "Authentication not configured", httpStatus: 401);
  public Func<LoginEmailCommand, CancellationToken, Task<ApiResult<AuthSessionResponse>>>? LoginEmailHandler { get; set; }
  public Func<RegisterEmailCommand, CancellationToken, Task<ApiResult<AuthSessionResponse>>>? RegisterEmailHandler { get; set; }
  public Func<RequestOtpCommand, CancellationToken, Task<ApiResult<RequestOtpResponse>>>? RequestOtpHandler { get; set; }
  public Func<VerifyOtpCommand, CancellationToken, Task<ApiResult<VerifyOtpResponse>>>? VerifyOtpHandler { get; set; }
  public Func<CancellationToken, Task<ApiResult<GetMeResponse>>>? GetMeHandler { get; set; }

  public Task<ApiResult<AuthSessionResponse>> LoginEmailAsync(LoginEmailCommand command, CancellationToken cancellationToken = default) =>
    LoginEmailHandler is null ? Task.FromResult(LoginEmailResult) : LoginEmailHandler(command, cancellationToken);
  public Task<ApiResult<AuthSessionResponse>> RegisterEmailAsync(RegisterEmailCommand command, CancellationToken cancellationToken = default) =>
    RegisterEmailHandler is null ? Task.FromResult(RegisterEmailResult) : RegisterEmailHandler(command, cancellationToken);
  public Task<ApiResult<RequestOtpResponse>> RequestOtpAsync(RequestOtpCommand command, CancellationToken cancellationToken = default) =>
    RequestOtpHandler is null ? Task.FromResult(RequestOtpResult) : RequestOtpHandler(command, cancellationToken);
  public Task<ApiResult<VerifyOtpResponse>> VerifyOtpAsync(VerifyOtpCommand command, CancellationToken cancellationToken = default) =>
    VerifyOtpHandler is null ? Task.FromResult(VerifyOtpResult) : VerifyOtpHandler(command, cancellationToken);

  public ApiResult<GetMeResponse> MeResult { get; set; } = ApiResult<GetMeResponse>.Fail(401, "Unauthorized", httpStatus: 401);

  public Task<ApiResult<GetMeResponse>> GetMeAsync(CancellationToken cancellationToken = default) =>
    GetMeHandler is null ? Task.FromResult(MeResult) : GetMeHandler(cancellationToken);

  public Task<ApiResult<GetFeedResponse>> GetFeedAsync(GetFeedQuery query, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(GetFeedAsync));

  public Task<ApiResult<CreatePostResponse>> CreatePostAsync(CreatePostCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(CreatePostAsync));

  public Task<ApiResult<GetVenueResponse>> GetVenueAsync(GetVenueQuery query, CancellationToken cancellationToken = default) =>
    VenueHandler(query.VenueId);

  public Task<ApiResult<PurchaseTicketResponse>> PurchaseTicketAsync(PurchaseTicketCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(PurchaseTicketAsync));

  public Task<ApiResult<CreateListingResponse>> CreateListingAsync(CreateListingCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(CreateListingAsync));

  public Task<ApiResult<BuyListingResponse>> BuyListingAsync(BuyListingCommand command, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException(nameof(BuyListingAsync));

  public Task<ApiResult<PublicOffer[]>> GetOffersAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<BookingItem>> HoldAsync(HoldInput hold, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<BookingItem>> CheckoutAsync(Guid bookingId, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<BookingCalendar>> BookingCalendarAsync(Guid venue, DateOnly? from = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  public Task<ApiResult<BookingOptions>> BookingOptionsAsync(Guid venue, DateOnly date, int? party, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  public Task<ApiResult<BookingItem>> GetBookingAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  public Task<ApiResult<BookingItem>> CheckoutAsync(Guid id, BookingCheckoutInput input, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  public Task<ApiResult<BookingItem>> ReleaseAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

  public Task<ApiResult<BookingItem[]>> GetBookingsAsync(CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public List<Guid> Impressions { get; } = [];
  public Task<ApiResult<bool>> RecordEngagementAsync(Guid dealId, EngagementInput engagement, CancellationToken cancellationToken = default)
  {
    if (engagement.Kind == EngagementKind.Impression)
    {
      Impressions.Add(dealId);
    }

    return Task.FromResult(ApiResult<bool>.Ok(true));
  }


  public Task<ApiResult<OfferTable[]>> GetTablesAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<TicketOption[]>> GetTicketsAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<NotificationPreference>> GetNotificationPreferenceAsync(Guid venueId, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<NotificationPreference>> SetNotificationPreferenceAsync(Guid venueId, SetNotificationPreference preference, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<BookingNotification[]>> GetBookingNotificationsAsync(CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<BookingNotification>> ReadBookingNotificationAsync(Guid id, CancellationToken cancellationToken = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<PostDetails>> GetFeedPostAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<PostState>> PublishFeedPostAsync(CreateFeedPost input, string key, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<PostState>> GetFeedPostStatusAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<PostState>> RetryFeedPostAsync(Guid id, VersionInput input, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<bool>> DeleteFeedPostAsync(Guid id, long version, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CursorPage<PublicProfile>>> FindFeedPeopleAsync(string? query, string? cursor, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CursorPage<VenueSummary>>> FindFeedVenuesAsync(string? query, string? cursor, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CursorPage<PublicProfile>>> GetFeedLikesAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CursorPage<CommentDetails>>> GetFeedCommentsAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CursorPage<CommentDetails>>> GetFeedRepliesAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CursorPage<PostDetails>>> GetFeedProfilePostsAsync(Guid id, string? cursor, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CursorPage<PostDetails>>> GetSavedFeedPostsAsync(FeedQuery query, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<PublicProfile>> GetFeedProfileAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<PublicProfile>> GetOwnFeedProfileAsync(CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<ReactionState>> SetFeedLikeAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<ReactionState>> SetFeedCommentLikeAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<bool>> SetFeedSaveAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<RelationshipState>> SetFeedFollowAsync(Guid id, bool enabled, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<bool>> HideFeedPostAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<bool>> MuteFeedProfileAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<JsonElement>> ReportFeedPostAsync(Guid id, ReportInput input, string key, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<CommentDetails>> AddFeedCommentAsync(Guid id, CreateFeedComment input, string key, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<NotificationPage>> GetFeedNotificationsAsync(string? cursor, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<JsonElement>> ReadFeedNotificationAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<JsonElement>> ReadAllFeedNotificationsAsync(ReadAllInput input, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<MediaUploadSession>> CreateMediaUploadAsync(CreateMediaUpload input, string key, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<bool>> UploadFeedMediaAsync(Guid id, StreamContent content, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<MediaStatusDetails>> CompleteFeedMediaAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<MediaStatusDetails>> GetFeedMediaStatusAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task<ApiResult<bool>> DeleteFeedMediaAsync(Guid id, CancellationToken ct = default) =>
    throw new NotSupportedException();

  public Task PrefetchFeedImageAsync(string path, CancellationToken ct = default) => Task.CompletedTask;

  public Task<Stream> OpenFeedImageAsync(string relativePath, CancellationToken ct = default) =>
    throw new NotSupportedException();
}
