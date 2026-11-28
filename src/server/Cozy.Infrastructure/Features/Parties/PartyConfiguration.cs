namespace Cozy.Infrastructure.Features.Parties;

using Cozy.Domain.Features.Parties;

public sealed class PartyConfiguration : IEntityTypeConfiguration<Party>
{
  public void Configure(EntityTypeBuilder<Party> b)
  {
    b.ToTable("parties", table =>
    {
      table.HasCheckConstraint("ck_parties_capacity", "capacity >= 2 AND approved_count >= 1 AND approved_count <= capacity");
      table.HasCheckConstraint("ck_parties_age", "minimum_age >= 20 AND (maximum_age IS NULL OR maximum_age >= minimum_age)");
      table.HasCheckConstraint("ck_parties_times", "ends_at > starts_at");
    });
    b.HasKey(x => x.Id);
    b.Property(x => x.HostId).HasConversion(x => x.Value, x => new UserId(x));
    b.Property(x => x.VenueId).HasConversion(x => x!.Value.Value, x => new VenueId(x));
    b.Property(x => x.Name).HasMaxLength(100);
    b.Property(x => x.CreationRequestHash).HasMaxLength(64);
    b.HasIndex(x => new { x.HostId, x.ClientCreationId }).IsUnique().HasFilter("client_creation_id IS NOT NULL");
    b.Property(x => x.Location).HasMaxLength(300);
    b.Property(x => x.TimeZoneId).HasMaxLength(100);
    b.Property(x => x.Version).IsConcurrencyToken();
    b.HasIndex(x => new { x.State, x.StartsAt, x.Id });
    b.HasOne<User>().WithMany().HasForeignKey(x => x.HostId).OnDelete(DeleteBehavior.Restrict);
    b.HasOne<Venue>().WithMany().HasForeignKey(x => x.VenueId).OnDelete(DeleteBehavior.Restrict);
  }
}
public sealed class PartyMemberConfiguration : IEntityTypeConfiguration<PartyMember>
{
  public void Configure(EntityTypeBuilder<PartyMember> b)
  {
    b.ToTable("party_members");
    b.HasKey(x => new { x.PartyId, x.UserId });
    b.Property(x => x.UserId).HasConversion(x => x.Value, x => new UserId(x));
    b.HasIndex(x => new { x.UserId, x.State, x.PartyId });
    b.HasIndex(x => new { x.PartyId, x.State, x.UserId });
    b.HasOne<Party>().WithMany().HasForeignKey(x => x.PartyId).OnDelete(DeleteBehavior.Restrict);
    b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
  }
}
