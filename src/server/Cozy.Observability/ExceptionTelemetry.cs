namespace Cozy.Observability;

using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

public static class ExceptionTelemetry
{
  private sealed class RequestFailures;
  private static readonly object Recorded = new();

  public static void RecordRequest(HttpContext context, ILogger logger, Exception error)
  {
    if (!context.Items.TryAdd(Recorded, true))
    {
      return;
    }

    Record(logger, error, "http.request");
  }

  public static void Record(ILogger logger, Exception error, string operation, LogLevel level = LogLevel.Error)
  {
    var type = error.GetType().FullName ?? error.GetType().Name;
    // Exception.Message can contain database values, paths, URLs or malicious user input.
    const string message = "An unexpected system failure occurred.";
    var stack = new StackTrace(error, false).ToString();
    Activity.Current?.SetStatus(ActivityStatusCode.Error).AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
    {
      ["exception.type"] = type,
      ["exception.message"] = message,
      ["exception.stacktrace"] = stack,
      ["cozy.safe_exception"] = true
    }));
    logger.Log(level, new EventId(7001, "UnexpectedFailure"),
      "Unexpected failure in {operation}: {exception.type}: {exception.message}{stack.separator}{exception.stacktrace} ({failure.kind})",
      operation, type, message, Environment.NewLine, stack, "unexpected");
  }

  public static void UseCozyRequestFailureTelemetry(this WebApplication app, bool onlyAfterResponseStarted)
  {
    var logger = app.Services.GetRequiredService<ILogger<RequestFailures>>();
    app.Use(async (context, next) =>
    {
      try
      {
        await next(context);
      }
      catch (Exception error) when ((!onlyAfterResponseStarted || context.Response.HasStarted) &&
        !(context.RequestAborted.IsCancellationRequested && error is OperationCanceledException or IOException))
      {
        RecordRequest(context, logger, error);
        throw;
      }
    });
  }
}
