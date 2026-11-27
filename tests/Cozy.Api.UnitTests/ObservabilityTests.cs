namespace Cozy.Api.UnitTests;

using System.Diagnostics;
using System.Net;
using Cozy.Api.Shared.Errors;
using Cozy.Application.Common.Behaviors;
using FluentValidation.Results;
using Cozy.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Xunit;

public sealed class ObservabilityTests
{
  [Fact]
  public async Task Unexpected_error_has_one_correlated_safe_log_and_span_event()
  {
    using var activity = new Activity("request").SetIdFormat(ActivityIdFormat.W3C).Start();
    var logger = new RecordingLogger();
    var handler = new CozyExceptionHandler(logger);
    using var body = new MemoryStream();
    var context = new DefaultHttpContext();
    context.Request.Path = "/private/secret-canary";
    context.Response.Body = body;

    await handler.TryHandleAsync(context, UnexpectedError(), TestContext.Current.CancellationToken);

    Assert.Equal((int)HttpStatusCode.InternalServerError, context.Response.StatusCode);
    Assert.DoesNotContain("secret-canary", System.Text.Encoding.UTF8.GetString(body.ToArray()), StringComparison.Ordinal);
    var log = Assert.Single(logger.Events);
    Assert.Equal(LogLevel.Error, log.Level);
    Assert.Equal(activity.TraceId, log.TraceId);
    Assert.Equal(activity.SpanId, log.SpanId);
    Assert.Contains(nameof(InvalidOperationException), log.Text, StringComparison.Ordinal);
    Assert.Contains(nameof(UnexpectedError), log.Text, StringComparison.Ordinal);
    Assert.DoesNotContain("secret-canary", log.Text, StringComparison.Ordinal);
    Assert.Equal(ActivityStatusCode.Error, activity.Status);
    var spanEvent = Assert.Single(activity.Events);
    Assert.Equal("exception", spanEvent.Name);
    Assert.Contains(spanEvent.Tags, p => p.Key == "exception.type" && Equals(p.Value, typeof(InvalidOperationException).FullName));
    Assert.DoesNotContain(spanEvent.Tags, p => p.Value?.ToString()?.Contains("secret-canary", StringComparison.Ordinal) == true);
  }

  [Fact]
  public async Task Business_validation_is_not_an_unexpected_failure()
  {
    using var activity = new Activity("request").Start();
    var logger = new RecordingLogger();
    var context = new DefaultHttpContext();
    var validation = new CozyValidationException([new ValidationFailure("Name", "Name is required.")]);

    await new CozyExceptionHandler(logger).TryHandleAsync(context, validation, TestContext.Current.CancellationToken);

    Assert.InRange(context.Response.StatusCode, 400, 499);
    Assert.Empty(logger.Events);
    Assert.Empty(activity.Events);
    Assert.NotEqual(ActivityStatusCode.Error, activity.Status);
  }

  [Fact]
  public async Task Liveness_ignores_dependency_failure_but_readiness_does_not()
  {
    var ct = TestContext.Current.CancellationToken;
    var builder = WebApplication.CreateBuilder();
    builder.WebHost.UseTestServer();
    builder.Services.AddHealthChecks().AddCheck("dependency", () => HealthCheckResult.Unhealthy(),
      tags: [CozyHealth.ReadinessTag]);
    await using var app = builder.Build();
    app.MapCozyHealth();
    await app.StartAsync(ct);
    using var client = app.GetTestClient();

    using var live = await client.GetAsync(new Uri("/health/live", UriKind.Relative), ct);
    using var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), ct);

    Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
  }

  [Fact]
  public async Task Missing_collector_does_not_fail_requests_or_health_checks()
  {
    var ct = TestContext.Current.CancellationToken;
    var builder = WebApplication.CreateBuilder();
    builder.WebHost.UseTestServer();
    builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1";
    builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf";
    builder.AddCozyObservability("cozy-test", typeof(ObservabilityTests).Assembly);
    builder.Services.AddHealthChecks();
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<CozyExceptionHandler>();
    builder.Services.AddExceptionHandler(options => options.SuppressDiagnosticsCallback = static _ => true);
    await using var app = builder.Build();
    app.UseExceptionHandler();
    app.MapCozyHealth();
    app.MapGet("/success", () => Results.Ok("ok"));
    app.MapGet("/failure", IResult () => throw UnexpectedError());
    await app.StartAsync(ct);
    using var client = app.GetTestClient();

    foreach (var path in new[] { "/success", "/health/live", "/health/ready" })
    {
      using var response = await client.GetAsync(new Uri(path, UriKind.Relative), ct);
      Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    using var failure = await client.GetAsync(new Uri("/failure", UriKind.Relative), ct);
    Assert.Equal(HttpStatusCode.InternalServerError, failure.StatusCode);
    Assert.DoesNotContain("secret-canary", await failure.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
  }

  private static InvalidOperationException UnexpectedError()
  {
    try { throw new InvalidOperationException("secret-canary"); }
    catch (InvalidOperationException error) { return error; }
  }

  private sealed class RecordingLogger : ILogger<CozyExceptionHandler>
  {
    public List<(LogLevel Level, string Text, ActivityTraceId? TraceId, ActivitySpanId? SpanId)> Events { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
      Func<TState, Exception?, string> formatter) =>
      Events.Add((logLevel, $"{formatter(state, exception)} {exception}", Activity.Current?.TraceId, Activity.Current?.SpanId));
  }
}
