namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class SocialWriteQuotaConfiguration : IEntityTypeConfiguration<SocialWriteQuota>
{
  public void Configure(EntityTypeBuilder<SocialWriteQuota> builder)
  {
    builder.ToTable("social_write_quotas", table =>
    {
      table.HasCheckConstraint("ck_social_write_quotas_count", "count > 0");
      table.HasCheckConstraint("ck_social_write_quotas_operation", "operation IN ('Send', 'Intro', 'Upload')");
    });
    builder.HasKey(quota => new { quota.UserId, quota.Operation, quota.BucketStart });
    builder.Property(quota => quota.UserId).HasConversion(id => id.Value, value => new UserId(value));
    builder.Property(quota => quota.Operation).HasConversion<string>().HasMaxLength(16);
    builder.HasIndex(quota => quota.BucketStart);
    builder.HasOne<User>().WithMany().HasForeignKey(quota => quota.UserId).OnDelete(DeleteBehavior.Cascade);
  }
}
