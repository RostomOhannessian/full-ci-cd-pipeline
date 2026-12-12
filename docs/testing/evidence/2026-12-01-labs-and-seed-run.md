---
title: "Evidence record: the representative flow, the seed command, and the labs (2026-12-01)"
description: "A dated record of the second pull request of WP1.13: what ran where, the end-to-end flow test and the seed tests, the transcripts of the seed command and of each lab as it ran on a real stack, the findings, and what the run did not show."
type: evidence-record
date: 2026-12-01
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Evidence record: the representative flow, the seed command, and the labs (2026-12-01)

This record is the evidence for the second pull request of WP1.13 (Learning content and phase exit): the end-to-end flow test `RepresentativeFlowTests` (`REQ-API-008`), the seed command and its tests (`REQ-DATA-007`, [ADR-0048](../../adr/0048-seed-through-the-api-and-scripted-labs.md)), and
Labs 2 to 8 with the scripts that run them (`REQ-DOC-006`, and the labs that `REQ-API-008` names). It continues [the record of WP1.12](2026-12-01-test-plan-evaluator-run.md).

## What ran where

The Windows host had only the .NET SDK 11.0.100, and `global.json` pins 10.0.401, so no `dotnet` command of the repository runs natively there. Every .NET step ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by the digest in `tools/lint/compose.yaml`), in a scratch copy of the repository inside a container with `.git` kept, with the Docker socket mounted for Testcontainers. The lint services, the Pester tests, `./dev`, and the lab scripts ran on the Windows host with PowerShell 7.7 and Docker Desktop. No host setting was changed.

| Where | Command | Result |
| --- | --- | --- |
| Linux SDK image | `dotnet test --solution ProductCatalog.slnx --configuration Release --coverage ...` | See "The full suite" below |
| Windows | `pwsh -NoProfile -File scripts/Invoke-ScriptTests.ps1` | 378 passed, 0 failed, 1 skipped, and the analyzer found no problem |
| Windows | `pwsh -NoProfile -File scripts/Invoke-ScriptTests.ps1 -Path docs/labs/scripts` | The analyzer found no problem in the lab scripts (they hold no Pester test) |

## The full suite

In the Linux image, with the locked restore (`CI=true`), a Release build with warnings as errors, `dotnet format whitespace` and `dotnet format --verify-no-changes`, the whole solution tested with coverage, the coverage thresholds, and `dotnet nuget-license`:
**2,521 tests passed, 0 failed, 0 skipped** (2,518 before this pull request, and the three new .NET tests are the flow, the seed, and the migration tests). The solution covers 97.44 percent of its lines (3,580 of 3,674), the coverage gate passed, and the format and license gates passed. The suite ran in 1 minute 40 seconds after the build (checked 2026-12-01).
The two tests of the documentation auditor and the one of the governance auditor that read the real repository passed with the new pages, the empty owed list, and the regenerated report.

## The flow test and the seed tests

`RepresentativeFlowTests` runs the exit-gate flow over the real API. A database of its own is created and migrated with the migrations that ship, and two API hosts start over it with one Valkey server and one cache environment. A category and a product are created on the first host (201, and two outbox rows), the test waits until the outbox has delivered both messages and left receipts,
a read on the second host fills the cache (a probe with a loader that fails never runs for the key, on either host), a change on the first host (PUT with `If-Match`) removes the entry of the second host, and the second host then serves the new name, price, and `ETag`, from the database first and from the cache after that. It ran five times in a row in the Linux image, each in about 12 seconds, without a failure.

`SeedDataTests` sends `scripts/seed/demo-catalog.json` (3 categories and 9 products) to the real API with the requests and the keys of `dev seed`, twice. The first run answers 201 for all 12 items, the second replays the same identifiers, the lists hold 3 and 9 items, and the outbox holds 12 rows, one for each created item, which only the command path writes.
`MigrationTests` shows that a database that the migrations built holds no row in any table, and that no migration file contains `InsertData`, `UpdateData`, or `INSERT INTO`. The Pester tests of `Dev.Seed.psm1` prove the guard (an address that is not this machine is refused, and nothing is sent), the keys, the reading of the file, and the handling of a `409`.

