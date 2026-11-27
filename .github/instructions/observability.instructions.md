---
applyTo: "src/**,tests/**,deploy/**,compose*.yaml,.github/workflows/**"
---

# Coding and review: observability

Check that the change follows the observability Definition of Done in [AGENTS.md](../../AGENTS.md). In review, look for duplicate logging, secrets in exception text or identifiers/URLs in telemetry, lost trace context across retries and queues, unbounded metric labels, and availability coupled to the telemetry stack. Ask for a relevant assertion or smoke check for changed operational behavior, and for dashboard/rule/runbook updates when needed. Prefer existing framework signals to redundant custom ones. See the [instrumentation guide](../../docs/observability/instrumentation-guide.md).
