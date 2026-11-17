namespace Cozy.Infrastructure.Persistence.Configurations;

public sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
  public void Configure(EntityTypeBuilder<Post> builder)
  {
    builder.HasKey(post => post.Id);
    builder.Property(post => post.Id).HasConversion(id => id.Value, value => new PostId(value));
    builder.Property(post => post.Text).HasMaxLength(4000);
    builder.Property(post => post.MediaUrl).HasMaxLength(1000);
    builder.HasIndex(post => post.CreatedAt);
    builder.HasIndex(post => post.AuthorUserId);
  }
}
