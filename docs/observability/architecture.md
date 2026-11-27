# Observability architecture

```mermaid
flowchart LR
    Clients[Mobile and browser] --> HTTP[Customer API / Club API / Club Web]
    HTTP --> PG[(PostgreSQL and outbox)]
    PG --> Worker[Media worker]
    Worker <-->|traceparent header| Rabbit[RabbitMQ]
    Worker --> Storage[Local media volumes]
    HTTP --> External[External HTTP integrations]
    HTTP -->|OTLP HTTP| Collector[OpenTelemetry Collector]
    Worker -->|OTLP HTTP| Collector
    Collector -->|logs| Loki[(Loki)]
    Collector -->|traces| Tempo[(Tempo)]
    Collector -->|metrics| Prom[(Prometheus)]
    Prom --> Alertmanager[Alertmanager]
    Prom -->|scrape| Exporters[Node Exporter / cAdvisor / Redis Exporter]
    Prom -->|scrape| Rabbit
    Prom -->|probe| Blackbox[Blackbox Exporter]
    Blackbox -->|HTTP readiness| HTTP
    Grafana --> Prom
    Grafana --> Loki
    Grafana --> Tempo
```

## Signal ownership

- ASP.NET Core and `HttpClient` provide HTTP traces and metrics. Npgsql supplies PostgreSQL activities and pool/query metrics. Native .NET runtime instrumentation provides CPU time, working set, GC and ThreadPool measurements. Identify workloads by `cozy-api`, `cozy-club-api`, `cozy-club-web` and `cozy-media-worker`. Environment and release version are resource attributes; set `COZY_SERVICE_VERSION` if the deployed release label differs from the assembly's informational version.
- `Cozy.Business` covers useful operations the runtime cannot infer, including asynchronous work across the PostgreSQL outbox and RabbitMQ and local file/image processing. Business validation and intentional shutdown are not reported as unexpected faults. Existing retry budgets and acknowledgement semantics are not decided by telemetry.
- Redis currently has no application client. Redis Exporter supplies Redis availability and server-side command latency/counters, not per-request Redis spans. MinIO and Mailpit remain optional local utilities; image storage currently uses a shared filesystem. Mobile requests are visible on the server; devices and browser-side code do not export telemetry.
- HTTP liveness checks only that the process can respond. The APIs check PostgreSQL for readiness; Club Web probes Club API readiness. RabbitMQ is a critical dependency of the media worker, not a synchronous API dependency. Docker and Prometheus monitor broker availability, queue depth and worker signals separately. None of the workloads depends on Grafana or an exporter being available to serve traffic.

## Data safety and availability

The app and Collector both restrict exported fields. Never include request/response bodies, authorization headers, raw URLs, database statements or values, credentials or sensitive IDs. The exception log and span carry the exception type, a safe message and a method-only stack rather than the arbitrary provider message, argument values or source file paths. Logs use the active trace and span identifiers; the identifiers are not metric labels. The Collector and storage endpoints are not published to the host.

Export uses buffered, best-effort OTLP; a collector outage can drop telemetry rather than block business work. This Compose deployment is single-host. Persistent volumes survive restarts but are not high availability or disaster recovery. Loki/Tempo/Prometheus enforce retention; plan backups and check remaining disk space.
