namespace Cozy.Infrastructure.Features.Promotions;

public sealed class BookingInboxPreference
{
  public Guid UserId { get; init; }
  public Guid VenueId { get; init; }
  public bool Enabled { get; set; }
  public DateTimeOffset ChangedAt { get; set; }
  public int Version { get; set; }
}

public sealed class BookingInboxMessage
{
  public Guid Id { get; init; } = Guid.NewGuid();
  public Guid UserId { get; init; }
  public Guid VenueId { get; init; }
  public Guid GigId { get; init; }
  public Guid BookingId { get; init; }
  public string Kind { get; init; } = "";
  public int PerformanceVersion { get; init; }
  public DateTimeOffset DeliveredAt { get; init; }
  public DateTimeOffset? ReadAt { get; set; }
}

public sealed class BookingInboxPreferenceConfiguration : IEntityTypeConfiguration<BookingInboxPreference>
{
  public void Configure(EntityTypeBuilder<BookingInboxPreference> b)
  {
    b.ToTable("booking_inbox_preferences");
    b.HasKey(x => new { x.UserId, x.VenueId });
    b.Property(x => x.Version).IsConcurrencyToken();
  }
}

public sealed class BookingInboxMessageConfiguration : IEntityTypeConfiguration<BookingInboxMessage>
{
  public void Configure(EntityTypeBuilder<BookingInboxMessage> b)
  {
    b.ToTable("booking_inbox_messages");
    b.HasIndex(x => new { x.UserId, x.VenueId, x.GigId, x.Kind, x.PerformanceVersion }).IsUnique();
    b.HasIndex(x => new { x.UserId, x.VenueId, x.Kind, x.DeliveredAt });
  }
}
