namespace Cozy.Infrastructure.Features.Profiles;

using Cozy.Domain.Features.Profiles;

public sealed class UserGenreConfiguration : IEntityTypeConfiguration<UserGenre>
{
  public void Configure(EntityTypeBuilder<UserGenre> builder)
  {
    builder.ToTable("user_genres");
    builder.HasKey(preference => new { preference.UserId, preference.GenreId });
    builder.Property(preference => preference.UserId).HasConversion(id => id.Value, value => new UserId(value));
    builder.Property(preference => preference.GenreId).HasConversion(id => id.Value, value => new GenreId(value));
    builder.HasIndex(preference => new { preference.GenreId, preference.UserId });
    builder.HasOne<User>().WithMany().HasForeignKey(preference => preference.UserId).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne<Genre>().WithMany().HasForeignKey(preference => preference.GenreId).OnDelete(DeleteBehavior.Restrict);
  }
}
