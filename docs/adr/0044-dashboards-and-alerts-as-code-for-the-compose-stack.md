---
title: "ADR-0044: Provision the dashboards and the alert rules of the catalog as files that Compose mounts into Grafana, and test them against the meters of the code"
description: "Decide where the dashboards and the alert rules of the Compose stack live, how Grafana loads them, which rules exist and why each has its threshold and window, how a test keeps them in step with the meters of the code, and how a developer asks Grafana whether they loaded."
status: accepted
date: 2026-11-30
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [otel-lgtm, grafana, prometheus, yamldotnet]
related-adrs: ["0004", "0026", "0035", "0038", "0039", "0043"]
evidence:
  - observability/grafana/provisioning/catalog-alerts.yaml
  - observability/grafana/provisioning/catalog-dashboards.yaml
  - observability/grafana/dashboards/catalog-api.json
  - observability/grafana/dashboards/catalog-cache-outbox.json
  - tests/Catalog.Api.Tests/ObservabilityProvisioningTests.cs
  - tests/Catalog.Api.Tests/Support/ProvisioningRules.cs
  - scripts/modules/Dev.Compose.psm1
  - docs/testing/evidence/2026-11-30-dashboards-and-alerts-run.md
---

# ADR-0044: Provision the dashboards and the alert rules of the catalog as files that Compose mounts into Grafana, and test them against the meters of the code

## Context and problem statement

Plan section 8.11 says that dashboards and alerts are maintained as code, provisioned through Grafana, with tests for rule syntax, and the plan says in sections 8.4 and 8.5 that a dead-lettered message and a cache that cannot reach Valkey or its backplane emit a metric and an alert.
[ADR-0043](0043-observability-with-opentelemetry-and-redaction.md) made the API export the metrics, and WP1.4 put the `grafana/otel-lgtm` image in the Compose stack ([ADR-0026](0026-api-only-compose-stack-and-catalog-realm.md)). These questions were open:

- **Where the dashboards and the rules live**, and how the container gets them, so that nobody configures Grafana by hand and a pull request is the only way to change them.
- **Which rules exist**, with which thresholds, and how a rule behaves when a series is missing or flips.
- **How the files stay true** when the code renames a metric or a label, because a panel that reads a name that does not exist shows nothing and a rule that reads one never fires.
- **How a developer knows that Grafana loaded them**, and that a rule evaluates.

This ADR serves REQ-OBS-002 and REQ-CACHE-003.

Facts that shape the decision (checked 2026-11-30):

- The otel-lgtm 0.35.0 image runs Grafana 13.2.2 and Prometheus 3.15.0. It loads a dashboard provider from `/otel-lgtm/grafana/conf/provisioning/dashboards/*.yaml`, alert rules from `/otel-lgtm/grafana/conf/provisioning/alerting/*.yaml`, and its README shows a read-only mount of both. Its data sources have the fixed identifiers `prometheus`, `tempo`, and `loki`.
- The Prometheus of the image receives metrics over OTLP and stores them under translated names (a dot becomes an underscore, a counter ends in `_total`, a unit of seconds adds `_seconds`, and a unit in braces adds nothing). It promotes `service.name` and `service.instance.id` to the labels `service_name` and `service_instance_id`. The image has no Alertmanager configuration and no file of rules, and replacing its `prometheus.yaml` means copying the whole file.
- A gauge of the API reports nothing before its first reading, a counter has no series before its first count, and a stopped API reports nothing at all.
- The circuit breaker of the shared cache opens for 5 seconds and then tries again, so while Valkey is down its gauge flips between 1 and 0 (the first drill of 2026-11-30 measured it, and ADR-0038 records that the backplane breaker stays closed while the whole server is down).

## Decision drivers

- A dashboard and a rule are reviewed like code, and the container cannot change them.
- A rule that has no data must not page a person, and a rule that reads a series that does not exist must not pass the build.
- A change in a meter fails a test until the dashboards follow it.
- A developer sees the result of a mistake in a query at once, and not when an incident comes.
- No new package family, no hosted service, and no setting that Compose does not already own.

## Considered options

1. Files in `observability/grafana`, mounted read-only into the container, with Grafana-managed rules, and a test that reads the instruments of the code (chosen).
2. Prometheus rule files in a replaced `prometheus.yaml`, with `promtool` in the lint services.
3. Dashboards and rules made through the HTTP API of Grafana by a script after the start.
4. Dashboards and rules made in the editor and exported by hand.

