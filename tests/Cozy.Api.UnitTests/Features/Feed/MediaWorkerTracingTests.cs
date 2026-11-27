namespace Cozy.Api.UnitTests.Features.Feed;

using System.Collections.Concurrent;
using System.Diagnostics;
using Cozy.Application.Abstractions;
using Cozy.Application.Common.Diagnostics;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Features.Media;
using Cozy.Infrastructure.Persistence;
using Cozy.Workers.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using RabbitMQ.Client;
using Xunit;

public sealed class MediaWorkerTracingTests
{
  [Fact]
  public async Task CorruptUploadContinuesItsTraceThroughPostgresRabbitMqResultAndDeadLetter()
  {
    var postgres = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    var rabbit = Environment.GetEnvironmentVariable("COZY_TEST_RABBITMQ");
    Assert.SkipWhen(string.IsNullOrWhiteSpace(postgres) || string.IsNullOrWhiteSpace(rabbit),
      "Set COZY_TEST_POSTGRES and COZY_TEST_RABBITMQ (a dedicated broker or virtual host) for the media worker trace test.");
    var database = new NpgsqlConnectionStringBuilder(postgres) { Database = $"media_trace_test_{Guid.NewGuid():N}" };
    var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Media:RabbitMq"] = rabbit }).Build();
    var files = new MemoryFiles();
    await using var services = new ServiceCollection()
      .AddDbContext<CozyDbContext>(options => options.UseNpgsql(database.ConnectionString))
      .AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<CozyDbContext>())
      .AddScoped<IFeedTransactionLocks, PostgresFeedTransactionLocks>()
      .AddSingleton<IFileStorage>(files)
      .BuildServiceProvider();
    var scopes = services.GetRequiredService<IServiceScopeFactory>();
    await using var testScope = scopes.CreateAsyncScope();
    var db = testScope.ServiceProvider.GetRequiredService<CozyDbContext>();
    var ct = TestContext.Current.CancellationToken;
    await db.Database.MigrateAsync(ct);
    try
    {
      var owner = Guid.NewGuid();
      var media = new MediaService(db, new PostgresFeedTransactionLocks(db), files, TimeProvider.System);
      var upload = await media.CreateAsync(owner, "upload", new("image.png", "image/png", 8), ct);
      await using var corrupt = new MemoryStream("notimage"u8.ToArray());
      await media.UploadAsync(upload.MediaId, owner, corrupt, ct);
      ActivityTraceId traceId;
      ActivitySpanId requestSpanId;
      using (var request = new Activity("complete-request").SetIdFormat(ActivityIdFormat.W3C).Start())
      {
        request.AddBaggage("email", "private@example.org");
        request.TraceStateString = "vendor=private";
        await media.CompleteAsync(upload.MediaId, owner, ct);
        traceId = request.TraceId;
        requestSpanId = request.SpanId;
        var row = await db.Set<MediaOutboxMessage>().SingleAsync(ct);
        Assert.Equal(request.SpanId, MediaTraceContext.Parse(row.TraceParent).SpanId);
      }

      var spans = new ConcurrentDictionary<string, Activity>();
      var resultHandled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      using var listen = new ActivityListener
      {
        ShouldListenTo = source => source.Name == CozyDiagnostics.SourceName,
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        ActivityStopped = activity =>
        {
          if (activity.TraceId == traceId)
          {
            spans.TryAdd(activity.OperationName, activity);
            if (activity.OperationName == "process_result")
            {
              resultHandled.TrySetResult();
            }
          }
        }
      };
      ActivitySource.AddActivityListener(listen);
      using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
      timeout.CancelAfter(TimeSpan.FromSeconds(30));
      using var worker = new MediaWorker(scopes, new ImageProcessor(files), config, NullLogger<MediaWorker>.Instance);
      await worker.StartAsync(ct);
      try
      {
        await resultHandled.Task.WaitAsync(timeout.Token);
        Assert.Equal(requestSpanId, spans["publish_request"].ParentSpanId);
        Assert.Equal(spans["publish_request"].SpanId, spans["process_request"].ParentSpanId);
        Assert.Equal(spans["process_request"].SpanId, spans["publish_result"].ParentSpanId);
        Assert.Equal(spans["publish_result"].SpanId, spans["process_result"].ParentSpanId);
        Assert.Equal(spans["process_request"].SpanId, spans["publish_dead_letter"].ParentSpanId);
        Assert.Equal("invalid_image", spans["process_request"].GetTagItem("outcome"));
        Assert.All(spans.Values, span =>
        {
          Assert.Empty(span.Baggage);
          Assert.Null(span.TraceStateString);
        });

        var factory = new ConnectionFactory { Uri = new Uri(rabbit!) };
        await using var connection = await factory.CreateConnectionAsync(timeout.Token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: timeout.Token);
        var dead = await channel.BasicGetAsync("media.image.dead", true, timeout.Token);
        Assert.NotNull(dead);
        var forwarded = MediaTraceContext.ReadHeaders(dead.BasicProperties.Headers);
        Assert.Equal(traceId, forwarded.TraceId);
        Assert.Equal(spans["publish_dead_letter"].SpanId, forwarded.SpanId);
        Assert.DoesNotContain("baggage", dead.BasicProperties.Headers!.Keys);
        Assert.DoesNotContain("tracestate", dead.BasicProperties.Headers.Keys);
      }
      finally
      {
        await worker.StopAsync(CancellationToken.None);
      }
    }
    finally
    {
      await db.Database.EnsureDeletedAsync(CancellationToken.None);
    }
  }

  private sealed class MemoryFiles : IFileStorage
  {
    private readonly ConcurrentDictionary<string, byte[]> data = new();

    public async Task SaveAsync(string key, Stream content, long maximumBytes, CancellationToken ct)
    {
      using var buffer = new MemoryStream();
      await content.CopyToAsync(buffer, ct);
      data[key] = buffer.ToArray();
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct)
      => Task.FromResult<Stream?>(data.TryGetValue(key, out var stored) ? new MemoryStream(stored) : null);

    public Task DeleteAsync(string key, CancellationToken ct)
    {
      data.TryRemove(key, out _);
      return Task.CompletedTask;
    }

    public Task CleanupTemporaryAsync(DateTimeOffset olderThan, CancellationToken ct) => Task.CompletedTask;
  }
}
