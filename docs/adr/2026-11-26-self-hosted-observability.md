# ADR: Self-hosted observability via OTLP

**Status:** Accepted

**Date:** 2026-11-26

Cozy runs separate ASP.NET Core hosts and asynchronous media and notification workflows. Logs alone do not pinpoint failures or explain latency across those processes. The default host development workflow also needs to remain usable without monitoring infrastructure.

Use OpenTelemetry at host boundaries and BCL diagnostics primitives for meaningful business operations. Send OTLP to the Collector and store logs, traces and metrics in Loki, Tempo and Prometheus respectively; provision Grafana and alerts from version control. Reuse the centralized exception handler and existing media outbox. Starting from the default Compose file, apply optional development and production overlays. Use explicit privacy controls and dependency readiness; never require telemetry for liveness, readiness or business operations.

Direct application-to-backend exports were rejected because they couple app configuration to specific stores and lose a central privacy boundary. Requiring all local development to use containers was rejected to preserve the existing debugging workflow. The Compose deployment trades multi-host redundancy for simpler self-hosting; use Linux and provision independent monitoring/backups for production.

See the [architecture and diagram](../observability/architecture.md) and [engineering policy](../../AGENTS.md).
