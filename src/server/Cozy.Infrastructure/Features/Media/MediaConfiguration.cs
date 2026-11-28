namespace Cozy.Infrastructure.Features.Media;

using Cozy.Domain.Features.Media;

public sealed class MediaConfiguration : IEntityTypeConfiguration<MediaAsset>,
  IEntityTypeConfiguration<MediaVariant>, IEntityTypeConfiguration<MediaOutboxMessage>,
  IEntityTypeConfiguration<MediaUploadRequest>
{
  public void Configure(EntityTypeBuilder<MediaUploadRequest> builder)
  {
    builder.ToTable("feed_media_upload_requests");
    builder.HasKey(x => new { x.OwnerId, x.Key });
    builder.Property(x => x.Key).HasMaxLength(100);
    builder.Property(x => x.RequestHash).HasMaxLength(64);
    builder.HasOne<MediaAsset>().WithMany().HasForeignKey(x => x.MediaId).OnDelete(DeleteBehavior.Cascade);
  }
  public void Configure(EntityTypeBuilder<MediaAsset> builder)
  {
    builder.ToTable("feed_media_assets", table => table.HasCheckConstraint("ck_media_purpose",
      "(purpose IN (0,1) AND private_conversation_id IS NULL AND chat_message_id IS NULL) OR " +
      "(purpose = 2 AND private_conversation_id IS NOT NULL AND post_id IS NULL)"));
    builder.HasKey(x => x.Id);
    builder.Property(x => x.Provider).HasMaxLength(20);
    builder.Property(x => x.ContentType).HasMaxLength(80);
    builder.Property(x => x.Checksum).HasMaxLength(64);
    builder.Property(x => x.ErrorCode).HasMaxLength(100);
    builder.Property(x => x.Version).IsConcurrencyToken();
    builder.HasIndex(x => new { x.Status, x.LeaseUntil });
    builder.HasIndex(x => new { x.OwnerId, x.ExpiresAt });
    builder.HasIndex(x => x.PostId);
    builder.HasOne<Cozy.Domain.Features.Chat.Conversation>().WithMany().HasForeignKey(x => x.PrivateConversationId).OnDelete(DeleteBehavior.Restrict);
    builder.HasOne<Cozy.Domain.Features.Chat.ChatMessage>().WithMany().HasForeignKey(x => new { x.ChatMessageId, x.PrivateConversationId })
      .HasPrincipalKey(x => new { x.Id, x.ConversationId }).OnDelete(DeleteBehavior.Restrict);
  }

  public void Configure(EntityTypeBuilder<MediaVariant> builder)
  {
    builder.ToTable("feed_media_variants");
    builder.HasKey(x => new { x.MediaId, x.Type, x.Version });
    builder.Property(x => x.Type).HasMaxLength(20);
    builder.Property(x => x.Provider).HasMaxLength(20);
    builder.Property(x => x.Key).HasMaxLength(300);
    builder.HasOne<MediaAsset>().WithMany().HasForeignKey(x => x.MediaId).OnDelete(DeleteBehavior.Cascade);
  }

  public void Configure(EntityTypeBuilder<MediaOutboxMessage> builder)
  {
    builder.ToTable("feed_media_outbox");
    builder.HasKey(x => x.Id);
    builder.Property(x => x.EventType).HasMaxLength(100);
    builder.Property(x => x.TraceParent).HasMaxLength(55);
    builder.HasIndex(x => new { x.PublishedAt, x.CreatedAt });
  }
}
