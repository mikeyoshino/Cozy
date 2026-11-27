# Cozy observability

The customer API, Club API, Club Web and media worker export logs, metrics and traces to the self-hosted stack. No external monitoring account is needed. The default `compose.yaml` and host development workflow are unchanged.

## Local Compose

Use Docker Compose v2 with support for `!reset`/`!override`. Run from the repository root:

```powershell
docker compose -p cozy-observability -f compose.yaml -f compose.observability.yaml up -d --build
```

| Service | Default host address |
|---|---|
| Grafana | <http://127.0.0.1:13000> |
| Customer API | <http://127.0.0.1:18080/health/ready> |
| Club API | <http://127.0.0.1:18081/health/ready> |
| Club Web | <http://127.0.0.1:18082/health/ready> |

Sign in to Grafana as `admin` with `COZY_GRAFANA_PASSWORD` (default `cozy-local-grafana`, local only). Set it before first startup to override the default. Changing the environment variable does not reset an existing Grafana database password. Set `COZY_GRAFANA_PORT`, `COZY_CUSTOMER_API_PORT`, `COZY_CLUB_API_PORT` or `COZY_CLUB_WEB_PORT` for a parallel stack. Use a distinct Compose project name so volumes and networks are isolated.

The customer API applies migrations and seeds demo data in Development. Check readiness and call <http://127.0.0.1:18080/api/v1/genres> to create request telemetry; metrics can take up to a minute to appear. In Grafana, open **Dashboards** and select **Cozy**, or use **Explore** with `Prometheus`, `Loki` or `Tempo`. See the [runbook](runbook.md) for diagnostic queries.

```powershell
docker compose -p cozy-observability -f compose.yaml -f compose.observability.yaml down
```

`down` retains volumes. Use `down --volumes` only if you intend to delete that project's application and telemetry data.

## Production single-host deployment

Before deploying, prepare a protected environment file (do not track it) and the password/configuration files referenced by `compose.observability.prod.yaml`. Use distinct permanent secrets for PostgreSQL, the app database connection and PostgreSQL migration role, JWT, RabbitMQ and Grafana. Apply EF migrations explicitly using the migration role before starting app hosts. Configure an HTTPS ingress for the application; production publishes no application, dependency or telemetry backend ports to the host. Grafana remains on loopback; reach it through an authenticated HTTPS proxy or SSH port forwarding. See [alerting](alerting.md) for the probe targets and receiver files required in production.

```powershell
docker compose --env-file .env.production -p cozy-prod -f compose.yaml -f compose.observability.yaml -f compose.observability.prod.yaml config --quiet
docker compose --env-file .env.production -p cozy-prod -f compose.yaml -f compose.observability.yaml -f compose.observability.prod.yaml up -d --build
```

Use a Linux host for production host and cgroup metrics. Docker Desktop sees the Linux VM, not the Windows/macOS host; container statistics depend on the VM's mount/cgroup access. Plan backups, access controls and disk capacity before enabling production traffic.
