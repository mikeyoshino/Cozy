namespace Cozy.Api.UnitTests.Features.Feed;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Media;
using Xunit;

public sealed class MediaAssetTests
{
  private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
  private const string Checksum = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

  [Fact]
  public void Purge_requires_deletion_and_prevents_repeat_cleanup()
  {
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/png", 100, Now);
    Assert.Throws<DomainException>(() => asset.MarkPurged(Now));
    asset.Delete();
    asset.MarkPurged(Now);
    Assert.Equal(Now, asset.PurgedAt);
    Assert.Null(asset.Claim(Now));
  }

  [Fact]
  public void Retry_requires_transient_failure_and_current_version()
  {
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/png", 100, Now);
    asset.Complete(100, Checksum, Now);
    var lease = asset.Claim(Now)!.Value;
    asset.Finish(lease, "media_processing_unavailable");
    Assert.Throws<DomainException>(() => asset.Retry(asset.Version - 1));
    asset.Retry(asset.Version);
    Assert.Equal(MediaStatus.Uploaded, asset.Status);
    Assert.Null(asset.ErrorCode);
    lease = asset.Claim(Now)!.Value;
    asset.Finish(lease, "media_invalid_image");
    Assert.Throws<DomainException>(() => asset.Retry(asset.Version));
  }

  [Fact]
  public void Completion_is_idempotent_and_rejects_replaced_content()
  {
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/jpeg", 100, Now);
    Assert.True(asset.Complete(100, Checksum, Now));
    Assert.False(asset.Complete(100, Checksum, Now));
    Assert.Throws<DomainException>(() => asset.Complete(100, new string('b', 64), Now));
  }

  [Fact]
  public void Deleted_asset_cannot_be_completed_by_an_old_worker()
  {
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/png", 100, Now);
    asset.Complete(100, Checksum, Now);
    var lease = asset.Claim(Now)!.Value;
    asset.Delete();
    Assert.False(asset.Finish(lease, null));
    Assert.Equal(MediaStatus.Deleted, asset.Status);
  }

  [Fact]
  public void Expired_lease_cannot_finish_after_another_worker_claims()
  {
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/webp", 100, Now);
    asset.Complete(100, Checksum, Now);
    var oldLease = asset.Claim(Now)!.Value;
    Assert.Null(asset.Claim(Now.AddMinutes(1)));
    var newLease = asset.Claim(Now.AddMinutes(6))!.Value;
    Assert.False(asset.Finish(oldLease, null));
    Assert.True(asset.Finish(newLease, null));
  }

  [Fact]
  public void Attachment_requires_owner_and_exclusive_post_binding()
  {
    var owner = Guid.NewGuid();
    var asset = MediaAsset.Create(owner, "image/jpeg", 100, Now);
    var post = Guid.NewGuid();
    Assert.Throws<DomainException>(() => asset.Attach(Guid.NewGuid(), post, Now));
    asset.Attach(owner, post, Now);
    Assert.Throws<DomainException>(() => asset.Attach(owner, Guid.NewGuid(), Now));
  }

  [Fact]
  public void Expired_or_incomplete_upload_is_rejected()
  {
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/jpeg", 100, Now);
    Assert.Throws<DomainException>(() => asset.Complete(99, Checksum, Now));
    Assert.Throws<DomainException>(() => asset.Complete(100, Checksum, Now.AddDays(1)));
  }
}