## The seed command, as it ran

The stack and two nodes of the API were up (see "How the labs ran"), and the command ran from the Windows host:

```text
> pwsh -NoProfile -File scripts/dev.ps1 seed
[ok  ] seed: 12 created or replayed, 0 already there, 0 failed.
> pwsh -NoProfile -File scripts/dev.ps1 seed
[ok  ] seed: 12 created or replayed, 0 already there, 0 failed.
> pwsh -NoProfile -File scripts/dev.ps1 seed --api-url https://catalog.example.com
[fail] seed: 'https://catalog.example.com' is not this machine. Demonstration data is created on a local stack only, and the production overlay is never seeded.
exit=1
```

A request to the list of products afterwards showed 9 products with a SKU that starts with `DEMO-`, so the second run created no duplicate.

## How the labs ran

All eight labs ran at least once for real. They ran on a stack that `./dev lab 1 setup` started on the Windows host (SQL Server 2022 Developer, Valkey, Keycloak 26.8.0, and `grafana/otel-lgtm`).

| Lab | Where it ran | What ran | Result |
| --- | --- | --- | --- |
| 1 | Windows, `./dev lab 1 setup` and `run` | The real scripts | `quick start: 6 ok, 0 warning(s), 0 failure(s)`, the claims of the token, and the roles of the three users |
| 2 | Linux SDK image | `setup`, `run`, `cleanup` with `dotnet pwsh`, with `CI` unset (a locked restore would stop at the added reference) | 151 architecture tests passed, and after the reference the one test `Every_production_project_follows_the_layer_reference_policy` failed with `Catalog.Contracts must not reference Catalog.Domain`. The cleanup restored the project file |
| 3 to 7 | Windows host for the `run` action, the API in the Linux image | `./dev lab N run` on the host against two nodes of the API that ran in Linux containers on the Compose network (see the note below) | Each lab printed the observations that its page states. Transcripts follow |
| 8 | Linux SDK image, in the scratch copy | `setup` (the dirty-tree guard and the build), `run`, `cleanup` | `exit code 1` and `error [destructive-migration]` for the dropped column, then `exit code 0` and the warning that names the ADR. The cleanup deleted the branch |

**What the harness changed, and what it did not.** The `setup` action of Labs 3 to 7 builds the API with `dotnet` and starts it as a process, and the host has no SDK 10.0.401. A harness outside the repository did the same two steps in Linux: it applied the migrations with the same command as the script (`dotnet tool run dotnet-ef database update --connection ...`, which printed both migrations and `Done.`),
and it ran two nodes of the API from the Release build in containers on the Compose network, with the settings that the script sets (the ports 8080 and 8090, the two passwords from `.env`, the OTLP address of the stack, and a metric interval of 5 seconds). A forwarder inside the network namespace answered `localhost:8180` for the issuer, because the container cannot reach Keycloak at the issuer address of the host.
The `setup` and `cleanup` actions of Labs 3 to 7 as written (the `dotnet build` and the `Start-Process` of the API) did not run on this machine. They are short, and the `run` actions and Lab 1 are the ones that the pages teach.

### Lab 3 (the outbox)

```text
POST /api/v1/categories -> 201
POST /api/v1/products -> 201, location http://127.0.0.1:8080/api/v1/products/<id>, etag "<etag>"
EventType      Status  Attempts  Delivered
ProductCreated Done    1         done
CategoryCreated Done   1         done
rows not yet delivered: 0
receipts of handlers: 4
GET <location> -> 200, etag "<etag>", name 'Lab keyboard'
POST with an unknown category -> 400 One or more validation errors occurred.; outbox rows 4 before, 4 after
POST while Valkey is down -> 201: the commit does not depend on the cache
ProductCreated Pending 2 CacheInvalidationIncompleteException
after Valkey returned, rows not yet delivered: 0
ProductCreated Done 2
```

