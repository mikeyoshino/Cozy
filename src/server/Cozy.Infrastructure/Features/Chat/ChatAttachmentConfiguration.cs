namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Media;

public sealed class ChatAttachmentConfiguration : IEntityTypeConfiguration<ChatAttachment>
{
  public void Configure(EntityTypeBuilder<ChatAttachment> builder)
  {
    builder.ToTable("chat_attachments", table => table.HasCheckConstraint("ck_chat_attachments_state", "state IN (0, 1, 2, 3)"));
    builder.HasKey(attachment => attachment.Id);
    builder.HasAlternateKey(attachment => new { attachment.Id, attachment.ConversationId });
    builder.Property(attachment => attachment.OwnerId).HasConversion(id => id.Value, value => new UserId(value));
    builder.HasIndex(attachment => attachment.MediaId).IsUnique();
    builder.HasIndex(attachment => attachment.MessageId).IsUnique().HasFilter("message_id IS NOT NULL");
    builder.HasOne<User>().WithMany().HasForeignKey(attachment => attachment.OwnerId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<Conversation>().WithMany().HasForeignKey(attachment => attachment.ConversationId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<MediaAsset>().WithMany().HasForeignKey(attachment => attachment.MediaId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<ChatMessage>().WithMany().HasForeignKey(attachment => new { attachment.MessageId, attachment.ConversationId })
      .HasPrincipalKey(message => new { message.Id, message.ConversationId }).OnDelete(DeleteBehavior.Restrict);
  }
}
