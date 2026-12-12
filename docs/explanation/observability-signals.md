---
title: "Observability signals"
description: "How traces, metrics, and logs answer different questions about the catalog API, how one trace identifier ties them together, why every signal is redacted before it leaves the process, and how dashboards and alerts live as reviewed files."
type: explanation
audience: [learners, contributors]
tools: [opentelemetry-dotnet, otel-lgtm, grafana, microsoft-extensions-compliance-redaction]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Observability signals

When a request fails, two questions follow: that it failed, and why. One signal rarely answers both. A counter says that failures went up and cannot say which request. A log line says what one request did and cannot say whether it is common. A trace shows the path of one request through the code and cannot say how the whole system is doing. Observability is having all three, with a way to move from one to the next, without putting a secret in any of them. This page explains how the catalog does that.

## The idea

| Signal | Answers | Shape | Catalog example |
| --- | --- | --- | --- |
| Trace | What did this one request do, and which call made which? | A tree of spans with a trace identifier | A read is one trace from the server span through the use case and the cache to the database and Valkey |
| Metric | How is the system behaving over time? | A number with a few fixed labels | `catalog.usecase.duration`, `catalog.outbox.dead_letters` |
| Log | What happened, in words and values? | A structured record with a template and attributes | A fault of a request, with the trace identifier |

Three ideas connect them.

- **Correlation.** One trace identifier appears in the error answer, in the spans, and in the log records, so a person moves from an answer to the trace to the logs.
- **Bounded labels.** A metric label that holds an identifier makes one series for each product, which costs memory and money. A label is a fixed word, so the series stay few however the catalog grows.
- **Redaction before export.** A signal leaves the process for another system, so a token or a password must be replaced before it goes, not cleaned up afterward.

```mermaid
flowchart LR
  accTitle: Following a failure through the signals of the catalog
  accDescr: An alert rule on a metric fires in Grafana. The dashboard shows the series. The error answer carries a trace identifier. The trace in Tempo shows the path of the request, and the log records in Loki that carry the same trace identifier show what happened.
  Alert[Alert rule on a metric] --> Dashboard[Dashboard panel]
  Error[Error answer with traceId] --> Trace[Trace in Tempo]
  Dashboard --> Trace
  Trace --> Logs[Log records in Loki<br/>with the same trace id]
```

## How this repository applies it

| Signal | Emitted by | Proof |
| --- | --- | --- |
| Traces | The server span of ASP.NET Core, the use cases, the outbox, the credential rotation, FusionCache, EF Core, SqlClient, and Valkey | [`TelemetryTraceTests`](../../tests/Catalog.Api.Tests/TelemetryTraceTests.cs) (REQ-OBS-001) |
| Metrics | The meters `Catalog.UseCases`, `Catalog.Cache`, `Catalog.Outbox`, and the idempotency and credential meters | [`TelemetryMetricsTests`](../../tests/Catalog.Api.Tests/TelemetryMetricsTests.cs) (REQ-OBS-002) |
| Logs | Structured records over OTLP, with the trace and span identifiers of the request | [`TelemetryLogTests`](../../tests/Catalog.Api.Tests/TelemetryLogTests.cs) (REQ-OBS-003) |

The sources and the metric names are in [the observability reference](../reference/observability.md). The paragraphs below explain the choices.

**The layers publish, and only the composition root listens.** The inner layers create an `ActivitySource` and a `Meter` from the base class library. Only `Catalog.Api` references the OpenTelemetry SDK and the redaction package, and [`ReferencePolicy`](../../tests/Catalog.Architecture.Tests/ReferencePolicy.cs) fails when Infrastructure, CrossCutting, or the Application reference them ([ADR-0043](../adr/0043-observability-with-opentelemetry-and-redaction.md), [Clean Architecture boundaries](clean-architecture-boundaries.md)). A test of a layer needs no collector.

**A use case is one span and one measurement.** `UseCaseTelemetry` implements the port `IUseCaseTelemetry` in CrossCutting, and the telemetry decorator is the outermost step of the chain, so a refusal and a fault are observed too ([CQRS with decorators](cqrs-with-decorators.md)). The span has the tags `catalog.use_case`, `catalog.outcome`, and for a refusal `catalog.refusal`. A fault records `error.type` and never the text of the exception.

**The trace identifier of an error is the trace of the request.** The server span of ASP.NET Core is the root, and every error answer carries its identifier as `traceId` ([HTTP correctness](http-correctness.md)). [`TelemetryTraceTests`](../../tests/Catalog.Api.Tests/TelemetryTraceTests.cs) prove that a failure can be followed from the answer to the trace, and that a read is one trace from the request to Valkey (REQ-OBS-001). A message of the outbox does not carry the trace of the request that wrote it, so a delivery by the processor starts a trace of its own ([Domain events and the outbox](domain-events-and-the-outbox.md)).

