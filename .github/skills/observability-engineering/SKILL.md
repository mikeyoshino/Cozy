---
name: observability-engineering
description: Use when implementing or reviewing any Cozy change, especially new API operations, queued work, retries, persistence, integrations, or operational configuration.
---

# Observability engineering

Before coding, identify the failure mode, the signal an operator needs, and how to prove that it works. If current signals suffice (or the change has no operational impact), record that decision rather than adding redundant telemetry.

| Boundary | Reuse or add |
|---|---|
| HTTP or PostgreSQL | Check the existing instrumentation first; use route templates, not raw URLs or SQL. |
| Worker, storage, or queue | Use the shared activity source and meter for meaningful work; forward W3C `traceparent` through any persisted envelope before publishing. |
| Unexpected failure | Record it once at the boundary that handles it. Use safe structured fields, correlate by trace ID, and return no internals to the caller. |
| Operational change | Evaluate a histogram/counter and a sustained alert only for actionable symptoms. Update the runbook and any affected dashboard. |

For example, a retry of an image job should stay in the job's trace. Measure attempts and time with bounded operation/outcome values; a malformed image is not a system failure, but a storage outage is. Never log the body, storage path, user/media ID, or arbitrary exception message. Test correlation, classification and whether cancellation is expected. A tight deadline does not justify logging payloads or relying on retries nobody can observe.

Use the [instrumentation guide](../../../docs/observability/instrumentation-guide.md) for APIs, examples, and privacy rules.
