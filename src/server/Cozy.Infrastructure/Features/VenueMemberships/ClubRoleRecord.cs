namespace Cozy.Infrastructure.Features.VenueMemberships;

public sealed class ClubRoleRecord
{
  public Guid Id { get; init; } = Guid.NewGuid();
  public Guid VenueId { get; init; }
  public required string Name { get; init; }
  public required string Permission { get; set; }
  public int Version { get; set; } = 1;
}

public sealed class ClubRoleConfiguration : IEntityTypeConfiguration<ClubRoleRecord>
{
  public void Configure(EntityTypeBuilder<ClubRoleRecord> builder)
  {
    builder.ToTable("club_roles", table => table.HasCheckConstraint("ck_club_roles_permission", "permission !~ '[^01]'"));
    builder.HasKey(r => r.Id);
    builder.HasAlternateKey(r => new { r.VenueId, r.Id });
    builder.HasIndex(r => new { r.VenueId, r.Name }).IsUnique();
    builder.Property(r => r.Name).HasMaxLength(100);
    builder.Property(r => r.Version).IsConcurrencyToken();
  }
}