**Metric labels are a closed list.** [`TelemetryMetricsTests`](../../tests/Catalog.Api.Tests/TelemetryMetricsTests.cs) search every exported series for a label that is not in the documented list, and write many products to show that no series is added for them (REQ-OBS-002). The metrics of the cache and the outbox are listed in [the observability reference](../reference/observability.md#the-metric-catalog).

**Every signal is redacted before an exporter sees it.** Two processors run first, `RedactingActivityProcessor` and `RedactingLogProcessor`. They classify an attribute by its name (such as `password` or `authorization`) and a text value by its shape (a bearer token, a connection string, an email address), and replace a classified value with `[redacted]`. The text of an exception never leaves the process. A log record keeps `exception.type` and the frames of the stack without file paths. [`TelemetryLogTests`](../../tests/Catalog.Api.Tests/TelemetryLogTests.cs) send sentinels through the real host and look for them in every log, span, and metric (`No_token_no_credential_and_no_personal_value_reaches_a_log_a_span_or_a_metric_after_real_requests`, REQ-OBS-003 and REQ-SEC-006).

**Alerts and dashboards are files.** `observability/grafana` holds two dashboards and seven alert rules ([`catalog-alerts.yaml`](../../observability/grafana/provisioning/catalog-alerts.yaml)). Compose mounts them read-only into the Grafana container, so a pull request is the only way to change what Grafana shows ([ADR-0044](../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md)). A dashboard that names a series is a promise about the code, and [`ObservabilityProvisioningTests`](../../tests/Catalog.Api.Tests/ObservabilityProvisioningTests.cs) keep it by reading the instruments of the code with a meter listener. They fail when a dashboard or a rule reads a series or a label that the code does not export, and when a gauge of the cache or the outbox has no rule (REQ-OBS-002 and REQ-CACHE-003). The rules that the cache and outbox gauges feed are the ones that [Caching consistency](caching-consistency.md) and [Domain events and the outbox](domain-events-and-the-outbox.md) rely on to say when a guarantee is under strain.

## Trade-offs and what would break

- **Redaction errs toward too much.** A harmless attribute can lose its value, such as the address of a peer in a Redis span. A test names the attributes that must stay readable, and a change to a list is a pull request (ADR-0043).
- **A fault shows its type and frames, not its message.** The log of the host keeps the full exception, and the trace identifier joins the two. The standard output of the host does not pass through the pipeline and is not redacted, which the risk register records as R24.
- **A meter that nobody names is silent.** The composition root names every source and meter, so a new one needs a line there, and the tests list the names that the host exports.
- **A dashboard can drift from the code.** That is the reason for the provisioning tests. They do not parse PromQL, so `dev compose check` asks Grafana whether each rule evaluates ([ADR-0044](../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md)).
- **A rule with no data is OK on purpose.** A gauge reports nothing before its first reading, and a stopped API reports nothing at all, which is a question of availability for the service-level alerts that WP3.7 and WP4.4 plan.
- **A gauge that flips defeats a naive rule.** The circuit breaker of the cache opens for 5 seconds at a time, so a rule that read one instant dropped out of its waiting time and never fired. The first drill found it, and the two rules of the breakers look back over three minutes.
- **Process-wide state is shared.** Activity listeners and metric streams belong to the process, so telemetry tests that need the series of the catalog run alone in a collection that disables parallelization ([Testing pyramid and determinism](testing-pyramid-and-determinism.md)).
- **The thresholds are teaching defaults.** The stack has no contact point, so a firing rule shows in Grafana and nobody is told. WP3.7 plans the channels, and WP4.4 sets the real thresholds under load.
- **Two instrumentations are betas.** The instrumentation of EF Core and of StackExchange.Redis are pinned exactly, and `TelemetryPackageTests` fail when a pin becomes a range.

## Where to go next

- [Observability reference](../reference/observability.md): the settings, every metric, the dashboards, the seven alert rules, and the drill.
- [OpenTelemetry for .NET](../reference/tools/opentelemetry-dotnet.md) and [the otel-lgtm tool page](../reference/tools/otel-lgtm.md): the packages and the container.
- [ADR-0043](../adr/0043-observability-with-opentelemetry-and-redaction.md) and [ADR-0044](../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md): the decisions.
- [HTTP correctness](http-correctness.md): the `traceId` of an error.
- [Caching consistency](caching-consistency.md): the cache signals in context.
- [Testing pyramid and determinism](testing-pyramid-and-determinism.md): why telemetry tests share process state.
