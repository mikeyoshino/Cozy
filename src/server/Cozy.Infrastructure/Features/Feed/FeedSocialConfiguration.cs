namespace Cozy.Infrastructure.Features.Feed;

public sealed class FeedSocialConfiguration : IEntityTypeConfiguration<PostMedia>, IEntityTypeConfiguration<FeedRelationship>, IEntityTypeConfiguration<FeedComment>, IEntityTypeConfiguration<FeedMention>, IEntityTypeConfiguration<FeedNotification>, IEntityTypeConfiguration<ContentReport>, IEntityTypeConfiguration<ModerationAudit>, IEntityTypeConfiguration<FeedIdempotency>
{
  public void Configure(EntityTypeBuilder<PostMedia> b)
  {
    b.HasKey(x => new
    {
      x.PostId,
      x.MediaId
    });
    b.HasIndex(x => x.MediaId).IsUnique();
    b.HasIndex(x => new
    {
      x.PostId,
      x.SortOrder
    }).IsUnique();
  }

  public void Configure(EntityTypeBuilder<FeedRelationship> b)
  {
    b.HasKey(x => new
    {
      x.ActorId,
      x.TargetId,
      x.Kind
    });
    b.Property(x => x.Kind).HasMaxLength(20);
    b.HasIndex(x => new
    {
      x.TargetId,
      x.Kind
    });
  }

  public void Configure(EntityTypeBuilder<FeedComment> b)
  {
    b.HasKey(x => x.Id);
    b.Property(x => x.Text).HasMaxLength(280);
    b.HasIndex(x => new
    {
      x.PostId,
      x.RootId,
      x.CreatedAt,
      x.Id
    });
    b.Property(x => x.Version).IsConcurrencyToken();
  }

  public void Configure(EntityTypeBuilder<FeedMention> b)
  {
    b.HasKey(x => x.Id);
    b.HasIndex(x => x.PostId);
    b.HasIndex(x => x.CommentId);
  }

  public void Configure(EntityTypeBuilder<FeedNotification> b)
  {
    b.HasKey(x => x.Id);
    b.HasIndex(x => new
    {
      x.RecipientId,
      x.Kind,
      x.SourceEventId
    }).IsUnique();
    b.HasIndex(x => new
    {
      x.RecipientId,
      x.CreatedAt,
      x.Id
    });
  }

  public void Configure(EntityTypeBuilder<ContentReport> b)
  {
    b.HasKey(x => x.Id);
    b.HasIndex(x => new
    {
      x.ReporterId,
      x.PostId
    }).IsUnique();
    b.HasIndex(x => new
    {
      x.Status,
      x.CreatedAt
    });
    b.Property(x => x.Version).IsConcurrencyToken();
  }

  public void Configure(EntityTypeBuilder<ModerationAudit> b)
  {
    b.HasKey(x => x.Id);
  }

  public void Configure(EntityTypeBuilder<FeedIdempotency> b)
  {
    b.HasKey(x => new
    {
      x.ActorId,
      x.Operation,
      x.Key
    });
    b.Property(x => x.Key).HasMaxLength(100);
  }

}

