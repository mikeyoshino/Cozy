namespace Cozy.Application.Common.Diagnostics;

using System.Diagnostics;
using System.Diagnostics.Metrics;

public static class CozyDiagnostics
{
  public const string SourceName = "Cozy.Business";
  public const string MeterName = "Cozy.Business";
  public const string Success = "success";
  public const string Error = "error";
  public const string Cancelled = "cancelled";
  public const string Skipped = "skipped";
  public const string InvalidImage = "invalid_image";
  public const string InvalidMessage = "invalid_message";
  public const string InvalidEvent = "invalid_event";
  public const string Unavailable = "unavailable";

  private const string WorkerJobLabel = "worker_job"; // Prometheus reserves job for the service.
  internal static readonly ActivitySource Source = new(SourceName);
  private static readonly Meter Meter = new(MeterName);
  private static readonly Histogram<double> WorkerDuration = Meter.CreateHistogram<double>("cozy.worker.duration", "s");
  private static readonly Counter<long> WorkerFailures = Meter.CreateCounter<long>("cozy.worker.failures");
  private static readonly Counter<long> WorkerRetries = Meter.CreateCounter<long>("cozy.worker.retries");
  private static readonly Histogram<double> MessageDuration = Meter.CreateHistogram<double>("cozy.messaging.process.duration", "s");
  private static readonly Counter<long> MessageOperations = Meter.CreateCounter<long>("cozy.messaging.operations");
  private static readonly Histogram<double> SocialDuration = Meter.CreateHistogram<double>("cozy.social.duration", "s");
  private static readonly Counter<long> SocialOperations = Meter.CreateCounter<long>("cozy.social.operations");
  private static readonly Gauge<long> SocialBacklog = Meter.CreateGauge<long>("cozy.social.backlog");
  private static readonly Gauge<double> SocialLag = Meter.CreateGauge<double>("cozy.social.outbox.lag", "s");

  public enum SocialOperation { ChatCommit, PartyAdmission, Fanout, ReceiptsFanout, Push }
  public static SocialObservation StartSocial(SocialOperation operation, CancellationToken ct = default) => new(operation, ct);
  public static void RecordSocialBacklog(string queue, long count, double lagSeconds = 0)
  {
    if (queue is not ("outbox" or "receipts" or "push" or "terminal")) throw new ArgumentException("Unknown social queue.");
    SocialBacklog.Record(count, new KeyValuePair<string, object?>("queue", queue));
    if (queue == "outbox") SocialLag.Record(Math.Max(0, lagSeconds));
  }

  public sealed class SocialObservation(SocialOperation operation, CancellationToken ct) : IDisposable
  {
    private readonly long start = Stopwatch.GetTimestamp();
    private readonly Activity? activity = Source.StartActivity($"social.{operation}");
    public string Outcome { get; set; } = Error;
    public void Dispose()
    {
      var outcome = ct.IsCancellationRequested ? Cancelled : Outcome is "saved" or "rejected" or "idempotent" or "accepted" or "expired" or "retry" or "unconfigured" or "suppressed" or "terminal" or Success or Cancelled ? Outcome : Error;
      TagList tags = new() { { "operation", operation.ToString() }, { "outcome", outcome } };
      SocialDuration.Record(Stopwatch.GetElapsedTime(start).TotalSeconds, tags);
      SocialOperations.Add(1, tags);
      SetOutcome(activity, outcome);
      activity?.Dispose();
    }
  }

  public static Observation StartWorker(string job) => new(Source.StartActivity(job), job: job);

  public static void WorkerFailure(string job, string outcome) =>
    WorkerFailures.Add(1, new(WorkerJobLabel, job), new("outcome", outcome));

  public static void WorkerRetry(string job, string outcome) =>
    WorkerRetries.Add(1, new(WorkerJobLabel, job), new("outcome", outcome));

  public static Activity? StartOperation(string operation) => Source.StartActivity(operation);

  public static string ExceptionOutcome(Exception exception, CancellationToken ct) =>
    exception is OperationCanceledException && ct.IsCancellationRequested ? Cancelled : Error;

  public static void SetOutcome(Activity? activity, string outcome)
  {
    activity?.SetTag("outcome", outcome);
    if (IsFailure(outcome))
    {
      activity?.SetStatus(ActivityStatusCode.Error);
    }
  }

  private static bool IsFailure(string outcome) => outcome is Error or InvalidImage or InvalidMessage or InvalidEvent or Unavailable;

  public sealed class Observation : IDisposable
  {
    private readonly long start = Stopwatch.GetTimestamp();
    private readonly string? job;
    private readonly string? operation;
    private readonly bool processMessage;

    internal Observation(Activity? activity, string? job = null, string? operation = null, bool processMessage = false)
    {
      Activity = activity;
      this.job = job;
      this.operation = operation;
      this.processMessage = processMessage;
    }

    public Activity? Activity { get; }
    public string Outcome { get; set; } = Success;

    public void Dispose()
    {
      SetOutcome(Activity, Outcome);
      var elapsed = Stopwatch.GetElapsedTime(start).TotalSeconds;
      if (job is not null)
      {
        TagList tags = new() { { WorkerJobLabel, job }, { "outcome", Outcome } };
        WorkerDuration.Record(elapsed, tags);
        if (IsFailure(Outcome))
        {
          WorkerFailures.Add(1, tags);
        }
      }
      if (operation is not null)
      {
        TagList tags = new() { { "operation", operation }, { "outcome", Outcome } };
        MessageOperations.Add(1, tags);
        if (processMessage)
        {
          MessageDuration.Record(elapsed, tags);
        }
      }
      Activity?.Dispose();
    }
  }
}
