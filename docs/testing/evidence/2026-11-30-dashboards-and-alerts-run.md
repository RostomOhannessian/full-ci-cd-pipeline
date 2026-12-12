---
title: "Evidence record: the dashboards and the alert rules of the Compose stack (2026-11-30)"
description: "A dated record of the second pull request of WP1.11: what ran where, how Grafana loaded the provisioned files, the names that Prometheus stored, every query of the dashboards run against live data, two drills in which Valkey stopped and started, the findings that changed the rules, and what the runs did not show."
type: evidence-record
date: 2026-11-30
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Evidence record: the dashboards and the alert rules of the Compose stack (2026-11-30)

This record is the evidence for the second pull request of WP1.11 (Observability): the two dashboards and the seven alert rules in `observability/grafana`, the three read-only mounts of `compose.yaml`, the check `Dashboards and alerts` of `dev compose check`, and the tests that keep the files true to the meters of the code
([ADR-0044](../../adr/0044-dashboards-and-alerts-as-code-for-the-compose-stack.md), [the observability reference](../../reference/observability.md)). It continues [the record of the first pull request](2026-11-04-observability-run.md). It says what ran where, so a reader can tell which host proved which claim.

## What ran where

The Windows host had only the .NET SDK 11.0.100 on 2026-11-30, and `global.json` pins 10.0.401, so no `dotnet` command of the repository could run natively. No host setting was changed. Every .NET step ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by its digest in `tools/lint/compose.yaml`),
and the PowerShell steps ran natively with the PowerShell 7 of the host.

| Where | Command | What it ran | Result |
| --- | --- | --- | --- |
| Linux SDK image | `dotnet restore ProductCatalog.slnx` without the locked mode, in a scratch copy | The restore that adds the YamlDotNet reference of the Api tests | One lock file changed, `tests/Catalog.Api.Tests/packages.lock.json`, by the entry of YamlDotNet 18.1.0 (6 lines), and it was copied back |
| Windows, Docker Desktop 29.9.2 | `docker compose up --detach --wait` with the arguments that `dev compose up` uses, because the shim needs the SDK | The four services of the stack with the new mounts | All four healthy. Grafana 13.2.2 |
| Windows, Docker Desktop | The Api built in the Linux SDK image (`dotnet publish`, scratch) and run with `dotnet Catalog.Api.dll` on the 10.0.15 runtime of the host, after `dotnet ef database update` in the same image against the SQL Server container | A real API against the real stack, with `OTEL_METRIC_EXPORT_INTERVAL=5000` so that the series appear within seconds | Migrations applied, readiness 200, 6 products and 180 reads made, then the drills below. The publish was a scratch folder under `TestResults`, which was deleted, and it was never committed |
| Windows | `pwsh -NoProfile -File scripts/dev.ps1 compose check` | The six checks of the stack, the last one being new | 6 ok, 0 failed (see "The check of the stack") |

The results of the test projects, the lints, and the governance commands are in the section "The gates", at the end.

## How Grafana loaded the files

| Question | Answer |
| --- | --- |
| Did the container find the files? | Yes. `/api/search` listed the dashboards `catalog-api` and `catalog-cache-outbox` in the folder Catalog, next to the three dashboards that the image ships, and `/api/v1/provisioning/alert-rules` listed the seven rules with their `for` and `noDataState` |
| Do the rules evaluate? | After the first evaluation `/api/prometheus/grafana/api/v1/rules` gave `health=ok` and an empty `lastError` for all seven, with no data, because the API had not run yet |
| Which names did Prometheus store? | The names that `MetricDefinition.PrometheusName` computes, for every metric that the API exported: for example `catalog_outbox_oldest_pending_age_seconds`, `catalog_cache_requests_total`, `catalog_usecase_duration_seconds_bucket`, `dotnet_process_memory_working_set_bytes`, `dotnet_gc_collections_total`, and `fusioncache_cache_hit_total`. The counters that had not counted had no series, as expected |
| Which labels did the series have? | The labels of the code with the dots as underscores, plus `service_name`, `service_instance_id`, `job`, and `instance`. The label of the garbage collections is `gc_heap_generation` (see the findings) |
| Do the Loki and Tempo panels have data? | Yes. Loki returned the log records of `catalog-api` with the labels `trace_id` and `span_id`, and a TraceQL search of `{ resource.service.name = "catalog-api" }` returned traces. The search for traces with an error returned none, because no request had failed |

