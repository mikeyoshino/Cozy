namespace Cozy.Contracts.Features.Parties;

public sealed record PartyDto(
  Guid Id,
  Guid HostId,
  Guid ConversationId,
  string Name,
  Guid? VenueId,
  string Location,
  DateTimeOffset StartsAt,
  DateTimeOffset EndsAt,
  string TimeZoneId,
  long Capacity,
  long ApprovedCount,
  int MinimumAge,
  int? MaximumAge,
  string State,
  string? OwnMembershipState,
  long Version);

public sealed record PartyPage(PartyDto[] Items, string? NextCursor);

public sealed record PartyMemberDto(Guid UserId, string DisplayName, string State);

public sealed record PartyMemberPage(PartyMemberDto[] Items, string? NextCursor);
