#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/../.."

# config-only never changes Docker state.
if [[ ${1:-} == --config-only ]]; then
  COZY_POSTGRES_PASSWORD_FILE= COZY_CONNECTION_STRING= COZY_JWT_KEY= \
    COZY_JWT_ISSUER= COZY_JWT_AUDIENCE= COZY_RABBITMQ_PASSWORD= COZY_MEDIA_RABBITMQ_URI= \
    COZY_GRAFANA_PASSWORD_FILE= COZY_ALERTMANAGER_CONFIG_FILE= COZY_PUBLIC_PROBE_TARGETS_FILE= \
    docker compose -p cozy-observability-config -f compose.yaml -f compose.observability.yaml \
      -f compose.observability.prod.yaml config --quiet 2>/dev/null && {
        echo 'Production config accepted missing secrets' >&2
        exit 1
      }

  validate_config() {
    python3 -c '
import json, sys
services = json.load(sys.stdin)["services"]
apps = {"customer-api", "club-api", "club-web", "media-worker"}
assert apps <= services.keys()
assert all("container_name" not in service for service in services.values())
for name, service in services.items():
    exposed = name in {"customer-api", "club-api", "club-web", "grafana"}
    ports = service.get("ports", [])
    assert bool(ports) == (exposed and (sys.argv[1] == "local" or name == "grafana")), name
    assert all(port.get("host_ip") == "127.0.0.1" for port in ports), name
    if name in apps:
        assert service["environment"]["OTEL_EXPORTER_OTLP_ENDPOINT"] == "http://otel-collector:4318"
        assert service["environment"]["OTEL_EXPORTER_OTLP_PROTOCOL"] == "http/protobuf"
        assert "otel-collector" not in service.get("depends_on", {}), name
        if sys.argv[1] == "production":
            assert "Development" not in service["environment"].values(), name
if sys.argv[1] == "production":
    assert "GF_SECURITY_ADMIN_PASSWORD" not in services["grafana"]["environment"]
' "$1"
  }
  docker compose -p cozy-observability-config -f compose.yaml -f compose.observability.yaml \
    config --format json | validate_config local
  COZY_POSTGRES_PASSWORD_FILE=compose.yaml COZY_CONNECTION_STRING=ci-only COZY_JWT_KEY=ci-only \
    COZY_JWT_ISSUER=ci-only COZY_JWT_AUDIENCE=ci-only \
    COZY_RABBITMQ_PASSWORD=ci-only COZY_MEDIA_RABBITMQ_URI=ci-only \
    COZY_GRAFANA_PASSWORD_FILE=compose.yaml \
    COZY_ALERTMANAGER_CONFIG_FILE=./deploy/observability/alertmanager/alertmanager.yml \
    COZY_PUBLIC_PROBE_TARGETS_FILE=./deploy/observability/blackbox/public-targets.yml \
    docker compose -p cozy-observability-config -f compose.yaml -f compose.observability.yaml \
      -f compose.observability.prod.yaml config --format json | validate_config production
  echo 'Local and production Compose isolation checks passed'
  exit 0
fi

export COZY_GRAFANA_PORT="${COZY_GRAFANA_PORT:-13000}"
export COZY_CUSTOMER_API_PORT="${COZY_CUSTOMER_API_PORT:-18080}"
export COZY_CLUB_API_PORT="${COZY_CLUB_API_PORT:-18081}"
export COZY_CLUB_WEB_PORT="${COZY_CLUB_WEB_PORT:-18082}"
# Enable the existing safe handler timing log only for this project.
export COZY_REQUEST_LOG_LEVEL=Debug
project="cozy-observability-smoke-$(python3 -c 'from uuid import uuid4; print(uuid4().hex[:12])')"
compose=(docker compose -p "$project" -f compose.yaml -f compose.observability.yaml)
grafana="http://127.0.0.1:${COZY_GRAFANA_PORT}"
customer="http://127.0.0.1:${COZY_CUSTOMER_API_PORT}"

cleanup() {
  status=$?
  if (( status != 0 )); then
    "${compose[@]}" ps -a >&2 || true
    "${compose[@]}" logs --no-color --tail=80 >&2 || true
  fi
  "${compose[@]}" down -v --remove-orphans >&2 || true
}
trap cleanup EXIT

http() { curl --fail --silent --show-error --max-time 10 "$@"; }
backend() {
  docker run --rm --network "${project}_telemetry" curlimages/curl:8.14.1 \
    --fail --silent --show-error --max-time 10 "$@"
}
await() {
  local description=$1
  shift
  local deadline=$((SECONDS + 180))
  until "$@" >/dev/null 2>&1; do
    if (( SECONDS >= deadline )); then
      echo "Timed out: $description" >&2
      return 1
    fi
    sleep 3
  done
  echo "OK: $description"
}

"${compose[@]}" up -d --build

for base in "$customer" "http://127.0.0.1:${COZY_CLUB_API_PORT}" "http://127.0.0.1:${COZY_CLUB_WEB_PORT}"; do
  await "$base liveness" http "$base/health/live"
  await "$base readiness" http "$base/health/ready"
done
await 'Grafana health' http "$grafana/api/health"
http -u "admin:${COZY_GRAFANA_PASSWORD:-cozy-local-grafana}" "$grafana/api/datasources" |
  python3 -c 'import json, sys; assert {"prometheus", "loki", "tempo"} <= {x["uid"] for x in json.load(sys.stdin)}'
[[ $("${compose[@]}" ps --status running -q media-worker) ]]