## Every query of the dashboards, against live data

After the drills, all 38 Prometheus queries of the 34 panels were run through the data source proxy of Grafana, with `service` set to `catalog-api`. **33 returned data.** The five that did not are counters of a failure that did not happen: the credential rotations and the pool clears (two queries, because no rotation was due), one of the two counters of the cache (the faults that a read absorbed, and the serialization errors),
and the failed and dead-lettered messages of the outbox (two queries). Before the drills the same run gave 30 of 38. The three queries that gained data are the circuit breaker changes and one counter of the cache, which the outage made count, and the share of 5xx answers, which was changed as the findings say, so that it shows 0 percent and not no data when nothing fails.

## The drills

Both drills stopped the Valkey container with `docker compose stop valkey` while the API on the host answered requests, and started it again. Each round of the loop sent 10 reads of a page of products and one create of a product, with a new token and a new idempotency key. The timings are from one machine, with a metric export every 5 seconds.

### Drill 1: the first design of the rules

The two rules of the breakers read one instant, `max(catalog_cache_shared_down)`, with a waiting time of one minute.

| Time (from the start) | Gauge of the shared cache | Rule of the shared cache | Rule of the removals |
| --- | --- | --- | --- |
| +0 s | 0 | normal | normal |
| +11 s | Valkey stopped | | |
| +39 s | 1 | pending | firing (first read) |
| +74 s | 0 | pending | firing |
| +113 s | 1 | pending | firing |
| +151 s | 0 | **normal** | firing |
| +186 s | 1 | pending | firing |
| +293 s | 1 | pending | firing |
| +304 s | Valkey started | | |
| +642 s | 0 | normal | cleared |

Over five minutes of outage the rule of the shared cache never reached firing, because the breaker opens for 5 seconds at a time and tries again, so the gauge flips, and one reading of 0 at the moment of an evaluation resets the waiting time. The rule of the removals was firing at the first read, at +39 s, and cleared at +642 s, which is five minutes after the last removal that was counted.

### Drill 2: the rules over a window of three minutes

The two rules of the breakers now read `max(max_over_time(gauge[3m]))`. The stack was restarted so that Grafana read the new file, and the rules were checked through the API of Grafana before the drill (`for` was 1 minute, and the expression was the new one).

| Time (from the start) | Gauge of the shared cache | Rule of the shared cache | Rule of the removals | Removals counted as incomplete |
| --- | --- | --- | --- | --- |
| +0 s | 0 | normal | normal | 258 |
| +9 s | Valkey stopped | | | |
| +25 s | 0 | pending | firing | 272 |
| +70 s | 1 | pending | firing | 316 |
| +93 s | 1 | **firing** | firing | 342 |
| +139 s | 0 | **firing** | firing | 398 |
| +175 s | Valkey started | | | 430 to 444 |
| +330 s | 0 | firing | firing | 444 |
| +389 s | 0 | **normal** | firing | 444 |
| +448 s | 0 | normal | firing | 444 |
| 22:41:59 | 0 | normal | normal | 444 |

- The rule of the shared cache fired 93 seconds after Valkey stopped, stayed firing through the flips of the gauge, and cleared about 3.5 minutes after Valkey started, which is the window of three minutes after the last open breaker.
- The rule of the removals fired at once, because the writes of the loop could not reach Valkey, and 186 removals were counted as incomplete between the start of the drill and a few seconds after Valkey was back (258 to 444). The count stopped there, because the outbox repeated the removals and they completed. The rule was still firing at +448 s and was clear when it was read next, at 22:41:59, which is after the five minutes of its window.
- **The API answered every request.** During the whole drill, 440 reads answered 200 and 44 creates answered 201, with no other status. During the outage alone it was 140 reads and 14 creates.
- The gauge of the backplane stayed 0 for the whole drill (`max_over_time` over ten minutes was 0), so the rule of the backplane did not fire. This is what ADR-0038 recorded on 2026-11-03: the breaker of the backplane opens when a publish fails and not when the whole server stops.
- The other four rules (the backlog, the oldest message, the dead letters, and the age of the reading) stayed normal with `health=ok` for the whole drill.

