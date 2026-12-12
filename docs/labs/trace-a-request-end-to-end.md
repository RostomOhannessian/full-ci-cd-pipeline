---
title: "Lab 7: Trace a request end to end"
description: "Start a trace with a traceparent header, send a request that fails, and follow the same trace identifier through the spans in Tempo and the log records in Loki."
audience: [learners]
tools: [dev-command, docker-compose, otel-lgtm, opentelemetry-dotnet, dotnet-sdk]
introduced: "phase-1"
prerequisites: ["A Dev Container, or Git, Docker, and the .NET SDK 10.0.401 (see the native setup guide)", "About 4 GB of memory and 2 CPUs for Docker"]
estimated-time: "30 minutes"
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Lab 7: Trace a request end to end

One request leaves a trace of spans, a set of metrics, and log records, and one identifier ties them together ([Observability signals](../explanation/observability-signals.md)). This lab starts a trace yourself, sends a request that fails, and asks the telemetry
stack for everything that carries the identifier. The script asks Grafana for the data through its API, with the administrator password of `.env`, which stays on this machine.

The commands start with `./dev`. On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run `dev.cmd`.

## Objectives

By the end you can:

- Start a trace with a W3C `traceparent` header and see the API join it.
- Find the trace identifier in the body of an error and use it to look up the spans and the logs.
- Read the span names of a request and say which part of the system each one belongs to.

## Prerequisites and setup

The API sends its telemetry over OTLP to the address that the standard `OTEL_EXPORTER_OTLP_*` variables name, and the default is the `otel-lgtm` container of the stack ([the observability reference](../reference/observability.md)). The metrics export every 5 seconds in this lab and every 60 seconds by default.

[!code-powershell[Set up the lab](scripts/lab-07.ps1#setup)]

```bash illustrative
./dev lab 7 setup
```

## Steps

```bash illustrative
./dev lab 7 run
```

### 1. Start a trace and send a request

[!code-powershell[Send a request in a trace that you started](scripts/lab-07.ps1#send)]

**You should see (checked 2026-12-01):** `201` and the 32-character trace identifier that the script chose.

### 2. Send a request that fails

Predict: the request has no token. Which status does it get, and does the error body carry the trace identifier?

[!code-powershell[Send a request without a token](scripts/lab-07.ps1#failure)]

**You should see (checked 2026-12-01):** `401 Authentication is required.` and a `traceId` in the body that equals the trace that you started. The error writer puts the trace of the request in the body, so a support ticket that quotes an error holds the key to its spans and logs.

### 3. Read the trace in Tempo

[!code-powershell[Ask Tempo for the trace](scripts/lab-07.ps1#traces)]

**You should see (checked 2026-12-01):** a trace of about 20 spans. The names show the layers of the request: the two endpoints (`POST /api/v{version:apiVersion}/categories/` and `GET /api/v{version:apiVersion}/products/`), the use case (`CreateCategory`), the SQL statements (`INSERT catalog.IdempotencyRecords` and others),
the cache and the backplane (`set to cache`, `remove from cache by tag`, `publish to backplane`), the Valkey commands (`HMSET`, `EXPIRE`, `PUBLISH`), and the outbox handler (`outbox.handle`). The failed request is in the same trace, because you gave both requests the same identifier.
The first call can find fewer spans, because the exporter sends in batches, so the script waits up to 90 seconds.

### 4. Read the logs in Loki

[!code-powershell[Ask Loki for the log records of the trace](scripts/lab-07.ps1#logs)]

**You should see (checked 2026-12-01):** a small number of records, for example two from the cache library (`SetAsync` and `RemoveByTagAsync` calls). A log record of a request carries its `trace_id`, which is what the query matches. The pipeline redacts every signal by classification before it exports it ([ADR-0043](../adr/0043-observability-with-opentelemetry-and-redaction.md)).

## Break it

Open Grafana at `http://localhost:3000` and sign in as `admin` with `GRAFANA_ADMIN_PASSWORD` from `.env`. Open Explore, choose Tempo, and run the query `{ trace:id = "<the identifier>" }` with the identifier that the script printed. Then change the request: send a create with a quoted key that you have used before and a different body, so the API answers `422`.
Predict which spans the failed command leaves in the trace and which it does not (for example, does it reach the outbox?), then look.

## Cleanup

[!code-powershell[Clean up](scripts/lab-07.ps1#cleanup)]

```bash illustrative
./dev lab 7 cleanup
```

## Check your understanding

1. Which header carries a trace from a caller to the API, and what happens if the caller sends none?
2. Where does the API put the trace identifier of a failed request, and why does that help an operator?
3. Why can the first query for a trace come back empty?
4. Why are the traces, the metrics, and the logs correlated by an identifier and not by a timestamp?

<details>
<summary>Answers</summary>

1. `traceparent` (W3C Trace Context). With none, the API starts a new trace, and the error body still carries its identifier.
2. In the `traceId` of the error body (RFC 9457). An operator pastes it into Tempo and sees every span of the request, including the database and cache calls.
3. The exporter sends spans in batches, and the stack needs a moment to index them, so the script polls.
4. Many requests run at the same moment, and clocks differ between services. An identifier is exact, and a timestamp is a guess.

</details>

## Further reading

- [Observability signals](../explanation/observability-signals.md) and [the observability reference](../reference/observability.md) for the metric catalog, the dashboards, and the alert rules
- [grafana/otel-lgtm](../reference/tools/otel-lgtm.md) and [OpenTelemetry .NET](../reference/tools/opentelemetry-dotnet.md)
- [ADR-0043](../adr/0043-observability-with-opentelemetry-and-redaction.md) and [ADR-0044](../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md)
