namespace Cozy.Infrastructure.Features.Media;

using Cozy.Domain.Features.Media;

public sealed class PublicProfilePhotoRetry(MediaService media)
{
  public Task<bool> RetryAsync(Guid mediaId, Guid ownerId, long expectedVersion, CancellationToken ct) =>
    media.RetryAsync(mediaId, ownerId, expectedVersion, MediaPurpose.PublicProfile, ct);
}
