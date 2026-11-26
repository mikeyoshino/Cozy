namespace Cozy.Infrastructure.Features.Gigs;

public sealed class VenueStage
{
  public Guid Id { get; init; } = Guid.NewGuid();
  public Guid VenueId { get; init; }
  public string Name { get; init; } = "";
}

public sealed class ScheduleReceipt
{
  public Guid VenueId { get; init; }
  public Guid ActorId { get; init; }
  public Guid Key { get; init; }
  public string RequestHash { get; init; } = "";
  public Guid[] ResultIds { get; init; } = [];
}

public sealed class PerformanceFollowUp
{
  public Guid Id { get; init; } = Guid.NewGuid();
  public Guid GigId { get; init; }
  public int Version { get; init; }
  public Guid VenueId { get; init; }
  public Guid UserId { get; init; }
  public Guid ReservationId { get; init; }
  public string Kind { get; init; } = "";
  public DateTimeOffset CreatedAt { get; init; }
}

public sealed class StageConfiguration : IEntityTypeConfiguration<VenueStage>
{
  public void Configure(EntityTypeBuilder<VenueStage> b)
  {
    b.ToTable("venue_stages");
    b.HasKey(s => s.Id);
    b.HasIndex(s => new { s.VenueId, s.Name }).IsUnique();
  }
}

public sealed class ScheduleReceiptConfiguration : IEntityTypeConfiguration<ScheduleReceipt>
{
  public void Configure(EntityTypeBuilder<ScheduleReceipt> b)
  {
    b.ToTable("schedule_receipts");
    b.HasKey(r => new { r.VenueId, r.ActorId, r.Key });
    b.Property(r => r.ResultIds).HasColumnType("uuid[]");
  }
}

public sealed class PerformanceFollowUpConfiguration : IEntityTypeConfiguration<PerformanceFollowUp>
{
  public void Configure(EntityTypeBuilder<PerformanceFollowUp> b)
  {
    b.ToTable("performance_follow_ups");
    b.HasKey(r => r.Id);
    b.HasIndex(r => new { r.GigId, r.Version, r.ReservationId }).IsUnique();
  }
}
