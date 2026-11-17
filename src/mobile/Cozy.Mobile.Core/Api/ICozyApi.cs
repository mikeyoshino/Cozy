namespace Cozy.Mobile.Core.Api;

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

/// <summary>Every server use case the mobile apps can call, one method each.</summary>
public interface ICozyApi
{
  Task<ApiResult<VerifyOtpResponse>> VerifyOtpAsync(VerifyOtpCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<GetMeResponse>> GetMeAsync(CancellationToken cancellationToken = default);

  Task<ApiResult<GetFeedResponse>> GetFeedAsync(GetFeedQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<CreatePostResponse>> CreatePostAsync(CreatePostCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<GetGenresResponse>> GetGenresAsync(CancellationToken cancellationToken = default);

  Task<ApiResult<SearchRadarResponse>> SearchRadarAsync(SearchRadarQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<GetVenueResponse>> GetVenueAsync(GetVenueQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<CreateVenueResponse>> CreateVenueAsync(CreateVenueCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<GetVenueScheduleResponse>> GetVenueScheduleAsync(GetVenueScheduleQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<CreateGigResponse>> CreateGigAsync(CreateGigCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<PurchaseTicketResponse>> PurchaseTicketAsync(PurchaseTicketCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<CheckInTicketResponse>> CheckInTicketAsync(CheckInTicketCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<CreateListingResponse>> CreateListingAsync(CreateListingCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<BuyListingResponse>> BuyListingAsync(BuyListingCommand command, CancellationToken cancellationToken = default);
}
