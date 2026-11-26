namespace Cozy.Infrastructure.Features.VenueMemberships;

using System.Text.Json;

public sealed class ClubAuditEntry
{
  public Guid Id { get; init; } = Guid.NewGuid();
  public Guid VenueId { get; init; }
  public Guid ActorId { get; init; }
  public Guid EntityId { get; init; }
  public required string Action { get; init; }
  public DateTimeOffset At { get; init; } = DateTimeOffset.UtcNow;
  public string? Before { get; init; }
  public string? After { get; init; }

  public static ClubAuditEntry Record(Guid venueId, Guid actorId, string action, Guid entityId, object? before, object? after)
    => new()
    {
      VenueId = venueId,
      ActorId = actorId,
      Action = action,
      EntityId = entityId,
      Before = before is null ? null : JsonSerializer.Serialize(before),
      After = after is null ? null : JsonSerializer.Serialize(after)
    };
}

public sealed class ClubAuditConfiguration : IEntityTypeConfiguration<ClubAuditEntry>
{
  public void Configure(EntityTypeBuilder<ClubAuditEntry> builder)
  {
    builder.ToTable("club_audit_entries");
    builder.HasKey(e => e.Id);
    builder.HasIndex(e => new { e.VenueId, e.At });
  }
}
