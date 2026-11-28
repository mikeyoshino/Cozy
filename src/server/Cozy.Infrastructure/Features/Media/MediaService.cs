namespace Cozy.Infrastructure.Features.Media;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Feed;
using Cozy.Application.Features.Media;
using Cozy.Contracts.Features.Media;
using Cozy.Domain.Features.Media;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Identity;

public sealed class MediaService(IUnitOfWork work, IFeedTransactionLocks locks, IFileStorage files, TimeProvider clock)
{
  public async Task<MediaUploadSession> CreateAsync(Guid owner, string key, CreateMediaUpload request, CancellationToken ct,
    MediaPurpose purpose = MediaPurpose.Feed, Guid? conversationId = null)
  {
    if (owner == Guid.Empty || string.IsNullOrWhiteSpace(key) || key.Length > 100 || request.FileName?.Length > 200 ||
        request.Bytes <= 0 || request.Bytes > (purpose == MediaPurpose.PrivateChat ? MediaAsset.MaximumPrivateBytes : MediaAsset.MaximumBytes) ||
        request.ContentType is not ("image/jpeg" or "image/png" or "image/webp"))
    {
      throw new FeedException("Invalid upload request or idempotency key.", 400);
    }
    var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(purpose == MediaPurpose.Feed
      ? JsonSerializer.Serialize(request) : JsonSerializer.Serialize(new { request, purpose, conversationId }))));
    return await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"upload-owner:{owner}", ct);
      var requests = work.Repository<MediaUploadRequest>();
      var previous = await requests.FindAsync(x => x.OwnerId == owner && x.Key == key, ct);
      MediaAsset asset;
      if (previous is not null)
      {
        if (previous.RequestHash != hash)
        {
          throw new FeedException("Idempotency key has a different payload.", 409);
        }
        asset = await OwnedAsync(previous.MediaId, owner, ct, purpose);
      }
      else
      {
        var now = clock.GetUtcNow();
        var active = await work.Repository<MediaAsset>().Query().CountAsync(
          x => x.OwnerId == owner && x.CreatedAt > now.AddHours(-1), ct);
        if (active >= 100)
        {
          throw new FeedException("Upload quota exceeded. Try again later.", 429);
        }
        asset = MediaAsset.Create(owner, request.ContentType, request.Bytes, now, purpose, conversationId);
        work.Repository<MediaAsset>().Add(asset);
        if (purpose == MediaPurpose.PrivateChat)
          work.Repository<ChatAttachment>().Add(ChatAttachment.Create(conversationId!.Value, new UserId(owner), asset.Id));
        requests.Add(new() { OwnerId = owner, Key = key, RequestHash = hash, MediaId = asset.Id });
        await work.SaveChangesAsync(ct);
      }
      return new MediaUploadSession(asset.Id, "PUT", $"/api/v2/media/uploads/{asset.Id}/content",
        new Dictionary<string, string> { ["Content-Type"] = asset.ContentType }, asset.ExpiresAt);
    }, ct);
  }

  public async Task UploadAsync(Guid id, Guid owner, Stream input, CancellationToken ct, MediaPurpose purpose = MediaPurpose.Feed)
  {
    var expected = (await OwnedAsync(id, owner, ct, purpose)).ExpectedBytes;
    using var buffer = new MemoryStream();
    var chunk = new byte[81920];
    int count;
    while ((count = await input.ReadAsync(chunk, ct)) > 0)
    {
      if (buffer.Length + count > expected)
      {
        throw new FeedException("Image exceeds the declared size.", 413);
      }
      await buffer.WriteAsync(chunk.AsMemory(0, count), ct);
    }
    if (buffer.Length != expected)
    {
      throw new FeedException("Incomplete image upload.", 400);
    }
    await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"media:{id}", ct);
      var asset = await OwnedAsync(id, owner, ct, purpose);
      if (asset.Status is MediaStatus.Uploaded or MediaStatus.Processing or MediaStatus.Ready)
      {
        buffer.Position = 0;
        var checksum = Convert.ToHexStringLower(await SHA256.HashDataAsync(buffer, ct));
        if (string.Equals(asset.Checksum, checksum, StringComparison.Ordinal))
        {
          await using var staged = await files.OpenReadAsync(MediaStorageKeys.Staging(id), ct);
          if (staged is null)
          {
            buffer.Position = 0;
            await files.SaveAsync(MediaStorageKeys.Staging(id), buffer, asset.ExpectedBytes, ct);
          }
          return true;
        }
        throw new FeedException("Completed upload content cannot be replaced.", 409);
      }
      if (asset.Status != MediaStatus.Pending || clock.GetUtcNow() >= asset.ExpiresAt)
      {
        throw new FeedException("Upload is expired or already completed.", 409);
      }
      // Rewind the bounded buffer when the SQL execution strategy retries.
      buffer.Position = 0;
      await files.SaveAsync(MediaStorageKeys.Staging(id), buffer, asset.ExpectedBytes, ct);
      return true;
    }, ct);
  }

  public async Task<MediaStatusDetails> CompleteAsync(Guid id, Guid owner, CancellationToken ct, MediaPurpose purpose = MediaPurpose.Feed)
  {
    return await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"media:{id}", ct);
      var asset = await OwnedAsync(id, owner, ct, purpose);
      await using var stream = await files.OpenReadAsync(MediaStorageKeys.Staging(id), ct)
        ?? throw new FeedException("Upload content is missing.", 409);
      var checksum = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
      if (asset.Complete(stream.Length, checksum, clock.GetUtcNow()))
      {
        work.Repository<MediaOutboxMessage>().Add(MediaTraceContext.CreateOutbox(id, "ImageProcessingRequested"));
        await work.SaveChangesAsync(ct);
      }
      return Status(asset);
    }, ct);
  }

  public async Task<MediaStatusDetails> StatusAsync(Guid id, Guid owner, CancellationToken ct, MediaPurpose purpose = MediaPurpose.Feed)
  {
    return Status(await OwnedAsync(id, owner, ct, purpose));
  }

  public async Task DeleteAsync(Guid id, Guid owner, CancellationToken ct)
  {
    await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"media:{id}", ct);
      var asset = await OwnedAsync(id, owner, ct);
      if (asset.PostId.HasValue)
      {
        throw new FeedException("Delete the owning post before removing attached media.", 409);
      }

      asset.Delete();
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);
  }

  public Task<bool> RetryAsync(Guid id, Guid owner, long version, MediaPurpose purpose, CancellationToken ct) =>
    work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"media:{id}", ct);
      var asset = await OwnedAsync(id, owner, ct, purpose);
      asset.Retry(version);
      work.Repository<MediaOutboxMessage>().Add(MediaTraceContext.CreateOutbox(id, "ImageProcessingRequested"));
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);

  private async Task<MediaAsset> OwnedAsync(Guid id, Guid owner, CancellationToken ct, MediaPurpose purpose = MediaPurpose.Feed)
  {
    return await work.Repository<MediaAsset>().FindAsync(x => x.Id == id && x.OwnerId == owner && x.Purpose == purpose, ct)
      ?? throw new FeedException("Media not found.", 404);
  }

  private static MediaStatusDetails Status(MediaAsset asset)
  {
    return new(asset.Id, asset.Status.ToString(), asset.ErrorCode,
      asset.Status == MediaStatus.Failed && asset.ErrorCode == "media_processing_unavailable", asset.Version);
  }
}
