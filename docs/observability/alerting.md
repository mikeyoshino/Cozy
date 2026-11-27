# Alerting

Prometheus evaluates versioned rules below `deploy/observability/prometheus`. The alerts cover failed readiness and missing telemetry; elevated 5xx and P95; database pool pressure; worker failures; RabbitMQ backlog and dead-letter growth; and high CPU, memory or disk utilization. The rule definitions hold the thresholds and hold times. Tune using actual traffic volumes, steady-state measurements and service objectives. Use a minimum request volume with ratio and latency thresholds so one request does not trigger a page.

Alertmanager groups related alerts and controls initial wait, group interval and repeat interval. The local receiver intentionally sends no notifications. To configure notifications, copy `deploy/observability/alertmanager/alertmanager.yml` into a protected deployment location, configure an internal webhook or SMTP relay, set `COZY_ALERTMANAGER_CONFIG_FILE` to that file and recreate Alertmanager. Keep authentication settings and receiver secrets external (use file-based credentials where the receiver supports them). Retain grouping and inhibition; prefer temporary silences for maintenance rather than disabling rules. Validate receiver routing with a test notification before relying on it.

For production, set `COZY_PUBLIC_PROBE_TARGETS_FILE` to a Prometheus file-SD YAML document containing your HTTPS endpoints. In-stack probes check dependency readiness and cannot independently detect loss of the Docker host. For host-outage notifications, run a separate self-hosted monitor from another failure domain.

```yaml
- targets: [https://cozy.example.org/health/live]
  labels:
    service: cozy-api
```

Validate Prometheus configuration and rules using the version pinned in Compose:

```powershell
docker compose -p cozy-observability -f compose.yaml -f compose.observability.yaml run --rm --no-deps --entrypoint /bin/promtool prometheus check config /etc/prometheus/prometheus.yml
```
