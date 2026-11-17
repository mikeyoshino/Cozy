namespace Cozy.Infrastructure.Persistence.Configurations;

public sealed class ListingConfiguration : IEntityTypeConfiguration<Listing>
{
  public void Configure(EntityTypeBuilder<Listing> builder)
  {
    builder.HasKey(listing => listing.Id);
    builder.Property(listing => listing.Id).HasConversion(id => id.Value, value => new ListingId(value));
    builder.Property(listing => listing.FaceValue).HasPrecision(12, 2);
    builder.Property(listing => listing.AskingPrice).HasPrecision(12, 2);
    builder.HasIndex(listing => listing.TicketId).IsUnique();
    builder.HasIndex(listing => listing.Status);
  }
}
