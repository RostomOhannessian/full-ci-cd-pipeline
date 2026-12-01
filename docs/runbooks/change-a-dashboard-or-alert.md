---
title: "Runbook: Change a dashboard or an alert rule"
description: "Change a Grafana dashboard or an alert rule of the Compose stack as a file, prove that it still reads only what the code exports, make Grafana load it, check the result, and roll the change back."
audience: [maintainers, contributors]
tools: [otel-lgtm, grafana, prometheus, docker-compose, dev-command]
introduced: "phase-1"
last-verified: 2026-11-30
owner: "@RostomOhannessian"
---

# Runbook: Change a dashboard or an alert rule

## When to use this

Use it when a pull request changes a file of `observability/grafana`: a new panel, a different threshold, a new rule, or a metric that the code renamed or added. The dashboards and the rules are files, and the container cannot change them
([ADR-0044](../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md), [the observability reference](../reference/observability.md)).

## Impact and risk

- **Blast radius:** the Grafana of the local Compose stack, and the build, because a test reads the files. Nothing outside the developer machine changes, and no data is touched.
- **Reversible:** yes. The change is a revert of the pull request and a restart of Grafana.
- **Needs confirmation from:** the security review that the blast-radius map asks for on `observability/**`. A change to a threshold is a decision of the maintainer.

## Before you start

- Docker running and the stack up: `./dev compose up`. On Windows, use `./dev.cmd` where this page says `./dev`.
- If a metric is new, it exists in the code and in the metric catalog of [the observability reference](../reference/observability.md#the-metric-catalog). Prometheus stores it under a translated name that the catalog shows.

## Procedure

1. Edit the file. A dashboard is a JSON file named after its `uid` in `observability/grafana/dashboards`, and the rules are in `observability/grafana/provisioning/catalog-alerts.yaml`. Read the series and the labels from the catalog, and keep `service_name="$service"` in a panel.

2. Run the tests that read the files. They fail on a series or a label that the code does not export, on a placeholder, and on a gauge of the cache or of the outbox without a rule.

   ```bash illustrative
   dotnet test --project tests/Catalog.Api.Tests/Catalog.Api.Tests.csproj --configuration Release -- --filter-class "*ObservabilityProvisioningTests"
   ```

   Expected output: every test passes. A failure names the file, the panel or the rule, and the series or the label.

3. Make Grafana load the change. The dashboards reload by themselves within 30 seconds. Grafana reads the rule file only when it starts, so after a change to a rule restart the stack.

   ```bash illustrative
   ./dev compose down
   ./dev compose up
   ```

4. Ask Grafana whether the files loaded and every rule evaluates.

   ```bash illustrative
   ./dev compose check
   ```

   Expected output: the last line before the total is `[ok] Dashboards and alerts: Grafana loaded 2 dashboards and 7 alert rules, and every rule evaluates without an error`, with the counts of your change. If a rule does not evaluate, the line shows the error that Grafana gives, for example a parse error with its position.

## Verify

- Open `http://localhost:3000`, sign in as `admin` with `GRAFANA_ADMIN_PASSWORD` from `.env`, and open the folder Catalog. A new panel shows data once the API runs and sends its telemetry, and a panel of a failure shows no data until the first failure.
- For a new rule, stop the cause on purpose and watch the rule move from normal to pending and firing under Alerting. The drill of [the evidence record](../testing/evidence/2026-11-30-dashboards-and-alerts-run.md) stops Valkey for the rules of the cache.

## Roll back

Revert the pull request and restart the stack with `./dev compose down` and `./dev compose up`. Grafana keeps nothing of its own, because the stack has no volume for it, so a restart returns it to what the files say. The state of a firing rule is lost on a restart, which is harmless, because the rule evaluates again within 30 seconds.

## After the procedure

- Write an ADR when a decision changed, for example a threshold or a window, and update the table of the rules in [the observability reference](../reference/observability.md#the-alert-rules).
- Add a line to the CHANGELOG under Unreleased.

## Rehearsal log

| Date | Who | Environment | Result | Changes made to this runbook |
| --- | --- | --- | --- | --- |
| 2026-11-30 | @RostomOhannessian with an AI pair | Windows, Docker Desktop, the `api` profile | Pass: one query of a rule was broken, `./dev compose check` failed with the parse error of Grafana, and the file was restored and checked again (see [the evidence record](../testing/evidence/2026-11-30-dashboards-and-alerts-run.md#the-check-of-the-stack)). Steps 1 and 2 ran in the Linux SDK image, because the host had only the SDK 11 | First version |
