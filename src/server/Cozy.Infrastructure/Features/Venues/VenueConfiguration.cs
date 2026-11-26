namespace Cozy.Infrastructure.Features.Venues;

public sealed class VenueConfiguration : IEntityTypeConfiguration<Venue>
{
  public void Configure(EntityTypeBuilder<Venue> builder)
  {
    builder.HasKey(venue => venue.Id);
    builder.Property(venue => venue.Id).HasConversion(id => id.Value, value => new VenueId(value));
    builder.Property(venue => venue.Name).HasMaxLength(160).IsRequired();
    builder.Property(venue => venue.AddressLine).HasMaxLength(500).IsRequired();
    builder.Property(venue => venue.VenueType).HasMaxLength(20);
    builder.Property(venue => venue.Area).HasMaxLength(80);
    builder.Property(venue => venue.GenreIds).HasColumnType("uuid[]");
    builder.HasIndex(venue => new { venue.IsActive, venue.Latitude, venue.Longitude });
    builder.HasIndex(venue => venue.OwnerUserId);
  }
}