## The check of the stack

`pwsh -NoProfile -File scripts/dev.ps1 compose check` with the stack healthy:

```text
[ok  ] Containers: sqlserver, valkey, keycloak, otel-lgtm are running and healthy.
[ok  ] SQL Server: Login works and 127.0.0.1:1433 accepts connections (16.0.4295.3 Developer Edition (64-bit)).
[ok  ] Valkey ACL: The default user is off, and the application user reaches only its own keys and channels with the measured command set.
[ok  ] Keycloak realm: Issuer http://localhost:8180/realms/catalog, aud=catalog-api, client scopes follow each client, and the demo users get only their roles.
[ok  ] Telemetry: Grafana is healthy and the OTLP HTTP endpoint accepts a trace export.
[ok  ] Dashboards and alerts: Grafana loaded 2 dashboards and 7 alert rules, and every rule evaluates without an error.

compose check: 6 ok, 0 warning(s), 0 failure(s)
```

To show that the check can fail, one query of the file of the rules was broken for a moment (a missing parenthesis in the rule of the backlog), Grafana was restarted, and the check gave exit code 1 with the error of Grafana, and the file was restored and checked again with 6 ok:

```text
[fail] Dashboards and alerts: The alert rule catalog-outbox-backlog does not evaluate: [sse.dataQueryError] failed to execute query [A]: bad_data: invalid parameter "query": 1:27: parse error: unclosed left parenthesis
```

## Findings

- **A gauge that flips resets the waiting time of a rule.** Drill 1 showed that a rule that reads one instant of the gauge of a circuit breaker does not fire during a real outage. ADR-0044 records the window of three minutes, and drill 2 proves it. The tests could not have found this, because it needs a breaker that opens and closes while a rule evaluates.
- **A label that no series has still returns data.** The first draft of the panel of the garbage collections grouped by `dotnet_gc_heap_generation`, and the query returned one series with no label, so it looked fine. The real label is `gc_heap_generation`, which the listing of the labels showed. The provisioning tests now fail on a label that is not in the list of the metric tests, and a fixture proves it with this very name.
- **The panel of the 5xx share had no data when nothing failed**, because the numerator has no series before the first failure. It now reads `(sum(rate(5xx)) or vector(0)) / sum(rate(all))`.
- **Grafana reads the file of the rules only when it starts.** The dashboards reload every 30 seconds, but a changed rule needs a restart, so the hint of the check says `./dev compose down` and `./dev compose up`, and the reference page says it.
- **The Api test assembly needs the Docker socket for every run**, because an assembly fixture starts SQL Server, so the provisioning tests ran in the Linux image with the socket mounted, as the `linux-tests` service does.
- **A requirement note is a plain YAML scalar, and a colon followed by a space breaks it.** `governance trace` failed on two notes of `requirements.yaml` with "invalid YAML", and the notes were reworded.
- **A restart returned before the server listened.** The first hosted run failed `CacheOutageTests.The_node_recovers_by_itself_when_valkey_returns_and_stores_in_the_shared_cache_and_confirms_removals_again` in `ValkeyServer.ConnectAdminAsync`, which the test calls right after `ValkeyServer.RestartAsync`, with "It was not possible to connect to the redis server(s)". Rerunning the failed job gave the same failure, so it was not a one-time accident. The test is from WP1.9 and this pull request does not touch the code or the cache, and the same suite passed on the hosted runner for the first pull request. Testcontainers decides that a restarted container is ready when the readiness line is in the log since the last stop, and Docker takes that time in whole seconds, so a server that stops within a second of its first readiness line can match the old line (not proven, because the refusal did not reproduce on the Docker Desktop host in six runs of the class, three with the change and three without it). `RestartAsync` now polls with the bound of `Poll` until an admin connection succeeds, which holds whatever the cause was, and `A_server_that_started_again_accepts_a_connection_as_soon_as_the_restart_returns` restarts the server three times and connects at once. The change is in the tests of the Infrastructure project only, and the hosted run of the pull request is the proof, as the last bullet under "Limits" says.
- **The Dev Container job had not run the cache outage tests, and it found a host name that a stopped server does not have.** The job ran on the first pull request of WP1.9, but `CacheOutageTests` came with the second (pull request 44), which touched none of the paths that start the job. Inside a container, Testcontainers answers `Hostname` with the gateway of the network of the container, which a stopped container does not have, so `A_node_that_starts_while_valkey_is_down_serves_every_read_from_the_loader_and_joins_the_cache_when_the_server_appears`, which builds its settings after it stopped the server, got an empty host and failed with "The Valkey settings are not valid" on both runs of the job `Dev Container onboarding`. A script that started a container from inside a container on the Docker Desktop host printed `172.17.0.1` while it ran and an empty answer after the stop (Testcontainers 4.15.0). `ValkeyServer` now reads `Host` while the server runs, and the restart test asserts that a stopped server still has one. The Docker Desktop host does not reproduce the failure when the tests run in a container, because Ryuk and the connection through the gateway do not work there, so the Dev Container job is the proof.
- **A span of the beta EF Core instrumentation can stay open, and the test followed parents only through exported spans.** Once in the job `Dev Container onboarding`, `A_write_is_one_trace_that_reaches_the_transaction_and_the_immediate_delivery_of_the_outbox` failed because a statement span had a parent span of the same instrumentation that had not stopped (`IsStopped` was false after the request ended), so it was never exported, and `IsDescendant` looked for it in the exported spans only. The test now follows the parent that the span holds. The cause inside the instrumentation (ADR-0043 pins it at the beta) was not found, it did not reproduce in the other runs, and it is a reason to watch the beta before WP4.4 measures the overhead.

