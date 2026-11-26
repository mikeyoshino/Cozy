namespace Cozy.Contracts.Features.Promotions;

public sealed record NotificationPreference(Guid VenueId, bool Enabled, int Version);
public sealed record SetNotificationPreference(bool Enabled, int Version);
public sealed record BookingNotification(Guid Id, Guid VenueId, Guid GigId, Guid BookingId, string Kind,
  int PerformanceVersion, DateTimeOffset DeliveredAt, DateTimeOffset? ReadAt);
