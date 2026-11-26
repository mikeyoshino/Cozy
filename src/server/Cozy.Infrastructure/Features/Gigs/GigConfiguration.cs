namespace Cozy.Infrastructure.Features.Gigs;

public sealed class GigConfiguration : IEntityTypeConfiguration<Gig>
{
  public void Configure(EntityTypeBuilder<Gig> builder)
  {
    builder.HasKey(gig => gig.Id);
    builder.Property(gig => gig.Id).HasConversion(id => id.Value, value => new GigId(value));
    builder.Property(gig => gig.Title).HasMaxLength(200).IsRequired();
    builder.Property(gig => gig.Color).HasMaxLength(7);
    builder.Property(gig => gig.ArtistIds).HasColumnType("uuid[]");
    builder.Property(gig => gig.GenreIds).HasColumnType("uuid[]");
    builder.Property(gig => gig.Version).IsConcurrencyToken();
    builder.Property(gig => gig.Status).HasDefaultValue(GigStatus.Published).HasSentinel(GigStatus.Published);
    builder.ToTable("gigs", table => table.HasCheckConstraint("ck_gigs_status", "status IN (1, 2, 3)"));
    builder.HasIndex(gig => new { gig.SeriesId, gig.OccurrenceDate }).IsUnique();
    builder.HasIndex(gig => new { gig.VenueId, gig.Date });
  }
}