## Limits

- Nobody looked at the dashboards in a browser. The sign-in needs the local password of Grafana, which was not typed into a tool, so every panel was checked through Grafana: the files loaded without an error, and each query was run through the data source proxy. The layout and the colors were not seen.
- The rules of the backplane, the backlog, the oldest message, the dead letters, and the age of the reading did not fire in the drills. They loaded and evaluated with `health=ok`, and their input gauges are proven by `OutboxTelemetryTests` and `CacheOutageTests`. A rule that fires on a dead letter or on a backplane that refuses the channel is proved by the loading and the check, and not by a run.
- The drills used an export every 5 seconds. With the default of 60 seconds a rule needs up to a minute longer to see a change, and the window of three minutes holds at least three samples.
- The stack has no contact point, so a firing rule shows only in Grafana.
- The thresholds are teaching defaults. The performance proof of the series and of the overhead belongs to WP4.4, and the alerts that page a person belong to WP3.7.
- The API of the drills was a scratch publish of the Linux image, run on the 10.0.15 runtime of the host. It was deleted, and no publish output of this record was committed or shipped. The Windows runtime files of SqlClient that a portable publish copies are why it was not kept.
- Timings are single samples from one machine.
- The first hosted run of this pull request failed two jobs, `Build and test` and `Dev Container onboarding`, and the findings above explain each failure. The checks of the final commit are in the description of the pull request and in the section "The hosted run of the merged commit", which was added after the merge.

## The gates

Every .NET command ran in the pinned Linux SDK image, over a scratch copy of the repository (the host has no SDK 10.0.401), with the locked restore (`CI=true`) except where a line says otherwise. The PowerShell and the container lint steps ran on the Windows host with Docker Desktop. The first column names where each command ran.

