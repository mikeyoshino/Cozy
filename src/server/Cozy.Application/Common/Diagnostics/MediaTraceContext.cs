namespace Cozy.Application.Common.Diagnostics;

using System.Diagnostics;
using System.Text;
using Cozy.Domain.Features.Media;

public static class MediaTraceContext
{
  private const string Header = "traceparent";
  public const int TraceParentLength = 55;

  public static string? FormatCurrent() =>
    Format(Activity.Current is { IdFormat: ActivityIdFormat.W3C } current ? current.Context : default);

  public static MediaOutboxMessage CreateOutbox(Guid mediaId, string eventType, ActivityContext? parent = null)
    => new()
    {
      MediaId = mediaId,
      EventType = eventType,
      TraceParent = Format(parent ?? (Activity.Current is { IdFormat: ActivityIdFormat.W3C } current ? current.Context : default))
    };

  public static ActivityContext Parse(string? value, bool remote = false)
  {
    if (value is not { Length: TraceParentLength } || !value.StartsWith("00-", StringComparison.Ordinal) ||
        value[35] != '-' || value[52] != '-' ||
        value.AsSpan(3, 32).IndexOfAnyExcept("0123456789abcdef") >= 0 ||
        value.AsSpan(36, 16).IndexOfAnyExcept("0123456789abcdef") >= 0 ||
        value.AsSpan(53, 2).IndexOfAnyExcept("0123456789abcdef") >= 0 ||
        !ActivityContext.TryParse(value, traceState: null, isRemote: remote, out var context) ||
        context.TraceId == default || context.SpanId == default)
    {
      return default;
    }
    return context;
  }

  public static ActivityContext ReadHeaders(IDictionary<string, object?>? headers)
    => headers is not null && headers.TryGetValue(Header, out var value)
      ? Parse(value switch
      {
        byte[] bytes when bytes.Length == TraceParentLength => Encoding.UTF8.GetString(bytes),
        string text => text,
        _ => null
      }, remote: true)
      : default;

  public static Dictionary<string, object?>? Headers(ActivityContext context)
    => Format(context) is { } value
      ? new() { [Header] = Encoding.ASCII.GetBytes(value) }
      : null;

  private static string? Format(ActivityContext context)
    => context.TraceId == default || context.SpanId == default
      ? null
      // W3C defines the sampled (0x01) and random trace ID (0x02) flags.
      : $"00-{context.TraceId}-{context.SpanId}-{(byte)context.TraceFlags & 0x03:x2}";

  public static MessageObservation StartMessage(string operation, ActivityKind kind, ActivityContext parent)
    => new(operation, kind, parent);

  public sealed class MessageObservation : IDisposable
  {
    private readonly Activity? previous = Activity.Current;
    private readonly CozyDiagnostics.Observation observation;

    internal MessageObservation(string operation, ActivityKind kind, ActivityContext parent)
    {
      // Do not accidentally inherit baggage or bind an uncorrelated delivery to another trace.
      Activity.Current = null;
      try
      {
        var cleanParent = new ActivityContext(parent.TraceId, parent.SpanId, parent.TraceFlags, isRemote: parent.IsRemote);
        Activity = CozyDiagnostics.Source.StartActivity(operation, kind, cleanParent);
        Context = Activity?.Context ?? cleanParent;
        observation = new(Activity, operation: operation, processMessage: kind == ActivityKind.Consumer);
      }
      catch
      {
        Activity.Current = previous;
        throw;
      }
    }

    public Activity? Activity { get; }
    public ActivityContext Context { get; }
    public string Outcome { get => observation.Outcome; set => observation.Outcome = value; }

    public void Dispose()
    {
      try
      {
        observation.Dispose();
      }
      finally
      {
        Activity.Current = previous;
      }
    }
  }
}
