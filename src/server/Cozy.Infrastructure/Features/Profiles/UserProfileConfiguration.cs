namespace Cozy.Infrastructure.Features.Profiles;

using Cozy.Domain.Features.Media;
using Cozy.Domain.Features.Profiles;

public sealed class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
  public void Configure(EntityTypeBuilder<UserProfile> builder)
  {
    builder.ToTable("user_profiles", table => table.HasCheckConstraint("ck_user_profiles_version", "version >= 0"));
    builder.HasKey(profile => profile.UserId);
    builder.Property(profile => profile.UserId).HasConversion(id => id.Value, value => new UserId(value));
    builder.Property(profile => profile.BirthDate).HasColumnType("date");
    builder.Property(profile => profile.Bio).HasMaxLength(500).IsRequired();
    builder.Property(profile => profile.Version).IsConcurrencyToken();
    builder.HasOne<User>().WithOne().HasForeignKey<UserProfile>(profile => profile.UserId).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne<MediaAsset>().WithMany().HasForeignKey(profile => profile.AvatarMediaId).OnDelete(DeleteBehavior.SetNull);
  }
}
