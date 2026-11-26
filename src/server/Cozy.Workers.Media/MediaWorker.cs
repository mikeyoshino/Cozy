namespace Cozy.Workers.Media;

using System.Text.Json;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Media;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Media;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

public sealed class MediaWorker(IServiceScopeFactory scopes, ImageProcessor processor,
  IConfiguration configuration, ILogger<MediaWorker> logger) : BackgroundService
{
  private const string Exchange = "media.events";
  private const string Queue = "media.image.process";
  private DateTimeOffset lastSweep;

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    while (!stoppingToken.IsCancellationRequested)
    {
      try
      {
        var factory = new ConnectionFactory
        {
          Uri = new Uri(configuration["Media:RabbitMq"] ?? "amqp://guest:guest@localhost:5672/"),
          AutomaticRecoveryEnabled = true
        };
        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), stoppingToken);
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, true, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(Queue, true, false, false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(Queue, Exchange, "media.image.processing.requested", cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync("media.image.dead", true, false, false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync("media.image.results", true, false, false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync("media.image.results", Exchange, "media.image.processing.completed", cancellationToken: stoppingToken);
        await channel.QueueBindAsync("media.image.results", Exchange, "media.image.processing.failed", cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);
        while (!stoppingToken.IsCancellationRequested && connection.IsOpen)
        {
          await PublishOutbox(channel, stoppingToken);
          var message = await channel.BasicGetAsync(Queue, false, stoppingToken);
          if (message is not null)
          {
            ProcessingMessage? request = null;
            try
            {
              request = JsonSerializer.Deserialize<ProcessingMessage>(message.Body.Span);
            }
            catch (JsonException exception)
            {
              logger.LogWarning(exception, "Invalid media processing message moved to the dead-letter queue");
            }
            var invalid = request is null || request.SchemaVersion != 1 || request.MediaId == Guid.Empty;
            var failed = !invalid && await Process(request!.MediaId, stoppingToken);
            if (invalid || failed)
            {
              await channel.BasicPublishAsync("", "media.image.dead", true,
                new BasicProperties { Persistent = true, ContentType = "application/json" }, message.Body, stoppingToken);
            }
            await channel.BasicAckAsync(message.DeliveryTag, false, stoppingToken);
          }
          await ReconcileResult(channel, stoppingToken);
          if (DateTimeOffset.UtcNow - lastSweep > TimeSpan.FromMinutes(1))
          {
            await Reconcile(stoppingToken);
            lastSweep = DateTimeOffset.UtcNow;
          }
          if (message is null)
          {
            await Task.Delay(250, stoppingToken);
          }
        }
      }
      catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
      {
        break;
      }
      catch (Exception exception)
      {
        logger.LogError(exception, "Media worker connection or processing failed; retrying");
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
      }
    }
  }

  private async Task ReconcileResult(IChannel channel, CancellationToken ct)
  {
    var message = await channel.BasicGetAsync("media.image.results", false, ct);
    if (message is null)
    {
      return;
    }
    ProcessingMessage? result = null;
    try
    {
      result = JsonSerializer.Deserialize<ProcessingMessage>(message.Body.Span);
    }
    catch (JsonException exception)
    {
      logger.LogWarning(exception, "Invalid media result moved to the dead-letter queue");
    }
    if (result is null || result.SchemaVersion != 1 || result.MediaId == Guid.Empty)
    {
      await channel.BasicPublishAsync("", "media.image.dead", true,
        new BasicProperties { Persistent = true, ContentType = "application/json" }, message.Body, ct);
    }
    else
    {
      using var scope = scopes.CreateScope();
      var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
      var postId = await work.Repository<MediaAsset>().Query().Where(x => x.Id == result.MediaId)
        .Select(x => x.PostId).SingleOrDefaultAsync(ct);
      await ReconcilePost(postId, ct);
    }
    await channel.BasicAckAsync(message.DeliveryTag, false, ct);
  }

  private async Task PublishOutbox(IChannel channel, CancellationToken ct)
  {
    using var scope = scopes.CreateScope();
    var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    var messages = await work.Repository<MediaOutboxMessage>().Query()
      .Where(x => x.PublishedAt == null).OrderBy(x => x.CreatedAt).Take(20).ToListAsync(ct);
    foreach (var message in messages)
    {
      var routingKey = message.EventType switch
      {
        "ImageProcessingRequested" => "media.image.processing.requested",
        "ImageProcessingCompleted" => "media.image.processing.completed",
        "ImageProcessingFailed" => "media.image.processing.failed",
        _ => throw new InvalidDataException("Unknown media outbox event type.")
      };
      var body = JsonSerializer.SerializeToUtf8Bytes(new ProcessingMessage(message.Id, 1, message.MediaId));
      await channel.BasicPublishAsync(Exchange, routingKey, true,
        new BasicProperties { Persistent = true, MessageId = message.Id.ToString(), ContentType = "application/json" }, body, ct);
      message.PublishedAt = DateTimeOffset.UtcNow;
      message.Attempts++;
      await work.SaveChangesAsync(ct);
    }
  }

  private async Task<bool> Process(Guid id, CancellationToken ct)
  {
    using var scope = scopes.CreateScope();
    var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    var locks = scope.ServiceProvider.GetRequiredService<IFeedTransactionLocks>();
    var claim = await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"media:{id}", ct);
      var asset = await work.Repository<MediaAsset>().FindAsync(x => x.Id == id, ct);
      var lease = asset?.Claim(DateTimeOffset.UtcNow);
      if (lease.HasValue)
      {
        await work.SaveChangesAsync(ct);
      }
      return (Asset: asset, Lease: lease);
    }, ct);
    if (claim.Asset is null || claim.Lease is null)
    {
      return false;
    }
    IReadOnlyList<MediaVariant> variants = [];
    string? error = null;
    for (var attempt = 0; attempt < 4; attempt++)
    {
      try
      {
        variants = await processor.ProcessAsync(claim.Asset, ct);
        error = null;
        break;
      }
      catch (InvalidDataException)
      {
        error = "media_invalid_image";
        break;
      }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
      {
        error = "media_processing_unavailable";
        logger.LogWarning(exception, "Media {MediaId} attempt {Attempt} failed", id, attempt + 1);
        if (attempt < 3)
        {
          await Task.Delay(TimeSpan.FromSeconds(1 << attempt), ct);
        }
      }
    }
    await work.ExecuteInTransactionAsync(async () =>
    {
      // Post lock precedes asset lock, matching publication/deletion writers.
      if (claim.Asset.PostId is { } attached)
      {
        await locks.LockAsync($"post:{attached}", ct);
      }
      await locks.LockAsync($"media:{id}", ct);
      var asset = await work.Repository<MediaAsset>().FindAsync(x => x.Id == id, ct);
      if (asset is null || !asset.Finish(claim.Lease.Value, error))
      {
        // A deletion may have purged files while this worker was encoding outside the lock.
        // Discard outputs written afterwards, without touching another active lease's files.
        if (asset?.Status == MediaStatus.Deleted)
        {
          var files = scope.ServiceProvider.GetRequiredService<IFileStorage>();
          await files.DeleteAsync(MediaStorageKeys.Staging(id), ct);
          foreach (var type in new[] { "thumbnail", "medium", "large" })
          {
            await files.DeleteAsync(MediaStorageKeys.Variant(id, type, 1), ct);
          }
          asset.MarkPurged(DateTimeOffset.UtcNow);
          await work.SaveChangesAsync(ct);
        }
        return false;
      }
      foreach (var variant in variants)
      {
        if (!await work.Repository<MediaVariant>().Query().AnyAsync(x => x.MediaId == id && x.Type == variant.Type && x.Version == variant.Version, ct))
        {
          work.Repository<MediaVariant>().Add(variant);
        }
      }
      work.Repository<MediaOutboxMessage>().Add(new() { MediaId = id, EventType = error is null ? "ImageProcessingCompleted" : "ImageProcessingFailed" });
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);
    await ReconcilePost(claim.Asset.PostId, ct);
    return error is not null;
  }

  private async Task ReconcilePost(Guid? id, CancellationToken ct)
  {
    if (id is null)
    {
      return;
    }
    using var scope = scopes.CreateScope();
    var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    var locks = scope.ServiceProvider.GetRequiredService<IFeedTransactionLocks>();
    await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"post:{id}", ct);
      var post = await work.Repository<Post>().FindAsync(x => x.Id == new PostId(id.Value), ct);
      var assets = await work.Repository<MediaAsset>().ListAsync(x => x.PostId == id, ct);
      if (post?.ReconcileMedia(assets.Count > 0 && assets.All(x => x.Status == MediaStatus.Ready),
        assets.Any(x => x.Status is MediaStatus.Failed or MediaStatus.Deleted or MediaStatus.Expired), DateTimeOffset.UtcNow) == true)
      {
        await work.SaveChangesAsync(ct);
      }
      return true;
    }, ct);
  }

  private async Task Reconcile(CancellationToken ct)
  {
    using var scope = scopes.CreateScope();
    var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    var now = DateTimeOffset.UtcNow;
    var stalled = await work.Repository<MediaAsset>().Query().Where(x => x.Status == MediaStatus.Uploaded ||
      (x.Status == MediaStatus.Processing && x.LeaseUntil < now)).OrderBy(x => x.CreatedAt).Take(20).Select(x => x.Id).ToListAsync(ct);
    foreach (var id in stalled)
    {
      work.Repository<MediaOutboxMessage>().Add(new() { MediaId = id, EventType = "ImageProcessingRequested" });
    }
    await work.SaveChangesAsync(ct);
    var pending = await work.Repository<Post>().Query().Where(x => x.Status == PostStatus.PendingMedia).Take(100).Select(x => x.Id).ToListAsync(ct);
    foreach (var id in pending)
    {
      await ReconcilePost(id.Value, ct);
    }
    var expired = await work.Repository<MediaAsset>().Query().Where(x => x.PurgedAt == null &&
      (x.Status == MediaStatus.Deleted || (x.PostId == null && x.ExpiresAt < now && x.Status != MediaStatus.Processing)))
      .OrderBy(x => x.ExpiresAt).Take(50).Select(x => x.Id).ToListAsync(ct);
    var locks = scope.ServiceProvider.GetRequiredService<IFeedTransactionLocks>();
    var files = scope.ServiceProvider.GetRequiredService<IFileStorage>();
    await files.CleanupTemporaryAsync(now.AddHours(-24), ct);
    foreach (var id in expired)
    {
      await work.ExecuteInTransactionAsync(async () =>
      {
        await locks.LockAsync($"media:{id}", ct);
        var asset = await work.Repository<MediaAsset>().FindAsync(x => x.Id == id, ct);
        if (asset is not null && asset.PurgedAt is null && (asset.Status == MediaStatus.Deleted ||
          (asset.PostId is null && asset.ExpiresAt < now && asset.Status != MediaStatus.Processing)))
        {
          asset.Delete();
          await files.DeleteAsync(MediaStorageKeys.Staging(id), ct);
          foreach (var type in new[] { "thumbnail", "medium", "large" })
          {
            await files.DeleteAsync(MediaStorageKeys.Variant(id, type, 1), ct);
          }
          asset.MarkPurged(now);
          await work.SaveChangesAsync(ct);
        }
        return true;
      }, ct);
    }
  }

  private sealed record ProcessingMessage(Guid EventId, int SchemaVersion, Guid MediaId);
}
