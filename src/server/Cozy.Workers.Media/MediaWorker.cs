namespace Cozy.Workers.Media;

using System.Diagnostics;
using System.Text.Json;
using Cozy.Application.Abstractions;
using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Media;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Media;
using Cozy.Observability;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

public sealed class MediaWorker(IServiceScopeFactory scopes, ImageProcessor processor,
  IConfiguration configuration, ILogger<MediaWorker> logger) : BackgroundService
{
  private const string Exchange = "media.events";
  private const string Queue = "media.image.process";
  private const string ResultsQueue = "media.image.results";
  private const string DeadQueue = "media.image.dead";
  private const string WorkerJob = "media_worker";
  private const string ImageJob = "media_image";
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
        await channel.QueueDeclareAsync(DeadQueue, true, false, false, cancellationToken: stoppingToken);
        await channel.QueueDeclareAsync(ResultsQueue, true, false, false, cancellationToken: stoppingToken);
        await channel.QueueBindAsync(ResultsQueue, Exchange, "media.image.processing.completed", cancellationToken: stoppingToken);
        await channel.QueueBindAsync(ResultsQueue, Exchange, "media.image.processing.failed", cancellationToken: stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);
        while (!stoppingToken.IsCancellationRequested && connection.IsOpen)
        {
          await PublishOutbox(channel, stoppingToken);
          var message = await channel.BasicGetAsync(Queue, false, stoppingToken);
          if (message is not null)
          {
            await HandleDelivery(channel, message, isResult: false, stoppingToken);
          }
          await ReconcileResult(channel, stoppingToken);
          if (DateTimeOffset.UtcNow - lastSweep > TimeSpan.FromMinutes(1))
          {
            await ReconcileWithTelemetry(stoppingToken);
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
        var outcome = exception is InvalidDataException ? CozyDiagnostics.InvalidEvent : CozyDiagnostics.Error;
        CozyDiagnostics.WorkerFailure(WorkerJob, outcome);
        using (CozyDiagnostics.StartOperation("media_worker.retry"))
        {
          ExceptionTelemetry.Record(logger, exception, WorkerJob);
        }
        CozyDiagnostics.WorkerRetry(WorkerJob, outcome);
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
      }
    }
  }

  private async Task ReconcileResult(IChannel channel, CancellationToken ct)
  {
    if (await channel.BasicGetAsync(ResultsQueue, false, ct) is { } message)
    {
      await HandleDelivery(channel, message, isResult: true, ct);
    }
  }

  private async Task HandleDelivery(IChannel channel, BasicGetResult message, bool isResult, CancellationToken ct)
  {
    using var delivery = MediaTraceContext.StartMessage(isResult ? "process_result" : "process_request",
      ActivityKind.Consumer, MediaTraceContext.ReadHeaders(message.BasicProperties.Headers));
    using var job = CozyDiagnostics.StartWorker(isResult ? "media_result" : ImageJob);
    try
    {
      ProcessingMessage? payload = null;
      Exception? failure = null;
      try
      {
        payload = JsonSerializer.Deserialize<ProcessingMessage>(message.Body.Span);
      }
      catch (JsonException exception)
      {
        failure = exception;
      }

      var outcome = CozyDiagnostics.Success;
      if (payload is null || payload.SchemaVersion != 1 || payload.MediaId == Guid.Empty)
      {
        outcome = CozyDiagnostics.InvalidMessage;
      }
      else if (isResult)
      {
        using var scope = scopes.CreateScope();
        var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var postId = await work.Repository<MediaAsset>().Query().Where(x => x.Id == payload.MediaId)
          .Select(x => x.PostId).SingleOrDefaultAsync(ct);
        await ReconcilePost(postId, ct);
      }
      else
      {
        (outcome, failure) = await Process(payload.MediaId, delivery.Context, ct);
      }

      if (outcome is CozyDiagnostics.InvalidMessage or CozyDiagnostics.InvalidImage or CozyDiagnostics.Unavailable)
      {
        await PublishMessage(channel, "", DeadQueue, "publish_dead_letter", delivery.Context, message.Body, null, ct);
      }
      await channel.BasicAckAsync(message.DeliveryTag, false, ct);
      delivery.Outcome = job.Outcome = outcome;

      if (outcome == CozyDiagnostics.Unavailable && failure is not null)
      {
        ExceptionTelemetry.Record(logger, failure, ImageJob);
      }
      else if (outcome is CozyDiagnostics.InvalidMessage or CozyDiagnostics.InvalidImage)
      {
        logger.LogWarning("Media delivery moved to the dead-letter queue: {outcome}", outcome);
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      delivery.Outcome = job.Outcome = CozyDiagnostics.Cancelled;
      throw;
    }
    catch
    {
      delivery.Outcome = job.Outcome = CozyDiagnostics.Error;
      throw;
    }
  }

  private async Task PublishOutbox(IChannel channel, CancellationToken ct)
  {
    using var scope = scopes.CreateScope();
    var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    var messages = await work.Repository<MediaOutboxMessage>().Query()
      .Where(x => x.PublishedAt == null).OrderBy(x => x.CreatedAt).Take(20).ToListAsync(ct);
    foreach (var message in messages)
    {
      using var job = CozyDiagnostics.StartWorker("media_outbox");
      try
      {
        var (key, operation) = message.EventType switch
        {
          "ImageProcessingRequested" => ("media.image.processing.requested", "publish_request"),
          "ImageProcessingCompleted" => ("media.image.processing.completed", "publish_result"),
          "ImageProcessingFailed" => ("media.image.processing.failed", "publish_result"),
          _ => throw new InvalidDataException("Unknown media outbox event type.")
        };
        var body = JsonSerializer.SerializeToUtf8Bytes(new ProcessingMessage(message.Id, 1, message.MediaId));
        await PublishMessage(channel, Exchange, key, operation, MediaTraceContext.Parse(message.TraceParent),
          body, message.Id.ToString(), ct);
        message.PublishedAt = DateTimeOffset.UtcNow;
        message.Attempts++;
        await work.SaveChangesAsync(ct);
      }
      catch (OperationCanceledException) when (ct.IsCancellationRequested)
      {
        job.Outcome = CozyDiagnostics.Cancelled;
        throw;
      }
      catch (InvalidDataException)
      {
        job.Outcome = CozyDiagnostics.InvalidEvent;
        throw;
      }
      catch
      {
        job.Outcome = CozyDiagnostics.Error;
        throw;
      }
    }
  }

  private static async Task PublishMessage(IChannel channel, string exchange, string routingKey, string operation,
    ActivityContext parent, ReadOnlyMemory<byte> body, string? messageId, CancellationToken ct)
  {
    using var publish = MediaTraceContext.StartMessage(operation, ActivityKind.Producer, parent);
    try
    {
      await channel.BasicPublishAsync(exchange, routingKey, true, new BasicProperties
      {
        Persistent = true,
        MessageId = messageId,
        ContentType = "application/json",
        Headers = MediaTraceContext.Headers(publish.Context)
      }, body, ct);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      publish.Outcome = CozyDiagnostics.Cancelled;
      throw;
    }
    catch
    {
      publish.Outcome = CozyDiagnostics.Error;
      throw;
    }
  }

  private async Task<(string Outcome, Exception? Failure)> Process(Guid id, ActivityContext context, CancellationToken ct)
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
      return (CozyDiagnostics.Skipped, null);
    }
    IReadOnlyList<MediaVariant> variants = [];
    string? error = null;
    Exception? failure = null;
    for (var attempt = 0; attempt < 4; attempt++)
    {
      try
      {
        variants = await processor.ProcessAsync(claim.Asset, ct);
        error = null;
        failure = null;
        break;
      }
      catch (InvalidDataException exception)
      {
        error = "media_invalid_image";
        failure = exception;
        break;
      }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
      {
        error = "media_processing_unavailable";
        failure = exception;
        if (attempt < 3)
        {
          CozyDiagnostics.WorkerRetry(ImageJob, CozyDiagnostics.Unavailable);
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
      work.Repository<MediaOutboxMessage>().Add(MediaTraceContext.CreateOutbox(id,
        error is null ? "ImageProcessingCompleted" : "ImageProcessingFailed", context));
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);
    await ReconcilePost(claim.Asset.PostId, ct);
    return (error switch
    {
      null => CozyDiagnostics.Success,
      "media_invalid_image" => CozyDiagnostics.InvalidImage,
      _ => CozyDiagnostics.Unavailable
    }, failure);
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

  private async Task ReconcileWithTelemetry(CancellationToken ct)
  {
    using var job = CozyDiagnostics.StartWorker("media_reconcile");
    try
    {
      await Reconcile(ct);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      job.Outcome = CozyDiagnostics.Cancelled;
      throw;
    }
    catch
    {
      job.Outcome = CozyDiagnostics.Error;
      throw;
    }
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
      work.Repository<MediaOutboxMessage>().Add(MediaTraceContext.CreateOutbox(id, "ImageProcessingRequested"));
    }
    await work.SaveChangesAsync(ct);
    var pending = await work.Repository<Post>().Query().Where(x => x.Status == PostStatus.PendingMedia).Take(100).Select(x => x.Id).ToListAsync(ct);
    foreach (var id in pending)
    {
      await ReconcilePost(id.Value, ct);
    }
    var expired = await work.Repository<MediaAsset>().Query().Where(x => x.PurgedAt == null &&
      (x.Status == MediaStatus.Deleted || (x.PostId == null && x.ChatMessageId == null &&
        !work.Repository<Cozy.Domain.Features.Profiles.PublicProfilePhoto>().Query().Any(p => p.MediaId == x.Id) &&
        x.ExpiresAt < now && x.Status != MediaStatus.Processing)))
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
          (asset.PostId is null && asset.ChatMessageId is null &&
            !await work.Repository<Cozy.Domain.Features.Profiles.PublicProfilePhoto>().Query().AnyAsync(p => p.MediaId == asset.Id, ct) &&
            asset.ExpiresAt < now && asset.Status != MediaStatus.Processing)))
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
