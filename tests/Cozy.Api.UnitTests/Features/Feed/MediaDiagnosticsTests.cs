namespace Cozy.Api.UnitTests.Features.Feed;

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using Cozy.Application.Common.Diagnostics;
using Cozy.Infrastructure.Persistence;
using Cozy.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class MediaDiagnosticsTests
{
  [Fact]
  public void OutboxAndRabbitHeadersKeepOneTraceThroughRequestAndResult()
  {
    using var listener = Listen();
    using var request = new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start();
    request.AddBaggage("email", "private@example.org");
    request.TraceStateString = "opaque=private";
    var pending = MediaTraceContext.CreateOutbox(Guid.NewGuid(), "ImageProcessingRequested");
    Assert.Equal(request.Id, pending.TraceParent);

    using var detached = MediaTraceContext.StartMessage("publish_request", ActivityKind.Producer,
      MediaTraceContext.Parse(pending.TraceParent));
    var requestHeaders = MediaTraceContext.Headers(detached.Context);
    Assert.Equal(request.SpanId, detached.Activity!.ParentSpanId);
    var remote = MediaTraceContext.ReadHeaders(requestHeaders);
    Assert.True(remote.IsRemote);
    Assert.Equal(request.TraceId, remote.TraceId);
    Assert.Single(requestHeaders!);
    Assert.Empty(detached.Activity.Baggage);
    Assert.Null(detached.Activity.TraceStateString);

    using var consume = MediaTraceContext.StartMessage("process_request", ActivityKind.Consumer, remote);
    Assert.Equal(detached.Activity.SpanId, consume.Activity!.ParentSpanId);
    var result = MediaTraceContext.CreateOutbox(Guid.NewGuid(), "ImageProcessingCompleted", consume.Context);
    using var publishResult = MediaTraceContext.StartMessage("publish_result", ActivityKind.Producer,
      MediaTraceContext.Parse(result.TraceParent));
    using var consumeResult = MediaTraceContext.StartMessage("process_result", ActivityKind.Consumer,
      MediaTraceContext.ReadHeaders(MediaTraceContext.Headers(publishResult.Context)));
    Assert.Equal(consume.Activity.SpanId, publishResult.Activity!.ParentSpanId);
    Assert.Equal(publishResult.Activity.SpanId, consumeResult.Activity!.ParentSpanId);
    Assert.Equal(request.TraceId, consumeResult.Activity.TraceId);
  }

  [Fact]
  public void LegacyOrMalformedTraceDataStartsAnIndependentConsumerTrace()
  {
    using var listener = Listen();
    using var unrelated = new Activity("unrelated").SetIdFormat(ActivityIdFormat.W3C).Start();
    foreach (var headers in new Dictionary<string, object?>?[]
    {
      null,
      new() { ["traceparent"] = 42 },
      new() { ["traceparent"] = Encoding.UTF8.GetBytes("private payload") },
      new() { ["traceparent"] = "00-00000000000000000000000000000000-0000000000000000-01" },
      new() { ["traceparent"] = "00-FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF-AAAAAAAAAAAAAAAA-01" }
    })
    {
      using var consumer = MediaTraceContext.StartMessage("process_request", ActivityKind.Consumer,
        MediaTraceContext.ReadHeaders(headers));
      Assert.NotEqual(unrelated.TraceId, consumer.Activity!.TraceId);
      Assert.Equal(default, consumer.Activity.ParentSpanId);
    }
    Assert.Same(unrelated, Activity.Current);
  }

  [Fact]
  public void UnsampledContextSurvivesPublishWithoutAnActivityListener()
  {
    const string traceParent = "00-11111111111111111111111111111111-2222222222222222-00";
    using var publish = MediaTraceContext.StartMessage("publish_result", ActivityKind.Producer,
      MediaTraceContext.Parse(traceParent));
    var remote = MediaTraceContext.ReadHeaders(MediaTraceContext.Headers(publish.Context));
    Assert.Equal(ActivityTraceId.CreateFromString("11111111111111111111111111111111"), remote.TraceId);
    Assert.Equal(ActivityTraceFlags.None, remote.TraceFlags);
  }

  [Fact]
  public void DetachedDeadLetterProducerIsAChildOfTheConsumer()
  {
    using var listener = Listen();
    using var consume = MediaTraceContext.StartMessage("process_request", ActivityKind.Consumer, default);
    using var dead = MediaTraceContext.StartMessage("publish_dead_letter", ActivityKind.Producer, consume.Context);
    Assert.Equal(consume.Activity!.SpanId, dead.Activity!.ParentSpanId);
    Assert.Equal(consume.Activity.TraceId, MediaTraceContext.ReadHeaders(MediaTraceContext.Headers(dead.Context)).TraceId);
  }

  [Fact]
  public void WorkerObservationStopsItsActivityAndRestoresTheParent()
  {
    using var listener = Listen();
    using var parent = new Activity("worker-parent").SetIdFormat(ActivityIdFormat.W3C).Start();
    using (var worker = CozyDiagnostics.StartWorker("test_job"))
    {
      Assert.NotNull(worker.Activity);
      Assert.Same(worker.Activity, Activity.Current);
    }

    Assert.Same(parent, Activity.Current);
  }

  [Fact]
  public void WorkerMetricsSeparateCancellationAndFailureWithoutUnboundedLabels()
  {
    using var listener = new MeterListener();
    var observations = new List<(string Name, string? Unit, KeyValuePair<string, object?>[] Tags)>();
    listener.InstrumentPublished = (instrument, meterListener) =>
    {
      if (instrument.Meter.Name == CozyDiagnostics.MeterName)
      {
        meterListener.EnableMeasurementEvents(instrument);
      }
    };
    void Observe<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
      foreach (var tag in tags)
      {
        if (tag is { Value: "test_job" })
        {
          observations.Add((instrument.Name, instrument.Unit, tags.ToArray()));
          break;
        }
      }
    }
    listener.SetMeasurementEventCallback<double>(Observe);
    listener.SetMeasurementEventCallback<long>(Observe);
    listener.Start();
    using (var worker = CozyDiagnostics.StartWorker("test_job"))
    {
      worker.Outcome = CozyDiagnostics.Cancelled;
    }
    using (var worker = CozyDiagnostics.StartWorker("test_job"))
    {
      worker.Outcome = CozyDiagnostics.Error;
      CozyDiagnostics.WorkerRetry("test_job", CozyDiagnostics.Error);
    }
    Assert.Equal(4, observations.Count);
    Assert.All(observations, item => Assert.Equal(["worker_job", "outcome"], item.Tags.Select(tag => tag.Key)));
    Assert.Single(observations, item => item.Name == "cozy.worker.failures");
    Assert.Single(observations, item => item.Name == "cozy.worker.retries");
    Assert.All(observations.Where(item => item.Name == "cozy.worker.duration"), item => Assert.Equal("s", item.Unit));
  }

  [Fact]
  public void MigrationAddsOptionalTraceParentAndMatchesThePostgresModel()
  {
    var options = new DbContextOptionsBuilder<CozyDbContext>().UseNpgsql().Options;
    using var database = new CozyDbContext(options);
    var script = database.GetService<IMigrator>().GenerateScript(
      "20261125105119_AddNativePromptPayBooking", "20261126000000_AddMediaOutboxTraceParent");
    Assert.Contains("ALTER TABLE feed_media_outbox ADD trace_parent character varying(55);", script);
    Assert.False(database.Database.HasPendingModelChanges());
  }

  [Fact]
  public void ExceptionRenderingOnlyUsesSafeMessageAndMethodNames()
  {
    var error = CatchSensitiveError();
    using var activity = new Activity("media").Start();
    ExceptionTelemetry.Record(NullLogger.Instance, error, "media_image");
    var tags = Assert.Single(activity.Events).Tags.ToDictionary(tag => tag.Key, tag => tag.Value);
    Assert.Equal(typeof(IOException).FullName, tags["exception.type"]);
    Assert.DoesNotContain("private", Assert.IsType<string>(tags["exception.message"]), StringComparison.OrdinalIgnoreCase);
    var stack = Assert.IsType<string>(tags["exception.stacktrace"]);
    Assert.Contains(nameof(CatchSensitiveError), stack);
    Assert.DoesNotContain('\\', stack);
  }

  private static Exception CatchSensitiveError()
  {
    try
    {
      throw new IOException(@"C:\private\customer.png;Host=private;Password=private");
    }
    catch (IOException error)
    {
      return error;
    }
  }

  private static ActivityListener Listen()
  {
    var listener = new ActivityListener
    {
      ShouldListenTo = source => source.Name == CozyDiagnostics.SourceName,
      Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
    };
    ActivitySource.AddActivityListener(listener);
    return listener;
  }
}