trace_id="$(python3 -c 'from uuid import uuid4; print(uuid4().hex)')"
canary="cozy-smoke-private-${trace_id}"
genres_json() {
  python3 -c 'import json, sys; response = json.load(sys.stdin); assert response["success"] and isinstance(response["data"]["genres"], list)'
}
http -H "traceparent: 00-${trace_id}-0123456789abcdef-01" \
  -H "X-Cozy-Smoke-Canary: ${canary}-header" \
  --get --data-urlencode "cozy_smoke=${canary}-query" "$customer/api/v1/genres" |
  genres_json

samples() {
  backend --get --data-urlencode "query=$1" 'http://prometheus:9090/api/v1/query' |
    python3 -c '
import json, sys
r = json.load(sys.stdin)
assert r["status"] == "success" and r["data"]["result"]
assert all(float(sample["value"][1]) > 0 for sample in r["data"]["result"])
'
}
await 'customer RED request metric' samples \
  'sum(http_server_request_duration_seconds_count{service_name="cozy-api",http_route=~"/?api/v1/genres",http_response_status_code="200"})'
await 'three successful blackbox health probes' samples 'count(probe_success{job="blackbox-http"} == 1) == 3'
for job in node-exporter cadvisor redis rabbitmq rabbitmq-detailed alertmanager; do
  await "$job is scraped by Prometheus" samples "up{job=\"$job\"}"
done
await 'Redis exporter reaches Redis' samples 'redis_up{job="redis"}'

trace_response() {
  backend "http://tempo:3200/api/traces/$trace_id"
}
has_trace() {
  trace_response | python3 -c '
import json, sys
def server(value):
    if isinstance(value, dict):
        return value.get("kind") in ("SPAN_KIND_SERVER", 2) or any(map(server, value.values()))
    return isinstance(value, list) and any(map(server, value))
assert server(json.load(sys.stdin))
'
}
log_response() {
  backend --get \
    --data-urlencode "query={service_name=\"cozy-api\"} | trace_id = \"$trace_id\"" \
    --data-urlencode 'limit=100' 'http://loki:3100/loki/api/v1/query_range'
}
has_logs() {
  log_response | python3 -c '
import json, sys
r = json.load(sys.stdin)
assert r["status"] == "success" and any(stream["values"] for stream in r["data"]["result"])
'
}
await 'Tempo records the request trace' has_trace
await 'Loki records a trace-correlated request log' has_logs
not_leaked() {
  python3 -c 'import sys; sys.exit(sys.argv[1] in sys.stdin.read())' "$canary"
}
trace_response | not_leaked || { echo 'Sensitive canary was exported to Tempo' >&2; exit 1; }
# Search all customer stream lines/metadata too, not just trace-correlated logs.
backend --get --data-urlencode 'query={service_name="cozy-api"}' \
  --data-urlencode 'limit=5000' 'http://loki:3100/loki/api/v1/query_range' |
  not_leaked || { echo 'Sensitive canary was exported to Loki' >&2; exit 1; }

# This database belongs to the randomly named disposable smoke project. Rename
# one table temporarily to exercise the real API exception handler.
trace_id="$(python3 -c 'from uuid import uuid4; print(uuid4().hex)')"
sql() {
  "${compose[@]}" exec -T postgres psql -v ON_ERROR_STOP=1 -U cozy -d cozy -c "$1"
}
sql 'ALTER TABLE genres RENAME TO cozy_smoke_genres'
failure=$(curl --silent --show-error --max-time 30 --write-out $'\n%{http_code}' \
  -H "traceparent: 00-${trace_id}-0123456789abcdef-01" "$customer/api/v1/genres")
sql 'ALTER TABLE cozy_smoke_genres RENAME TO genres'
[[ ${failure##*$'\n'} == 500 ]]
printf '%s' "$failure" | python3 -c '
import json, sys
body = sys.stdin.read().rsplit("\n", 1)[0]
assert json.loads(body)["success"] is False
assert "PostgresException" not in body and "cozy_smoke_genres" not in body
'
has_exception_trace() {
  trace_response | python3 -c '
import json, sys
def objects(value):
    if isinstance(value, dict):
        yield value
        for item in value.values():
            yield from objects(item)
    elif isinstance(value, list):
        for item in value:
            yield from objects(item)
items = list(objects(json.load(sys.stdin)))
assert any(item.get("name") == "postgresql.query" for item in items)
assert any(item.get("name") == "exception" and
    {"exception.type", "exception.message", "exception.stacktrace"} <=
    {tag.get("key") for tag in item.get("attributes", [])} for item in items)
'
}
has_exception_log() {
  backend --get \
    --data-urlencode "query={service_name=\"cozy-api\"} | trace_id = \"$trace_id\" | failure_kind = \"unexpected\"" \
    'http://loki:3100/loki/api/v1/query_range' |
    python3 -c '
import json, sys
streams = json.load(sys.stdin)["data"]["result"]
rows = [(stream["stream"], row) for stream in streams for row in stream["values"]]
assert len(rows) == 1
labels, row = rows[0]
metadata = labels | (row[2] if len(row) > 2 else {})
assert all(metadata.get(key) for key in ("exception_type", "exception_message", "exception_stacktrace"))
'
}
await 'Tempo records a sanitized exception and its PostgreSQL span' has_exception_trace
await 'Loki records exactly one correlated unexpected exception' has_exception_log

"${compose[@]}" stop otel-collector
http "$customer/api/v1/genres" | genres_json
echo 'Customer API still serves requests with the Collector stopped'
