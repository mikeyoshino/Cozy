namespace Cozy.Api.UnitTests.Features.Feed;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Feed;
using Xunit;

public sealed class PostPublicationTests
{
  [Fact]
  public void Check_in_only_post_can_publish()
  {
    var post = Post.RequestPublication(Guid.NewGuid(), "", Guid.NewGuid(), false, true, DateTimeOffset.UtcNow);
    Assert.Equal(PostStatus.Published, post.Status);
  }

  [Fact]
  public void Empty_post_is_rejected()
  {
    Assert.Throws<DomainException>(() => Post.RequestPublication(Guid.NewGuid(), " ", null, false, true, DateTimeOffset.UtcNow));
  }

  [Fact]
  public void Deleted_pending_post_cannot_reappear_when_processing_finishes()
  {
    var author = Guid.NewGuid();
    var post = Post.RequestPublication(author, "Photo", null, true, false, DateTimeOffset.UtcNow);
    Assert.Equal(PostStatus.PendingMedia, post.Status);
    post.Delete(author);
    Assert.False(post.ReconcileMedia(true, false, DateTimeOffset.UtcNow));
    Assert.Equal(PostStatus.Deleted, post.Status);
  }

  [Fact]
  public void Media_completion_publishes_once()
  {
    var now = DateTimeOffset.UtcNow;
    var post = Post.RequestPublication(Guid.NewGuid(), "Photo", null, true, false, now);
    Assert.True(post.ReconcileMedia(true, false, now));
    Assert.False(post.ReconcileMedia(true, false, now.AddMinutes(1)));
    Assert.Equal(now, post.PublishedAt);
  }
}
