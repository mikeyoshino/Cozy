namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;

public sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
  public void Configure(EntityTypeBuilder<ChatMessage> builder)
  {
    builder.ToTable("chat_messages", table =>
    {
      table.HasCheckConstraint("ck_chat_messages_payload",
        "(text IS NOT NULL AND length(btrim(text)) > 0 OR attachment_id IS NOT NULL) AND " +
        "(text IS NULL OR length(text) <= 4000) AND client_message_id <> '00000000-0000-0000-0000-000000000000'::uuid");
      table.HasCheckConstraint("ck_chat_messages_sequence", "sequence > 0");
      table.HasCheckConstraint("ck_chat_messages_hash", "payload_hash ~ '^[0-9a-f]{64}$'");
    });
    builder.HasKey(message => message.Id);
    builder.HasAlternateKey(message => new { message.Id, message.ConversationId });
    builder.Property(message => message.SenderId).HasConversion(id => id.Value, value => new UserId(value));
    builder.Property(message => message.Text).HasMaxLength(4000);
    builder.Property(message => message.PayloadHash).HasMaxLength(64).IsRequired();
    builder.HasIndex(message => new { message.SenderId, message.ClientMessageId }).IsUnique();
    builder.HasIndex(message => new { message.ConversationId, message.Sequence }).IsUnique();
    builder.HasOne<Conversation>().WithMany().HasForeignKey(message => message.ConversationId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<User>().WithMany().HasForeignKey(message => message.SenderId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<ChatAttachment>().WithMany().HasForeignKey(message => new { message.AttachmentId, message.ConversationId })
      .HasPrincipalKey(attachment => new { attachment.Id, attachment.ConversationId }).OnDelete(DeleteBehavior.Restrict);
  }
}