## Decision outcome

Chosen option: **files that Compose mounts read-only, Grafana-managed rules, and a test over the instruments of the code**, because it needs nothing beyond the image and the compose file, a pull request is the only way to change what Grafana shows, and the test finds the drift that no syntax check can.

| Area | Decision | Why |
| --- | --- | --- |
| Where | `observability/grafana/dashboards` holds one JSON file for each dashboard, named after its uid. `observability/grafana/provisioning` holds the provider of the dashboards and the file of the alert rules. `compose.yaml` mounts the folder and the two files read-only into the paths that the image reads, and a test of the scripts fails on a mount that is not read-only or a path that is missing. The blast-radius map has a rule for the folder, so a change runs the build and test job and the security review | One place, and nothing in the container to edit |
| Dashboards | Two: `catalog-api` (requests, errors, latency, use cases, authentication, the database, the runtime, the logs, and the error traces) and `catalog-cache-outbox` (the state of the cache and of the outbox, which the rules watch). Each has the variable `service` (default `catalog-api`), is marked not editable, and the provider refuses edits and deletion. A panel of a failure shows no data until the first failure, which the reference page says | A reader finds the series of an alert next to its history |
| Rules | Seven Grafana-managed rules in the folder Catalog, evaluated every 30 seconds: the shared cache is down, the backplane is down, a removal did not reach every node, the outbox backlog is large, the oldest message is overdue, the outbox has dead-lettered messages, and the outbox numbers are stale. Every gauge of the cache and of the outbox has a rule. Grafana-managed rules need no rule file and no change to the Prometheus of the image, and they evaluate against the data source `prometheus` | The plan says provisioned through Grafana |
| Thresholds | A backlog above 100 for 5 minutes (warning), the oldest due message older than 60 seconds for 2 minutes (critical, because the target of the outbox is under 5 seconds at the 95th percentile), any dead-lettered message at once (critical), a reading older than 120 seconds for a minute (four readings missed), and a breaker open for a minute. They are teaching defaults for a laptop, and WP4.4 sets the real ones under load | A threshold is a decision that a person changes in the file |
| Windows | The two rules of the circuit breakers read `max(max_over_time(gauge[3m]))`, so a breaker that opens for 5 seconds at a time keeps the rule true, and the rule clears about 3 minutes after the last time the breaker was open. The removal rule reads the difference between the counter now and 5 minutes ago, with a missing old value read as zero, because `increase()` misses the first count of a new series | A gauge that flips resets the waiting time of a rule that reads one instant, which the first drill showed: the rule stayed pending for five minutes of outage and never fired |
| No data | A rule with no data is OK, and an error of the evaluation is an error. The rules of the outbox and of the cache do not fire when the API is stopped, because that is a question of availability, which the SLO alerts answer (WP3.7, WP4.4). The reference page says so | A gauge that has not reported must not page a person |
| Notification | The stack has no contact point, so a firing rule shows in Grafana under Alerting. No webhook, address, or token is added | Nothing to leak, and the platform brings Alertmanager and the channels (WP3.7) |
| The test | `ObservabilityProvisioningTests` read the instruments of the code with a meter listener over new instances of the real classes, translate each name as Prometheus stores it, and check that the dashboards and the rules parse, that every series and every label that a query names exists (the labels against the list that the metric tests keep), that no placeholder is left, that every gauge of the cache and of the outbox has a rule, and that the provider reads the folder that Compose mounts. A short list of the instruments of the libraries stands for the series of ASP.NET Core, the runtime, the database, and the cache library, and `TelemetryMetricsTests` prove that the host exports each. Fixtures that each break one rule prove that the rules can fail. The test reads the YAML with YamlDotNet, which the auditors already use, so there is no new package family | The name is the contract between the code and Grafana |
| The live check | `dev compose check` ends with `Dashboards and alerts`: it lists the dashboards and the rules that Grafana loaded, compares them with the files, waits for the first evaluation of each rule, and fails with the error that Grafana gives for a rule that does not evaluate. A syntax error of a query shows there, because the tests do not parse PromQL | Grafana is the only parser that matters |

### Consequences

