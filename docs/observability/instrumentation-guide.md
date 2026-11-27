# Instrumentation guide

Before coding, ask which slow or failed behavior an operator will need to distinguish and whether existing observability already answers it. Record the assessment in the change description. Do not start a parallel logging or monitoring stack.

1. Reuse automatic ASP.NET Core, `HttpClient`, Npgsql and runtime instrumentation. Use route templates, not raw paths or query strings.
2. Use `ILogger<T>` with a static template, structured fields and appropriate levels. At an unexpected-failure handling boundary use the shared exception recorder, then retain the caller-facing contract or rethrow. Do not log at every layer or log a business rejection as a system failure. Treat exception messages from dependencies as untrusted; keep full internal payloads and stack details out of responses.
3. Use `ActivitySource` and `Meter` from `Cozy.Application.Common.Diagnostics` for operationally useful work not covered by automatic instrumentation. Use seconds for duration histograms. Keep dimensions bounded: service, route template, fixed operation, finite outcome or fixed queue. No user/venue/media IDs, raw URLs, exception messages or request/trace IDs as metric labels.
4. Preserve W3C context across asynchronous boundaries. Follow the existing media outbox and RabbitMQ examples. Persist only validated `traceparent`; do not persist or forward baggage or arbitrary headers. A missing or malformed parent must not change processing behavior.
5. Test changed behavior: success and failure classification, telemetry fields, log/trace correlation, async propagation or privacy as relevant. Test that collector downtime does not affect service health or operations when modifying export or startup. Add/update dashboards, alerts and a runbook when an actionable threshold or process changes.

For example, measure image encoding and storage as distinct boundaries so a slow message trace can distinguish CPU work from I/O. Use a measured retry counter for transient failures; count terminal processing failures once and don't add logs on every polling cycle. See [AGENTS.md](../../AGENTS.md) for the engineering Definition of Done.
