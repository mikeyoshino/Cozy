namespace Cozy.Infrastructure.Features.Genres;

public sealed class GenreConfiguration : IEntityTypeConfiguration<Genre>
{
  public void Configure(EntityTypeBuilder<Genre> builder)
  {
    builder.HasKey(genre => genre.Id);
    builder.Property(genre => genre.Id).HasConversion(id => id.Value, value => new GenreId(value));
    builder.Property(genre => genre.Slug).HasMaxLength(80).IsRequired();
    builder.Property(genre => genre.Name).HasMaxLength(120).IsRequired();
    builder.Property(genre => genre.SortOrder).IsRequired();
    builder.HasIndex(genre => genre.Slug).IsUnique();
  }
}
