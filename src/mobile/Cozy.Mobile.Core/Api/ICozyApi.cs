namespace Cozy.Mobile.Core.Api;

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

/// <summary>Every server use case the mobile apps can call, one method each.</summary>
public partial interface ICozyApi
{
  Task<ApiResult<VerifyOtpResponse>> VerifyOtpAsync(VerifyOtpCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<GetMeResponse>> GetMeAsync(CancellationToken cancellationToken = default);

  Task<ApiResult<GetFeedResponse>> GetFeedAsync(GetFeedQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<CreatePostResponse>> CreatePostAsync(CreatePostCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<GetGenresResponse>> GetGenresAsync(CancellationToken cancellationToken = default);

  Task<ApiResult<SearchRadarResponse>> SearchRadarAsync(SearchRadarQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<GetVenueResponse>> GetVenueAsync(GetVenueQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<GetVenueScheduleResponse>> GetVenueScheduleAsync(GetVenueScheduleQuery query, CancellationToken cancellationToken = default);

  Task<ApiResult<PurchaseTicketResponse>> PurchaseTicketAsync(PurchaseTicketCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<CreateListingResponse>> CreateListingAsync(CreateListingCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<BuyListingResponse>> BuyListingAsync(BuyListingCommand command, CancellationToken cancellationToken = default);

  Task<ApiResult<PublicOffer[]>> GetOffersAsync(Guid venueId, CancellationToken cancellationToken = default);

  Task<ApiResult<BookingItem>> HoldAsync(HoldInput hold, CancellationToken cancellationToken = default);

  Task<ApiResult<BookingItem>> CheckoutAsync(Guid bookingId, CancellationToken cancellationToken = default);

  Task<ApiResult<BookingCalendar>> BookingCalendarAsync(Guid venue, DateOnly? from = null, CancellationToken cancellationToken = default);
  Task<ApiResult<BookingOptions>> BookingOptionsAsync(Guid venue, DateOnly date, int? party, CancellationToken cancellationToken = default);
  Task<ApiResult<BookingItem>> GetBookingAsync(Guid id, CancellationToken cancellationToken = default);
  Task<ApiResult<BookingItem>> CheckoutAsync(Guid id, BookingCheckoutInput input, CancellationToken cancellationToken = default);
  Task<ApiResult<BookingItem>> ReleaseAsync(Guid id, CancellationToken cancellationToken = default);

  Task<ApiResult<BookingItem[]>> GetBookingsAsync(CancellationToken cancellationToken = default);

  Task<ApiResult<bool>> RecordEngagementAsync(Guid dealId, EngagementInput engagement, CancellationToken cancellationToken = default);


  Task<ApiResult<OfferTable[]>> GetTablesAsync(Guid venueId, CancellationToken cancellationToken = default);

  Task<ApiResult<TicketOption[]>> GetTicketsAsync(Guid venueId, CancellationToken cancellationToken = default);

  Task<ApiResult<NotificationPreference>> GetNotificationPreferenceAsync(Guid venueId, CancellationToken cancellationToken = default);

  Task<ApiResult<NotificationPreference>> SetNotificationPreferenceAsync(Guid venueId, SetNotificationPreference preference, CancellationToken cancellationToken = default);

  Task<ApiResult<BookingNotification[]>> GetBookingNotificationsAsync(CancellationToken cancellationToken = default);

  Task<ApiResult<BookingNotification>> ReadBookingNotificationAsync(Guid id, CancellationToken cancellationToken = default);

}
