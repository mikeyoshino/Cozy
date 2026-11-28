namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class ChatOutboxConfiguration : IEntityTypeConfiguration<ChatOutbox>
{
  public void Configure(EntityTypeBuilder<ChatOutbox> builder)
  {
    builder.ToTable("chat_outbox", table =>
    {
      table.HasCheckConstraint("ck_chat_outbox_shape",
        "(kind IN (0,3) AND message_id IS NOT NULL AND read_actor_id IS NULL AND target_user_id IS NULL) OR " +
        "(kind = 1 AND message_id IS NULL AND read_actor_id IS NOT NULL AND target_user_id IS NULL) OR " +
        "(kind = 2 AND message_id IS NULL AND read_actor_id IS NULL AND target_user_id IS NOT NULL)");
      table.HasCheckConstraint("ck_chat_outbox_progress", "sequence >= 0 AND attempts >= 0 AND ((lease_id IS NULL) = (lease_until IS NULL))");
      table.HasCheckConstraint("ck_chat_outbox_trace",
        "trace_parent IS NULL OR (trace_parent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-0[0-3]$' AND " +
        "substring(trace_parent from 4 for 32) <> repeat('0',32) AND substring(trace_parent from 37 for 16) <> repeat('0',16))");
    });
    builder.HasKey(outbox => outbox.Id);
    builder.Property(outbox => outbox.TargetUserId).HasConversion(id => id!.Value.Value, value => new UserId(value));
    builder.Property(outbox => outbox.ReadActorId).HasConversion(id => id!.Value.Value, value => new UserId(value));
    builder.Property(outbox => outbox.RecipientCursor).HasConversion(id => id!.Value.Value, value => new UserId(value));
    builder.Property(outbox => outbox.TraceParent).HasMaxLength(55);
    builder.Property(outbox => outbox.TerminalCode).HasMaxLength(80);
    builder.HasIndex(outbox => new { outbox.NextAttemptAt, outbox.CreatedAt, outbox.Id }).HasFilter("published_at IS NULL AND terminal_code IS NULL");
    builder.HasIndex(outbox => new { outbox.ConversationId, outbox.ReadActorId, outbox.Sequence }).IsUnique().HasFilter("kind = 1");
    builder.HasIndex(outbox => outbox.MessageId).IsUnique().HasFilter("kind = 0");
    builder.HasOne<Conversation>().WithMany().HasForeignKey(outbox => outbox.ConversationId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<ChatMessage>().WithMany().HasForeignKey(outbox => new { outbox.MessageId, outbox.ConversationId })
      .HasPrincipalKey(message => new { message.Id, message.ConversationId }).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<User>().WithMany().HasForeignKey(outbox => outbox.TargetUserId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<User>().WithMany().HasForeignKey(outbox => outbox.ReadActorId).OnDelete(DeleteBehavior.Restrict);
  }
}
