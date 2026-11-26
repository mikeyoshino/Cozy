namespace Cozy.Infrastructure.Features.Artists;

public sealed class ArtistConfiguration : IEntityTypeConfiguration<Artist>
{
  public void Configure(EntityTypeBuilder<Artist> builder)
  {
    builder.HasKey(artist => artist.Id);
    builder.Property(artist => artist.Id).HasConversion(id => id.Value, value => new ArtistId(value));
    builder.Property(artist => artist.Name).HasMaxLength(160).IsRequired();
    builder.Property(artist => artist.Color).HasMaxLength(7);
    builder.Property(artist => artist.Bio).HasMaxLength(2000);
    builder.Property(artist => artist.ImageUrl).HasMaxLength(500);
    builder.Property(artist => artist.GenreIds).HasColumnType("uuid[]");
    builder.HasIndex(artist => artist.Name);
    builder.Property(artist => artist.Version).IsConcurrencyToken();
  }
}
