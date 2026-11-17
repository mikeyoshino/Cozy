namespace Cozy.Application.Common.Behaviors;

using System.Diagnostics;

/// <summary>Logs one line per request with its duration; keeps handlers free of logging noise.</summary>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
  : IPipelineBehavior<TRequest, TResponse>
  where TRequest : notnull
{
  public async Task<TResponse> Handle(
    TRequest request,
    RequestHandlerDelegate<TResponse> next,
    CancellationToken cancellationToken)
  {
    var requestName = typeof(TRequest).Name;
    var startedAt = Stopwatch.GetTimestamp();

    logger.LogInformation("Handling {RequestName}", requestName);

    try
    {
      var response = await next();
      logger.LogInformation(
        "Handled {RequestName} in {ElapsedMilliseconds} ms",
        requestName,
        Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds);
      return response;
    }
    catch (Exception exception)
    {
      logger.LogError(exception, "Failed {RequestName}", requestName);
      throw;
    }
  }
}
