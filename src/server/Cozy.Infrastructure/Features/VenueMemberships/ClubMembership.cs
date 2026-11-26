namespace Cozy.Infrastructure.Features.VenueMemberships;

public sealed class ClubMembership
{
  public Guid VenueId { get; init; }
  public Guid UserId { get; init; }
  public Guid RoleId { get; set; }
  public bool IsActive { get; set; }
  public int Version { get; set; } = 1;
  public ClubRoleRecord Role { get; set; } = null!;
}

public sealed class ClubMembershipConfiguration : IEntityTypeConfiguration<ClubMembership>
{
  public void Configure(EntityTypeBuilder<ClubMembership> builder)
  {
    builder.ToTable("venue_memberships");
    builder.HasKey(m => new { m.VenueId, m.UserId });
    builder.HasOne(m => m.Role).WithMany().HasForeignKey(m => new { m.VenueId, m.RoleId })
      .HasPrincipalKey(r => new { r.VenueId, r.Id }).OnDelete(DeleteBehavior.Restrict);
    builder.Property(m => m.Version).IsConcurrencyToken();
  }
}
