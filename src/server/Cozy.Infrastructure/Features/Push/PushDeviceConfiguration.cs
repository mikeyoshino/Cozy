namespace Cozy.Infrastructure.Features.Push;

using Cozy.Domain.Features.Chat;

public sealed class PushDeviceConfiguration : IEntityTypeConfiguration<SocialPushDevice>, IEntityTypeConfiguration<SocialPushJob>
{
  public void Configure(EntityTypeBuilder<SocialPushDevice> b)
  {
    b.ToTable("social_push_devices");
    b.HasKey(x => x.InstallationId);
    b.Property(x => x.UserId).HasConversion(x => x.Value, x => new UserId(x));
    b.Property(x => x.Platform).HasMaxLength(10);
    b.Property(x => x.SecretHash).HasMaxLength(64);
    b.Property(x => x.TokenHash).HasMaxLength(64);
    b.Property(x => x.Token).HasMaxLength(4096);
    b.HasIndex(x => x.TokenHash).IsUnique();
    b.HasIndex(x => x.UserId);
    b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
  }
  public void Configure(EntityTypeBuilder<SocialPushJob> b)
  {
    b.ToTable("social_push_jobs");
    b.HasKey(x => new { x.ConversationId, x.UserId });
    b.Property(x => x.UserId).HasConversion(x => x.Value, x => new UserId(x));
    b.Property(x => x.LastOutcome).HasMaxLength(30);
    b.Property(x => x.TerminalCode).HasMaxLength(80);
    b.HasIndex(x => x.NextAttemptAt).HasFilter("terminal_code IS NULL");
    b.HasOne<Cozy.Domain.Features.Chat.Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
    b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
  }
}
