# Cozy repository instructions

Follow the [architecture overview](docs/00-architecture-overview.md), [naming conventions](docs/01-naming-conventions.md), and [feature guide](docs/02-adding-a-feature.md). Preserve the feature-sliced structure and existing API envelopes.

## Observability is part of the Definition of Done

Before coding, assess how the change can fail, slow down, or lose work, and which signal would let an operator diagnose it. Use [observability-engineering](.github/skills/observability-engineering/SKILL.md) and [the instrumentation guide](docs/observability/instrumentation-guide.md). Reuse Cozy's OpenTelemetry setup and existing signals. Document why no additional signal is needed if the existing signals suffice; don't instrument every method.

- Use structured `ILogger` at useful levels and report an unexpected exception once at the handling boundary. Preserve the client-facing error contract. Do not treat business validation or intentional shutdown cancellation as unexpected failures.
- Preserve W3C trace context across service calls, background jobs and queue/outbox boundaries. Add a span or measurement only when automatic instrumentation leaves a meaningful gap.
- Assess metric and alert changes and keep metric labels bounded. Never emit secrets, credentials, OTPs, sensitive personal data, raw payloads, raw SQL values, or identifiers as metric labels. Treat arbitrary exception messages and URLs as untrusted.
- Add relevant tests (including privacy, correlation, cancellation, or telemetry-outage behavior when affected). Update dashboards, rules, and runbooks when operational behavior changes. Report which checks ran and which could not run.
