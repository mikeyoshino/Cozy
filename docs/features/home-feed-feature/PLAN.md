> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](../mobile-native-migration/ARCHITECTURE.md).


# Implementation strategy

Status - Implemented and locally verified on 2026-11-25. Platform-only moderation follows the confirmed requirement.

## Architecture decisions

Keep `Cozy.Api` for customer endpoints, `Cozy.Application/Features/Feed` for orchestration, `Cozy.Domain/Features/Feed` for aggregate invariants, `Cozy.Contracts/Features/Feed` for requests/DTOs and `Cozy.Infrastructure/Features/Feed` for persistence. Add Media features to the same layers. Use repositories and unit of work; avoid services directly querying a new DbContext abstraction when existing repositories suffice.

Add a separate `Cozy.Workers.Media` .NET worker for CPU-bound image validation/variants. Reuse the actual application transaction infrastructure for outbox. Verify deployed RabbitMQ first; add durable broker configuration if absent. Reuse artist storage only after validating that its interface supports private staging, ownership, streaming, immutable keys and deletion. Do not couple Post domain to local disk or S3 URLs.

Use IFileStorage, upload-session service, image processor and URL resolver responsibilities from the supplied architecture. Local persistent volume is MVP. API/worker share writable storage; delivery mounts published content read-only or uses an authorized internal route. Never serve the complete processed tree when it includes unpublished media. Persist PostgreSQL and RabbitMQ data; test restoring database and files together.

Client compresses to maximum 1600 pixels on the longest edge, preserves aspect ratio, avoids upscaling and limits decoded pixels/height. Worker creates 320/720/1080 variants with EXIF/GPS stripped. Target file sizes are advisory. Publish only when all requested media is Ready. Use durable leases and deterministic versioned outputs to handle duplicate deliveries and crashes.

Mobile keeps a recoverable local draft/upload journal and uses optimistic cards keyed by client request ID, reconciled to server ID. Update collection items incrementally. Existing FeedViewModel, ICozyApi and realtime session patterns are reuse points; remove dependence on fixed sample identities. Reuse Radar/booking routes and current venue IDs.

Blazor back-office views reuse Cozy input/modal/table/pagination patterns, separate Razor/code-behind and localization. Platform moderation rechecks persisted UserRole.Admin, independently of Club membership. Existing Club permission bits are append-only. Preserve controller braces, readable formatting and DTO-owned mapping; run scoped dotnet format during implementation.

## Compatibility and rollout

Keep v1 feed consumers operational while introducing v2. Add nullable columns and side tables, backfill legacy status with visibility safeguards, deploy read compatibility, then migrate customer/store clients. Do not discard historical 4,000-character text or fabricate user likes from aggregate counts. Validate old media URLs and select an import policy. Roll back new API/worker enablement through feature flags while preserving new rows; destructive down-migrations are unsuitable after new writes.

## Risks and dependencies

Operational RabbitMQ monitoring, private delivery/cache invalidation, CPU/memory image limits, disk capacity, broker outage, worker duplication, abandoned upload cleanup, Unicode counting, profile handle uniqueness and moderator identity scope need resolution. Bookings and payments integrate through existing feature contracts. The customer photo gallery remains inline; search/modes open from the wordmark and feed navigation follows the mock. Back-office design needs separate visual acceptance because the supplied mock covers customer screens.

See dependency order and acceptance criteria in [TASKS](TASKS.md). Benchmark targets on representative devices and deploy with queue, disk, publish-latency and failure dashboards before production enablement.

## Implemented architecture decisions

The worker is `src/server/Cozy.Workers.Media`, registered in Cozy.sln. `IFileStorage` has a private local implementation; `Media:Root` must refer to the same persistent directory for API and worker. PostgreSQL unit-of-work and transaction locks coordinate media completion, attachment, retry, deletion and publication. All stream processing stays outside CPU-bound API request handlers.

RabbitMQ uses durable `media.events`, processing/dead-letter/result queues, persistent messages and publisher confirms. Outbox rows are marked published only after confirmed delivery. Consumer ACK follows persisted completion. Reconciliation recovers uploaded jobs, expired leases and pending post publication. Duplicate work uses deterministic versioned keys and guarded leases.

The initial social write path uses a conservative PostgreSQL transaction advisory lock shared by social mutations; per-post/media locks coordinate with the worker. This ensures consistent counts/idempotency but is a known throughput tradeoff. Profile/feed reads do not acquire that lock. Load-test and partition locks before high-volume deployment.

The API has a dedicated signed cursor protector using ASP.NET Data Protection. Persist the Data Protection key ring for multiple API instances/restarts requiring long-lived cursors. Feed paging applies authorization and filters before the database page boundary.

Admin sessions use a separate encrypted HttpOnly cookie and server-side access-token storage. Credentials are provisioned separately from venue membership. Blazor pages remain Razor + code-behind and use shared Cozy components and localization.

### Deployment and verification

See [RUNBOOK](RUNBOOK.md) for configuration and execution commands. Keep database migrations forward-only after live writes. Deploy API/migrations before worker/client. Back up PostgreSQL and the media volume together; do not expose staging through a static-file middleware. Database restores and production-size load tests require the deployment environment and are separate operational acceptance checks.