### Lab 4 (two nodes)

```text
node A created the product -> 201
keys in Valkey before any read: # Keyspace db0:keys=4,expires=4,avg_ttl=595524
node B read -> 200, name 'Before'
keys in Valkey after the read: # Keyspace db0:keys=5,expires=5,avg_ttl=593254
node B read with Valkey stopped -> 200, name 'Before'
node A changed the product -> 200
node B shows 'After' with the new etag after 17 ms
```

### Labs 5 and 6 (concurrency and idempotency)

```text
PUT without If-Match -> 428 An If-Match header is required.
PUT with If-Match "<etag one>" -> 200, new etag "<etag two>"
PUT with the stale If-Match "<etag one>" -> 412 The resource has changed.   (the product is still 'Version two')
GET with If-None-Match "<etag two>" -> 304, body length 0
the retry with the old ETag -> 412

first send -> 201, id 01a23509-c121-71ef-bb5e-78ca72938958
second send -> 201, the same id and etag; products with this SKU in the database: 1
same key, other body -> 422 The Idempotency-Key was used with a different request.
no key -> 400 An Idempotency-Key header is required.   a key without quotes -> 400 (the same title)
synthetic-shopper (catalog-reader) with the same request and key -> 403
```

### Lab 7 (the trace)

```text
POST /api/v1/categories with trace 070ae1d106df6fc0d95a73ebd6abefd7 -> 201
GET /api/v1/products without a token -> 401, traceId in the body: 070ae1d106df6fc0d95a73ebd6abefd7 (the same trace: True)
spans in the trace: 20 (the endpoints, CreateCategory, INSERT catalog.IdempotencyRecords, set to cache, remove from cache by tag,
                        publish to backplane, HMSET, EXPIRE, PUBLISH, outbox.handle, ...)
log records with this trace identifier: 2 (SetAsync and RemoveByTagAsync calls of the cache library)
```

## Findings

- **The rows of the outbox are already `Done` when a learner looks.** The first version of Lab 3 expected `Pending` rows. The in-process dispatch and the processor are fast, so the lab now shows the outbox working in the failure that it exists for: with Valkey stopped, the newest row is `Pending` with `Attempts` 2 and `CacheInvalidationIncompleteException`, and it reaches `Done` after Valkey returns.
- **A removal by tag expires entries that are older than the removal.** The flow test keeps the clocks of both hosts equal and moves them on before each step, so a fill is always newer than the removal before it. Without that, an entry that the second host fills at the same instant as a removal would count as removed. The rule is in the comment of `Tick` in the test.
- **The first run of Lab 7 needed a way to authenticate to Grafana without `-AllowUnencryptedAuthentication`,** which the script analyzer flags. The lab sends the administrator password of `.env` as a basic authorization header to `127.0.0.1` only.
- **The inventory notes of four tools were stale or wrong** (the number of workflows, the coverage file that was empty until WP1.6, the users of the Linux SDK image, and the parallelism attribute of xUnit v3), and the pull requests of WP1.13 corrected them.
- **`docs/testing/strategy.md` and the notes of `REQ-DOM-005` still describe suites and work that later work packages delivered.** The test-plan update of the third pull request corrects both.

## What the run did not show

- **The `setup` and `cleanup` actions of Labs 3 to 7 as written.** The host has no .NET SDK 10.0.401, and the Dev Container job does not run these labs. A maintainer with the SDK, or a job of CI, should run `./dev lab 3 setup` once.
- **Labs on Linux, macOS, or in the Dev Container.** Everything above ran on Windows with Docker Desktop and the Linux image.
- **A reader.** The labs are checked against their own scripts and a real stack, and not against a learner. `REQ-DOC-006` lists `manual` as a mode, and a first learner who runs them is the proof of that mode.
- **The Valkey ACL patterns of plan section 8.5.** Lab 4 uses the narrowed ACL of [ADR-0038](../../adr/0038-catalog-cache-adapter-and-valkey-connection.md), and the plan text is still an open decision of the maintainer.