- Good: a change to a dashboard or to a rule is a pull request, the container cannot change it, and the stack shows the same thing on every machine.
- Good: a renamed metric, a mistyped label, or a gauge without a rule fails the build, and a mistake in a query fails `dev compose check`.
- Good: the rules were proved against a real outage of Valkey, and the proof found the flipping gauge before a person did.
- Bad: a rule with no data is OK, so a name that an update of the image changes makes a panel empty and a rule silent. Mitigation: the inventory says to run `dev compose check` and to look at the names before an update of the image, the test pins the translation to the names that the image stored on 2026-11-30, and the evidence record shows them.
- Bad: the stack has no contact point, so nobody is told. Mitigation: the rules are visible in Grafana, and the platform adds the channels in WP3.7.
- Bad: the rules on the breakers clear about three minutes after the last open breaker, so a short outage is shown for longer than it lasted. Mitigation: the window is a parameter in the file, and a person reads the dashboard for the real duration.
- Neutral: the backplane rule did not fire when the whole server stopped, because its breaker opens when a publish fails and not when the shared cache fails (ADR-0038). The gauge test of the cache proves that rule's input, and a server that refuses the channel makes it read 1.
- Neutral: the incomplete-removal rule stays on while an outage lasts and for five minutes after it, because the outbox repeats the removal and every repeat that fails is counted.

### Confirmation

- `ObservabilityProvisioningTests` run the rules above on the real files and on the fixtures, and each fixture that breaks a rule is refused with that rule's message.
- `Dev.Compose.Tests.ps1` prove each answer of `Dashboards and alerts` (passed, a dashboard missing, a rule that does not evaluate, a rule missing, a rule not evaluated in time, no password, no answer, and an empty folder), and `DevEnvironment.Tests.ps1` prove the three read-only mounts.
- The [evidence record of 2026-11-30](../testing/evidence/2026-11-30-dashboards-and-alerts-run.md) shows the stack up with the files loaded, every query of the dashboards run against the Prometheus of the image, and the drills in which Valkey stopped and started with the rules firing and clearing.

## Pros and cons of the options

### Files, read-only mounts, Grafana-managed rules, and a test over the instruments

- Good: nothing beyond the image and the compose file, and the same files serve the cluster later if the platform loads them as it does here.
- Good: the test needs no running Grafana, so it runs in every build.
- Bad: the test does not parse PromQL, so the live check owns that, and it needs the stack.

### Prometheus rule files in a replaced `prometheus.yaml`

- Good: `promtool check rules` parses the rules without a stack.
- Bad: the image has no Alertmanager configuration, so a firing rule shows only in the Prometheus page, which a developer does not open, and the whole configuration of the image must be copied and kept in step with every update.

### A script that calls the HTTP API of Grafana

- Good: it could run after any start.
- Bad: it needs the admin password in a script and a step that can fail after the start, and the state is in the database of Grafana and not in the file.

### The editor and an export by hand

- Bad: the export drifts from what the editor shows, nothing fails when it does, and a reviewer cannot read a diff of a dashboard that was moved with the mouse.

## Revisit when

- The platform runs Prometheus and Alertmanager in the cluster (WP3.7), and the rules move to its rule files or stay as they are with the channels attached.
- The SLO alerts of WP3.7 and the performance runs of WP4.4 set thresholds from measurements, or the canary analysis reads the same series.
- An update of the otel-lgtm image changes the translation of the names, the version of Grafana, or the provisioning paths.
- The code adds a metric or a label, which needs a panel or a rule and an entry in the metric catalog.
- A person wants the alerts to reach a channel in the Compose stack.

## Further reading

- [grafana/docker-otel-lgtm: add custom dashboards](https://github.com/grafana/docker-otel-lgtm#add-custom-dashboards): the provisioning mounts of the image (checked 2026-11-30)
- [Grafana: provision alert rules with files](https://grafana.com/docs/grafana/latest/alerting/set-up/provision-alerting-resources/file-provisioning/): the format of the rule file (checked 2026-11-30)
- [Grafana: provision dashboards](https://grafana.com/docs/grafana/latest/administration/provisioning/#dashboards): the provider and its options (checked 2026-11-30)
- [Prometheus: OTLP translation](https://prometheus.io/docs/guides/opentelemetry/): how the names and the labels are translated (checked 2026-11-30)
