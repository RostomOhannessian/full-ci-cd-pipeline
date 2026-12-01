---
title: "Observability"
description: "How the catalog API is observed: the pipeline from the code to Grafana, the settings, the traces, the catalog of every metric with its name in code and in Prometheus, the logs and what is redacted, the two dashboards, the seven alert rules, how to run it against the Compose stack, and how it is tested."
audience: [learners, contributors, maintainers]
type: reference
tools: [opentelemetry-dotnet, microsoft-extensions-compliance-redaction, otel-lgtm, grafana, prometheus]
last-verified: 2026-11-30
owner: "@RostomOhannessian"
---

# Observability

The API emits traces, metrics, and logs through OpenTelemetry, redacts every signal before it leaves the process, and sends them over OTLP. The Compose stack receives them in the `grafana/otel-lgtm` container, where Grafana shows two dashboards and watches seven alert rules that are files of the repository
([ADR-0043](../adr/0043-observability-with-opentelemetry-and-redaction.md), [ADR-0044](../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md), plan section 8.11). This page describes what exists today (checked 2026-11-30).
The settings of the host are also on [the HTTP API page](http-api.md#telemetry), and the packages are on [the OpenTelemetry for .NET page](tools/opentelemetry-dotnet.md).

## The pipeline

```mermaid
flowchart LR
  accTitle: Telemetry of the catalog API from the code to Grafana
  accDescr: The layers publish activity sources and meters of the base class library. In the composition root the OpenTelemetry SDK listens to them, redaction processors replace sensitive values, and the OTLP exporter sends traces, metrics, and logs to the collector of the otel-lgtm container. The collector forwards traces to Tempo, metrics to Prometheus, and logs to Loki, and Grafana reads all three and evaluates the alert rules on the metrics.
  subgraph API["Catalog.Api process"]
    L["Layers: ActivitySource and Meter"] --> S["SDK in the composition root"]
    S --> R["Redaction processors"]
    R --> E["OTLP exporter"]
  end
  E -->|OTLP 4317| C["Collector"]
  subgraph LGTM["otel-lgtm container"]
    C --> T["Tempo: traces"]
    C --> P["Prometheus: metrics"]
    C --> K["Loki: logs"]
    T --> G["Grafana: dashboards and alert rules"]
    P --> G
    K --> G
  end
```

Only `Catalog.Api` references the SDK. The layers use the `ActivitySource` and `Meter` of the base class library, and an architecture rule with violating fixtures keeps the SDK out of Infrastructure and CrossCutting.

## The settings

| Setting | Values | Default |
| --- | --- | --- |
| `Catalog:Telemetry:Exporter` | `Otlp` sends over OTLP, and `None` sends nothing (a test host uses it) | `Otlp` |
| `Catalog:Telemetry:ServiceName` | One short word of letters, digits, dots, hyphens, and underscores. It becomes the label `service_name` | `catalog-api` |
| `Catalog:Telemetry:TraceSamplingRatio` | From 0 to 1. A trace that another service started keeps its decision, and a request that is not sampled still has a trace identifier | 1 |
| `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_PROTOCOL` (`grpc` or `http/protobuf`), `OTEL_EXPORTER_OTLP_HEADERS` | The standard variables, which the SDK reads itself. A header can carry a credential, so no file names one | Not set, so the exporter sends over gRPC to `http://localhost:4317` |
| `OTEL_METRIC_EXPORT_INTERVAL` | Milliseconds between two exports of the metrics | 60,000 |

The validator runs when the host starts, names the setting or the variable in each problem, and never repeats a value. `appsettings.Development.json` holds no endpoint, so the host on a developer machine reaches the Compose stack with the defaults. A program in a container on the Compose network sets
`OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-lgtm:4317`, because `localhost` is the container.

## Traces

A request is one trace from the server span of ASP.NET Core through the use case, the cache, the database, and Valkey to the handler of the outbox. The trace identifier in the body of every error answer is the identifier of that trace, so a failure is followed from the answer to its trace.

| Source | Spans |
| --- | --- |
| `Microsoft.AspNetCore` | The server span of each request. The health endpoints are left out |
| `Catalog.UseCases` | One span for each run of a use case, named after the use case, with the tags `catalog.use_case`, `catalog.use_case.kind`, `catalog.outcome` (`success`, `refused`, `fault`, or `canceled`), and for a refusal `catalog.refusal`. A fault records `error.type` and never the text of the exception |
| `Catalog.Outbox` | `outbox.process_batch` (only when a batch was claimed), `outbox.deliver`, and `outbox.handle`. The writing node delivers in process inside the request, so the handler is a child of the use case |
| `Catalog.Credentials` | `credentials.rotate` and `credentials.clear_pool` |
| `ZiggyCreatures.Caching.Fusion` and its `.Distributed` and `.Backplane` sources | The operations of the cache, its shared level, and its backplane |
| EF Core, SqlClient, StackExchange.Redis, and HttpClient instrumentation | One span for each statement, command, and call. EF Core and StackExchange.Redis are pinned betas ([ADR-0043](../adr/0043-observability-with-opentelemetry-and-redaction.md)). A statement carries its placeholders and never a value |

A message of the outbox does not carry the trace of the request that wrote it, so a delivery by the processor starts a trace of its own.

## The metric catalog

Prometheus stores a metric under a translated name: every character that is not a letter, a digit, or an underscore becomes an underscore, a unit of seconds adds `_seconds`, a unit of bytes adds `_bytes`, a unit in braces adds nothing, and a counter ends in `_total`. A histogram is read through `_bucket`, `_sum`, and `_count`. A label keeps its name with the dots as underscores, and Prometheus adds `service_name` and `service_instance_id` to every series that arrives over OTLP.
The names below are the ones that the Prometheus of the otel-lgtm 0.35.0 image stored for every metric that the code exports (checked 2026-11-30). A counter that has not counted yet has no series, so a series of a failure appears with the first failure.

### Use cases (meter `Catalog.UseCases`)

| Name in code | Name in Prometheus | Kind, unit | Labels | Meaning |
| --- | --- | --- | --- | --- |
| `catalog.usecase.duration` | `catalog_usecase_duration_seconds` | Histogram, s | `use_case`, `kind` (`command` or `query`), `outcome` | How long a use case ran. The count of the series is the number of runs |

### Cache (meter `Catalog.Cache`)

| Name in code | Name in Prometheus | Kind, unit | Labels | Meaning |
| --- | --- | --- | --- | --- |
| `catalog.cache.requests` | `catalog_cache_requests_total` | Counter | `result` (`hit` or `miss`), `degraded` (`true` or `false`) | Reads through the cache. A degraded read ran while a circuit breaker was open |
| `catalog.cache.invalidations` | `catalog_cache_invalidations_total` | Counter | `outcome` (`complete` or `incomplete`) | Removals of a tag. An incomplete removal did not reach the shared cache or the backplane |
| `catalog.cache.faults` | `catalog_cache_faults_total` | Counter | none | Faults of the cache that a read absorbed by running the loader |
| `catalog.cache.serialization_errors` | `catalog_cache_serialization_errors_total` | Counter | none | Entries that the cache could not write to or read from the shared cache |
| `catalog.cache.circuit_changes` | `catalog_cache_circuit_changes_total` | Counter | `level` (`shared` or `backplane`), `state` (`open` or `closed`) | Changes of a circuit breaker |
| `catalog.cache.shared.down` | `catalog_cache_shared_down` | Gauge | none | 1 while the circuit breaker of the shared cache (Valkey) is open |
| `catalog.cache.backplane.down` | `catalog_cache_backplane_down` | Gauge | none | 1 while the circuit breaker of the backplane is open. The staleness widens to the memory time to live |

The cache library publishes its own counters, and the dashboard reads the hits and the misses: `fusioncache_cache_hit_total` (with the label `fusioncache_stale`, which is `true` for an expired entry that was served while the cache refreshed it) and `fusioncache_cache_miss_total`. Their only other label is the name of the cache, never a key.

### Outbox (meter `Catalog.Outbox`)

| Name in code | Name in Prometheus | Kind, unit | Labels | Meaning |
| --- | --- | --- | --- | --- |
| `catalog.outbox.delivered` | `catalog_outbox_delivered_total` | Counter | `event_type` | Messages that every handler took |
| `catalog.outbox.failed` | `catalog_outbox_failed_total` | Counter | `event_type` | Deliveries that failed and wait for a new attempt |
| `catalog.outbox.dead_lettered` | `catalog_outbox_dead_lettered_total` | Counter | `event_type` | Messages that failed too often and moved to the dead-letter state |
| `catalog.outbox.immediate` | `catalog_outbox_immediate_total` | Counter | `handler`, `outcome` (`delivered` or `failed`) | Deliveries that the writing node made in process right after a commit |
| `catalog.outbox.delivery_age` | `catalog_outbox_delivery_age_seconds` | Histogram, s | `event_type` | From the commit of an event to its delivery by the processor |
| `catalog.outbox.handler.duration` | `catalog_outbox_handler_duration_seconds` | Histogram, s | `handler`, `outcome` (`ok` or `failed`) | How long a handler took for one message |
| `catalog.outbox.backlog` | `catalog_outbox_backlog` | Gauge | none | Messages that wait for a delivery, including the ones that wait for a retry |
| `catalog.outbox.dead_letters` | `catalog_outbox_dead_letters` | Gauge | none | Messages in the dead-letter state, which need a person |
| `catalog.outbox.oldest_pending_age` | `catalog_outbox_oldest_pending_age_seconds` | Gauge, s | none | How long the oldest message has been due. It is 0 when none is due, and it grows while the processor is stuck |
| `catalog.outbox.observation_age` | `catalog_outbox_observation_age_seconds` | Gauge, s | none | How long ago the processor read the four gauges above, which it does every 30 seconds. It grows while the database cannot be read |

The four gauges read a snapshot and never query the database in a callback, and they report nothing before the first reading.

### Idempotency and credentials

| Name in code | Name in Prometheus | Kind, unit | Labels | Meaning |
| --- | --- | --- | --- | --- |
| `catalog.idempotency.decisions` | `catalog_idempotency_decisions_total` | Counter | `outcome` (`reserved`, `replayed`, `in_progress`, or `reused`) | What the idempotency store decided for a request with a key |
| `catalog.credentials.rotations` | `catalog_credentials_rotations_total` | Counter | none | Switches to a new database credential |
| `catalog.credentials.pool_clears` | `catalog_credentials_pool_clears_total` | Counter | none | Pools of an old credential that were cleared after the grace period |

### The libraries

The dashboards also read these series of the libraries, and `TelemetryMetricsTests` prove that the host exports each one: `http_server_request_duration_seconds` (labels `http_request_method`, `http_response_status_code`, `http_route`), `aspnetcore_authentication_authenticate_duration_seconds` (`aspnetcore_authentication_result`, `aspnetcore_authentication_scheme`), `aspnetcore_authorization_attempts_total` (`aspnetcore_authorization_result`), `db_client_operation_duration_seconds` (`db_system_name`, `db_namespace`), `dotnet_process_memory_working_set_bytes`, and `dotnet_gc_collections_total` (`gc_heap_generation`).

### Labels

A label of a catalog metric is a fixed word, the stable name of a handler, or an event type, and never an identifier, a key, a caller, or a text of a request. `TelemetryMetricsTests` search every exported series for a label that is not in a documented list, and the provisioning tests check every label that a dashboard or a rule names against the same list.
A new label is a decision of a person, because it can multiply the series.

## Logs

The host exports its log records over OTLP as structured records with the template and the values of the template as attributes, and with the trace and span identifiers of the request, so Grafana links a record to its trace. The standard output of the host is not part of this pipeline and is not redacted (risk R24).

Before an exporter sees a span tag or a log record, a processor classifies each attribute by its name (a word such as `password`, `token`, `authorization`, `cookie`, `connection_string`, `email`, or `client.address`) and each text value by its shape (a JSON web token, a bearer or basic credential, a connection string, an email address, or the profile folder of a person), and replaces a classified value with `[redacted]`.
The text of an exception never leaves the process: a log record keeps `exception.type` and the frames of the stack without file paths, and a span keeps `error.type`. Metric labels are not redacted, because they are never values of a request.

## The dashboards

Compose mounts the folder `observability/grafana/dashboards` into Grafana, which loads every file at the start and every 30 seconds. They appear in the folder Catalog, with the variable `service` (default `catalog-api`), and the editor refuses to save them, so a change is made in the file and in a pull request.

| Dashboard (uid) | Panels |
| --- | --- |
| Catalog API (`catalog-api`) | Requests per second, the share of 5xx answers (the target is under 1 percent), the 95th percentile of latency, failed authentications, requests by status code, latency by route, use cases by duration and outcome, database operations, idempotency decisions, authorization attempts, credential rotations, the working set, garbage collections, the logs, and the traces with an error |
| Catalog cache and outbox (`catalog-cache-outbox`) | The state of the shared cache and of the backplane, dead letters, the backlog, the oldest due message, the age of the reading, the hit ratio (the target is 80 percent or more), reads by result and degraded flag, hits, stale hits and misses of the library, removals by outcome, circuit breaker changes, faults, the delivery age (the target is under 5 seconds at the 95th percentile), handler durations, deliveries, and immediate deliveries |

A panel of a failure (5xx answers, faults, failed or dead-lettered messages, credential rotations) shows no data until the first failure, because the counter has no series before it counts.

## The alert rules

The file `observability/grafana/provisioning/catalog-alerts.yaml` holds seven Grafana-managed rules in the folder Catalog, evaluated every 30 seconds. Every gauge of the cache and of the outbox has a rule (REQ-CACHE-003, REQ-OBS-002), and a test checks it. A rule with no data is OK on purpose: a gauge reports nothing before its first reading, and a stopped API reports nothing at all, which is a question of availability and not of these rules.
The Compose stack has no contact point, so a firing rule shows in Grafana under Alerting. Grafana reads the rule file only when it starts, so after a change run `./dev compose down` and `./dev compose up`, and the dashboards reload by themselves within 30 seconds.

| Rule (uid) | Condition | For | Severity | What to look at first |
| --- | --- | --- | --- | --- |
| The shared cache is down (`catalog-cache-shared-down`) | The breaker of Valkey was open at least once in the last 3 minutes | 1 minute | warning | Is Valkey running and reachable? Readiness stays green, and every read runs the loader against the database |
| The cache backplane is down (`catalog-cache-backplane-down`) | The breaker of the backplane was open at least once in the last 3 minutes | 1 minute | warning | The same, and the pub/sub channel. A node cannot tell the others to drop an entry, so they can serve an old entry until the memory time to live ends |
| A cache removal did not reach every node (`catalog-cache-invalidation-incomplete`) | An incomplete removal was counted in the last 5 minutes | 0 | warning | The two rules above. The outbox retries the removal, so the rule stays on while the outage lasts and for 5 minutes after |
| The outbox backlog is large (`catalog-outbox-backlog`) | More than 100 messages wait | 5 minutes | warning | Are the handlers slower than the writes, or does one keep failing? |
| The oldest outbox message is overdue (`catalog-outbox-oldest-pending-age`) | The oldest due message has waited more than 60 seconds | 2 minutes | critical | The processor is stuck or cannot keep up. The target of the outbox is under 5 seconds at the 95th percentile |
| The outbox has dead-lettered messages (`catalog-outbox-dead-letters`) | At least one message is in the dead-letter state | 0 | critical | The error log of the handler and the trace of the delivery. The processor never leases the message again, and a replay tool does not exist yet ([ADR-0035](../adr/0035-outbox-processor-design.md)) |
| The outbox numbers are stale (`catalog-outbox-observation-age`) | The gauges were last read more than 120 seconds ago | 1 minute | warning | The database cannot be read, so the other outbox rules cannot be trusted |

The breaker of the cache opens for 5 seconds at a time and tries again, so while Valkey is down its gauge flips between 1 and 0. A rule that read one instant would drop out of its waiting time at every 0 and never fire, which the first drill showed, so the two rules of the breakers look back over three minutes ([ADR-0044](../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md)).
The thresholds are teaching defaults that fit the outbox settings (a pass every few seconds, a reading every 30 seconds), and the SLO alerts for rollouts arrive with WP3.7 and WP4.4.

## Run it against the Compose stack

Start the stack, run the API as [the HTTP API page](http-api.md#run-it-against-the-compose-stack) describes, make some requests, and ask Grafana:

```bash illustrative
./dev compose up
./dev compose check
```

`./dev compose check` ends with the check **Dashboards and alerts**: it asks Grafana whether each dashboard file and each rule of the folder loaded, and whether every rule evaluates without an error, and it reports the error that Grafana gives for a rule that does not. Then open `http://localhost:3000`, sign in as `admin` with `GRAFANA_ADMIN_PASSWORD` from `.env`, and open the folder Catalog.

To follow a failure, send a request that fails (a call with no token answers 401), copy the `traceId` of the answer, and open Explore with the Tempo data source and the query `{ trace:id = "<the identifier>" }`. The same identifier is the `trace_id` of the log records of that request in Loki.

To see the alerts work, stop Valkey with `docker compose stop valkey` while the API runs and keep sending requests. After a minute or two the rules of the shared cache and of the incomplete removals fire, the panels of the dashboard of the cache show the degraded reads, and the API still answers every request from the memory and the database.
Start Valkey again, and the rules clear after their windows. [The evidence record](../testing/evidence/2026-11-30-dashboards-and-alerts-run.md) shows a run of this drill with its timings. The scripted lab "Trace a request end to end" is planned for WP1.13.

## How it is tested

Each test names the requirement that it proves, and `governance trace` reads the names.

- `ObservabilityProvisioningTests` (REQ-OBS-002, REQ-CACHE-003) read the instruments of the code with a meter listener and translate their names as Prometheus stores them. They check that the dashboards and the rules parse, that every series and every label that a query names comes from the code or from a library that `TelemetryMetricsTests` prove, that no placeholder is left, that every gauge of the cache and of the outbox has a rule, and that the provider reads the folder that Compose mounts. Fixtures that each break one rule prove that the rules can fail.
- `Dev.Compose.Tests.ps1` and `DevEnvironment.Tests.ps1` prove the check `Dashboards and alerts` and that Compose mounts the three paths read-only.
- `TelemetryTraceTests`, `TelemetryMetricsTests`, `TelemetryLogTests`, `TelemetryRedactionTests`, `TelemetryOptionsTests`, and `TelemetryCacheDegradationTests` (REQ-OBS-001, REQ-OBS-002, REQ-OBS-003, REQ-SEC-006) prove the signals with in-memory exporters ([ADR-0043](../adr/0043-observability-with-opentelemetry-and-redaction.md)).

Grafana evaluates the queries. The tests find a series or a label that the code does not export, and `./dev compose check` finds a query that Grafana cannot run. The performance proof of the series and of the overhead belongs to WP4.4.
