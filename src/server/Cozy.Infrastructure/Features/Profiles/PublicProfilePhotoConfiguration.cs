namespace Cozy.Infrastructure.Features.Profiles;

using Cozy.Domain.Features.Media;
using Cozy.Domain.Features.Profiles;

public sealed class PublicProfilePhotoConfiguration : IEntityTypeConfiguration<PublicProfilePhoto>
{
  public void Configure(EntityTypeBuilder<PublicProfilePhoto> builder)
  {
    builder.ToTable("public_profile_photos", table =>
      table.HasCheckConstraint("ck_public_profile_photos_position", "position BETWEEN 0 AND 8"));
    builder.HasKey(photo => new { photo.UserId, photo.MediaId });
    builder.Property(photo => photo.UserId).HasConversion(id => id.Value, value => new UserId(value));
    builder.HasIndex(photo => new { photo.UserId, photo.Position }).IsUnique();
    builder.HasOne<User>().WithMany().HasForeignKey(photo => photo.UserId).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne<MediaAsset>().WithMany().HasForeignKey(photo => photo.MediaId).OnDelete(DeleteBehavior.Cascade);
  }
}
