namespace Cozy.Api.Shared.Errors;

using Cozy.Application.Abstractions;
using Cozy.Domain.Common;

/// <summary>
/// Domain rules throw <see cref="DomainException"/> with a stable string code. This maps those
/// codes onto the feature error enums so a thrown rule still produces a business code for the app.
/// </summary>
public static class DomainErrors
{
  private static readonly Dictionary<string, Enum> Codes = new(StringComparer.Ordinal)
  {
    ["post_invalid"] = CommonErrorCode.ValidationFailed,
    ["media_invalid"] = CommonErrorCode.ValidationFailed,
    ["profile_invalid"] = CommonErrorCode.ValidationFailed,
    ["profile_version_conflict"] = Cozy.Contracts.Features.Profiles.ProfilesErrorCode.ProfileVersionConflict,
    ["user_block_invalid"] = CommonErrorCode.ValidationFailed,
    ["chat_invalid"] = CommonErrorCode.ValidationFailed,
    ["chat_forbidden"] = CommonErrorCode.Forbidden,
    ["chat_intro_waiting"] = Cozy.Contracts.Features.Chat.ChatErrorCode.IntroductionWaiting,
    ["chat_intro_text_only"] = Cozy.Contracts.Features.Chat.ChatErrorCode.IntroductionTextOnly,
    ["chat_attachment_unavailable"] = Cozy.Contracts.Features.Chat.ChatErrorCode.AttachmentUnavailable,
    ["party_birth_date_invalid"] = CommonErrorCode.ValidationFailed,
    ["party_age_range_invalid"] = CommonErrorCode.ValidationFailed,
    ["post_forbidden"] = CommonErrorCode.Forbidden,
    ["gig_time_invalid"] = GigsErrorCode.InvalidTime,
    ["gig_lineup_required"] = GigsErrorCode.LineupRequired,
    ["venue_genre_required"] = VenuesErrorCode.GenreRequired,
    ["ticket_sold_out"] = TicketingErrorCode.SoldOut,
    ["ticket_not_admissible"] = TicketingErrorCode.NotAdmissible,
    ["ticket_order_invalid_state"] = TicketingErrorCode.InvalidState,
    ["ticket_not_listable"] = MarketplaceErrorCode.TicketNotListable,
    ["ticket_not_transferable"] = MarketplaceErrorCode.InvalidState,
    ["listing_price_above_face_value"] = MarketplaceErrorCode.PriceAboveFaceValue,
    ["listing_not_available"] = MarketplaceErrorCode.ListingNotAvailable,
    ["listing_self_purchase"] = MarketplaceErrorCode.SelfPurchase,
    ["listing_not_reserved"] = MarketplaceErrorCode.InvalidState,
    ["listing_not_disputable"] = MarketplaceErrorCode.InvalidState,
    ["listing_not_cancellable"] = MarketplaceErrorCode.InvalidState,
    ["phone_invalid"] = IdentityErrorCode.PhoneInvalid
  };

  public static ApiError ToApiError(DomainException exception) =>
    Codes.TryGetValue(exception.Code, out var code)
      ? ApiError.From(code, exception.Message)
      : ApiError.From(CommonErrorCode.Conflict, exception.Message);
}
