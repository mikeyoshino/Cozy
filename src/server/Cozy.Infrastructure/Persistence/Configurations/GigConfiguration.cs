namespace Cozy.Infrastructure.Persistence.Configurations;

public sealed class GigConfiguration : IEntityTypeConfiguration<Gig>
{
  public void Configure(EntityTypeBuilder<Gig> builder)
  {
    builder.HasKey(gig => gig.Id);
    builder.Property(gig => gig.Id).HasConversion(id => id.Value, value => new GigId(value));
    builder.Property(gig => gig.Title).HasMaxLength(200).IsRequired();
    builder.Property(gig => gig.ArtistIds).HasColumnType("uuid[]");
    builder.HasIndex(gig => new { gig.VenueId, gig.Date });
  }
}
