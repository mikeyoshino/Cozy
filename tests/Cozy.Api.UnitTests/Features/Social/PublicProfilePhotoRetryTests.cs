namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Application.Abstractions;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Features.Media;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static ChatTestFixture;

public sealed class PublicProfilePhotoRetryTests
{
  [Fact]
  public async Task Public_profile_retry_reuses_media_version_and_queues_durable_processing()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await using var db = f.Database.Open();
    var photo = MediaAsset.Create(f.A.Id.Value, "image/png", 4, f.Database.Clock.Now, MediaPurpose.PublicProfile);
    photo.Complete(4, new string('a', 64), f.Database.Clock.Now);
    photo.Finish(photo.Claim(f.Database.Clock.Now)!.Value, "media_processing_unavailable");
    db.Add(photo);
    await db.SaveChangesAsync(Ct);
    var type = typeof(Cozy.Infrastructure.DependencyInjection).Assembly.GetType("Cozy.Infrastructure.Features.Media.PublicProfilePhotoRetry");
    Assert.NotNull(type);
    var media = new MediaService(db, new PostgresFeedTransactionLocks(db), new NoFiles(), f.Database.Clock);
    var source = Activator.CreateInstance(type, media)!;
    Assert.True(await (Task<bool>)type.GetMethod("RetryAsync")!.Invoke(source, [photo.Id, f.A.Id.Value, photo.Version, Ct])!);
    db.ChangeTracker.Clear();
    Assert.Equal(MediaStatus.Uploaded, (await db.Set<MediaAsset>().SingleAsync(Ct)).Status);
    Assert.Equal(1, await db.Set<MediaOutboxMessage>().CountAsync(x => x.MediaId == photo.Id, Ct));
    Assert.Equal(6 * 1024 * 1024, MediaAsset.MaximumBytes);
    Assert.Equal(10 * 1024 * 1024, MediaAsset.MaximumPrivateBytes);
  }

  private sealed class NoFiles : IFileStorage
  {
    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) => throw new NotSupportedException();
    public Task SaveAsync(string key, Stream content, long maximumBytes, CancellationToken ct) => throw new NotSupportedException();
    public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    public Task CleanupTemporaryAsync(DateTimeOffset olderThan, CancellationToken ct) => Task.CompletedTask;
  }
}
