namespace Cozy.Observability;

using System.Diagnostics;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

public static class ObservabilityHosting
{
  public static void AddCozyObservability(this IHostApplicationBuilder builder, string serviceName, Assembly serviceAssembly)
  {
    // Framework request/command messages may include raw URL paths, SQL and provider details.
    builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.None);
    builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogLevel.None);
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database", LogLevel.None);
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Query", LogLevel.None);
    builder.Logging.AddFilter("Microsoft.Extensions.Diagnostics.HealthChecks", LogLevel.None);
    builder.Logging.AddFilter("Npgsql", LogLevel.None);
    builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.None);
    // Kestrel logs rethrown, response-started application errors again via its root category.
    // Retain transport/connection subcategory diagnostics and critical server errors.
    builder.Logging.AddFilter(static (category, level) =>
      category != "Microsoft.AspNetCore.Server.Kestrel" || level >= LogLevel.Critical);

    if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
    {
      return;
    }

    var version = builder.Configuration["COZY_SERVICE_VERSION"] ??
      serviceAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
    var environment = builder.Environment.EnvironmentName;
    void ConfigureResource(ResourceBuilder resource) => resource
      .AddService(serviceName, serviceVersion: version)
      .AddAttributes([new KeyValuePair<string, object>("deployment.environment.name", environment)]);

    builder.Logging.AddFilter<OpenTelemetryLoggerProvider>(static (category, level) =>
      level >= LogLevel.Information && category?.StartsWith("Cozy.", StringComparison.Ordinal) == true);
    builder.Logging.AddOpenTelemetry(options =>
    {
      var resource = ResourceBuilder.CreateDefault();
      ConfigureResource(resource);
      options.SetResourceBuilder(resource);
      options.IncludeFormattedMessage = false;
      options.IncludeScopes = false;
      options.AddOtlpExporter();
    });

    var web = builder is WebApplicationBuilder;
    builder.Services.AddOpenTelemetry()
      .ConfigureResource(ConfigureResource)
      .WithTracing(tracing =>
      {
        if (web)
        {
          tracing.AddAspNetCoreInstrumentation(options =>
          {
            options.RecordException = false;
            options.Filter = context => !context.Request.Path.StartsWithSegments("/health");
            options.EnrichWithHttpResponse = (activity, response) =>
            {
              // Never use the raw request path as a display name, including for unmatched routes.
              var route = (response.HttpContext.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
              activity.DisplayName = route is null
                ? (activity.GetTagItem("http.request.method")?.ToString() ?? "HTTP")
                : $"{activity.GetTagItem("http.request.method")} {route}";
            };
          });
        }
        tracing.AddHttpClientInstrumentation(options => options.RecordException = false)
          .AddSource("Cozy.*", "Npgsql")
          .AddProcessor(new SafeSpanProcessor())
          .AddOtlpExporter();
      })
      .WithMetrics(metrics =>
      {
        if (web)
        {
          metrics.AddAspNetCoreInstrumentation();
        }
        metrics.AddHttpClientInstrumentation()
          .AddRuntimeInstrumentation()
          .AddMeter("Cozy.*", "Npgsql")
          // Npgsql defaults to a connection-string-derived pool name, including on operation
          // metrics. Keep only the finite dimensions shared by Cozy's single database.
          .AddView(static instrument => instrument.Meter.Name == "Npgsql" ? new MetricStreamConfiguration
          {
            TagKeys = ["db.client.connection.state", "db.client.connection.pending_requests"]
          } : null)
          .AddOtlpExporter();
      });
  }

  private sealed class SafeSpanProcessor : BaseProcessor<Activity>
  {
    private static readonly string[] SensitiveTags =
    [
      "url.full", "url.path", "url.query", "http.url", "http.target", "http.request.header.authorization",
      "db.statement", "db.query.text", "db.connection_string", "db.namespace", "db.user",
      "db.collection.name", "db.query.summary", "db.connection_string.pool_name", "db.client.connection.pool.name",
      "db.npgsql.data_source",
      "network.peer.address", "client.address", "user_agent.original"
    ];

    public override void OnEnd(Activity data)
    {
      foreach (var tag in SensitiveTags)
      {
        data.SetTag(tag, null);
      }

      if (data.Kind == ActivityKind.Server)
      {
        data.SetTag("server.address", null);
        data.SetTag("server.port", null);
      }

      if (data.Source.Name == "Npgsql")
      {
        data.DisplayName = "postgresql.query";
      }
      if (data.Status == ActivityStatusCode.Error && data.StatusDescription is not null)
      {
        data.SetStatus(ActivityStatusCode.Error);
      }
    }
  }
}