| Where | Command | Result |
| --- | --- | --- |
| Linux | `docker compose -f tools/lint/compose.yaml run --rm linux-tests` (locked restore, Release build with warnings as errors, every test project with `--coverage`) | 2,319 passed and 0 failed: Api 426, Application 277, Architecture 151, Contract 113, Domain 173, Infrastructure 290, Documentation auditor 265, Governance auditor 624. The run was repeated after the change that the finding "A restart returned before the server listened" describes, and the first run of this table (2,318 passed) was the same suite without its one new test |
| Linux | `pwsh -NoProfile -File tools/ci/Test-CoverageThresholds.ps1 -CoverageFile 'TestResults/*.cobertura.xml'` | Passed. Application 99.54% line and 99.58% branch, Domain 99.63% line and 98.41% branch, solution 97.44% (3,580 of 3,674 lines). No threshold was lowered |
| Linux | `dotnet format whitespace`, then `dotnet format ProductCatalog.slnx --verify-no-changes --no-restore` | Exit 0, no file changed |
| Linux | `dotnet nuget-license -i ProductCatalog.slnx -t -a governance/policies/license-policy.json -override governance/policies/license-overrides.json -err` | Exit 0. The one new package, YamlDotNet 18.1.0, is MIT and is used by a test project only |
| Windows | `pwsh -NoProfile -File scripts/Invoke-ScriptTests.ps1` | 360 passed, 0 failed, 1 skipped. PSScriptAnalyzer found nothing in `scripts` and `tools/ci` |
| Windows | `docker compose -f tools/lint/compose.yaml run --rm markdownlint`, `links`, `spelling`, `diagrams` | All four passed. The diagrams service checked 27 Mermaid files, 0 failed |
| Windows | `docker compose -f tools/lint/compose.yaml run --rm secrets` and `secrets-worktree` (after deleting `_site` and `.docfx`) | Both passed: no leaks in 148 commits, and none in the 352 MB of the working tree |
| Linux | `pwsh -NoProfile -File tools/ci/Invoke-DocFx.ps1 -Command metadata`, then `-Command build` | Both passed with no warning and no error |
| Linux | `dotnet publish src/Catalog.Api/Catalog.Api.csproj --configuration Release -r linux-x64 --self-contained false`, then `pwsh -NoProfile -File tools/ci/Test-NoWindowsNativeRuntime.ps1 -Path <publish output>`, in a scratch copy and without the locked mode | Passed: the folder holds no native Windows runtime of `Microsoft.Data.SqlClient.SNI.runtime`. The publish rewrote lock files in the scratch copy only, so no lock file of the branch changed |
| Linux, with `.git` | `governance status validate`, `status render --check`, `usage validate`, `usage render --check`, `trace --check` | All passed with 0 warnings |
| Linux, with `.git` | `governance security --base origin/phase/1-api-core` and `blast-radius --base origin/phase/1-api-core` | Both passed with 0 warnings. The blast radius is the layers Build, Tests, and Tooling, the flags `container-change`, `dependency-change`, and `policy-change`, and the reviews `codeowners` and `security-review`. The jobs it lists include `devcontainer`, which only the hosted run can execute |
| Linux | `dotnet run --project tools/Documentation.Auditor -- audit` | Passed with 0 warnings and 18 notes, all of them tool pages owed by later work packages |

Two things were not run on this machine. The `devcontainer` job builds the Dev Container and runs the unit tests and lab 1 in it, and its `compose check` now has six checks and waits up to 90 seconds for the first evaluation of the rules, so the hosted run is the proof of it. The first two runs of that job, both on the first push, failed in the install of the Docker-in-Docker feature, with "no properly formatted checksum lines found" for the checksum of `docker-compose` 5.8.1, which downloaded and verified without a problem on this machine, so it was a transient failure of the runner or the download and not a change of this pull request. The next two runs, on the second push, got past the install and failed in the unit tests (see the findings), so none had reached the lab when this record was first written. The `contract-lint` and the served-contract conformance step did not apply, because no contract and no endpoint changed.

## The hosted run of the merged commit

Added on 2026-12-01, after the merge of pull request 53 as `f836e15`. Every job of the final commit of the pull request (`fb6ecc3`) passed on the hosted runners, and `External links` was skipped by design. `Build and test` ran the suite on Linux in 3 minutes 2 seconds. `Dev Container onboarding` ran in 5 minutes 32 seconds and, in a fresh Dev Container with its own Docker engine, ran the unit tests of every project and then lab 1 end to end, which printed:

```text
[ok  ] Dashboards and alerts: Grafana loaded 2 dashboards and 7 alert rules, and every rule evaluates without an error.
quick start: 6 ok, 0 warning(s), 0 failure(s)
```

That is the one proof that this machine could not give: the provisioned files load and every rule evaluates in a stack that started from nothing inside the Dev Container (checked 2026-12-01). The squash commit has the noreply address of the maintainer as its author and `noreply@github.com` as its committer.
