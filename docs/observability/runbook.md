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
