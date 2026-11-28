# Observability runbook

## Investigate an exception

1. Open **Exception Monitoring**, narrow the time range and select the affected service. In Loki Explore use `{service_name="cozy-api"} | failure_kind="unexpected"` if starting from scratch.
2. Open the log row and follow its `trace_id` link to Tempo. It contains the timestamp, deployment/service identity, exception type, safe message and method stack. Check the HTTP route, database and downstream spans for the failure point. Do not copy sensitive diagnostics into incident discussions.
3. A trace may be unavailable because of sampling, retention or an exporter outage. Search Loki for the ID and check the service console for a local copy. Correlation is by trace and span ID, not user ID.

## Investigate a slow request or stagnant queue

- Start with **API Performance**; compare P50, P95 and P99 with request rate so a low-volume route is not mistaken for a regression. In Tempo Explore search by service, route template and minimum duration, then expand the longest child spans.
- Check **Database Performance** for query and pool time. Inspect query plans with a database operator; queries and bind values are intentionally absent from telemetry.
- Check **RabbitMQ Monitoring** and **Background Worker Monitoring**. Look at ready versus unacknowledged messages, consumer activity, failures and retries. Inspect a correlated worker trace for time in storage or image processing. Do not replay a dead-letter message without following [the feed recovery runbook](../features/home-feed-feature/RUNBOOK.md).

## Missing telemetry or unavailable service

- Query `/health/live` and `/health/ready`. Liveness can pass while a dependency check fails. For the APIs check database credentials, DNS and schema; for Club Web check its Club API address and readiness. For the media worker check the broker, queue and worker runtime signals.
- Check `docker compose … ps` and logs for the services in the affected project. Check the Grafana data source connection and Prometheus `up`/`probe_success`. Verify the application's `OTEL_EXPORTER_OTLP_ENDPOINT` and `OTEL_EXPORTER_OTLP_PROTOCOL`. The internal address is `http://otel-collector:4318` with `http/protobuf`.
- Inspect Collector exporter failures, memory limiter drops and queue pressure; check time ranges, exporter intervals, retention, disk space and Grafana provisioning. Verify an ordinary application request before and during a Collector outage; loss of telemetry is expected, loss of core request handling is not.

See the [quick start](overview.md) and [alerting guide](alerting.md) for deployed addresses and notification configuration.

## Social durability and private media

- Open **Social Durability**. Queue values describe shared PostgreSQL state, so use
  `max` across replicas rather than summing duplicate gauges. Check sustained lag,
  finite push outcomes and terminal work alongside automatic HTTP/Npgsql traces.
- Outbox claims use `SKIP LOCKED`, bounded leases/checkpoints and at-least-once
  fanout. Network sends are outside transactions. Receipt changes are tagged by a
  separate room dispatch lease; never update that lease in each MarkRead request.
  New changes after a tagged claim must remain pending.
- Restore Redis/backplane or provider connectivity before replaying terminal work.
  Replaying can duplicate generic notifications; it must not mutate read cursors,
  invent delivery, discard pending work or bypass current grants.
- `/api/v1/push/capability` distinguishes external FCM/APNs configuration. Inspect
  only finite failure codes, not tokens or payloads. Rotate provider secrets outside
  the repository. Missing credentials and live iOS/FCM delivery remain operational
  gates, not development success substitutes.
- Use `deploy/social/compose.production.yaml` as a separate deployment project:
  supply external DB/Redis/broker credentials, matching JWT/application identity,
  durable shared media/keyring mounts and a real HTTPS hostname. Apply generated
  EF migrations before starting replicas; never use the shared developer database.
  Protect the keyring volume as a secret; all replicas must share identical keys.
- Image processing still uses the existing RabbitMQ/Skia worker and durable media
  root. Attached chat/profile photos must not be purged by orphan TTL. Legacy Feed
  routes must reject chat-purpose assets before an owner/admin shortcut.
- Telemetry/exporter failure must not block HTTP availability. Provider acceptance,
  invalidations, read receipts and pending drafts are distinct states. No dashboard
  is a production capacity or end-device push-delivery qualification.

## Capacity qualification

The isolated harness is `tests\Cozy.Social.Capacity`. It refuses traffic without
both `--isolated` and `COZY_SOCIAL_ISOLATED_TEST=1`. The Windows `--broker`
mode creates execution-owned dependencies, two API runtime copies, a shared
keyring/media root and a pinned local TLS proxy. It must not target the ordinary
developer or production database.

Record a ten-minute warmup and one-hour healthy window at 10,000 distinct online
participants. The distributed target is 200 accepted text messages/second,
p95 saved acknowledgement at most 500 ms and recipient application at most
1 second. The hot-party target is one approved 10,000-member Party at 5
messages/second and recipient p95 at most 2 seconds. Qualify node-loss/Redis
recovery separately, with every acknowledged message audited in durable history.
Image upload, processing and authorized download have their own measurements.

`--smoke` never qualifies those targets. Inspect `result.json` and its failed
gates, all eligible-recipient samples, minute windows, resource reports and
recovery audit. Do not substitute requested rate, peak connections, provider
acceptance or missing percentile samples for actual sustained results. Record
whether the load generator and API replicas shared a host.

The recorded 2026-11-28 attempt did **not** qualify capacity: all 10,000
connections were attempted, but only 3,567 were online at the startup gate.
The healthy workload never started, so its message-rate and latency targets
remain unmeasured. The cause is not established; available resource samples
do not prove memory exhaustion. Hot-party qualification was not completed.
The evidence summary is the ignored runtime artifact
`artifacts\capacity-qualification-20261128\qualification-summary.json`.
