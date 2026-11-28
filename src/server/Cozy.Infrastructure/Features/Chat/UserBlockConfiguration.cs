namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class UserBlockConfiguration : IEntityTypeConfiguration<UserBlock>
{
  public void Configure(EntityTypeBuilder<UserBlock> builder)
  {
    builder.ToTable("user_blocks", table => table.HasCheckConstraint("ck_user_blocks_no_self", "blocker_id <> blocked_id"));
    builder.HasKey(block => new { block.BlockerId, block.BlockedId });
    builder.Property(block => block.BlockerId).HasConversion(id => id.Value, value => new UserId(value));
    builder.Property(block => block.BlockedId).HasConversion(id => id.Value, value => new UserId(value));
    builder.HasIndex(block => new { block.BlockedId, block.BlockerId });
    builder.HasOne<User>().WithMany().HasForeignKey(block => block.BlockerId).OnDelete(DeleteBehavior.Cascade);
    builder.HasOne<User>().WithMany().HasForeignKey(block => block.BlockedId).OnDelete(DeleteBehavior.Cascade);
  }
}
