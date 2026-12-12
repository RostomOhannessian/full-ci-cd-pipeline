---
title: "Testing pyramid and determinism"
description: "How the repository's test suites are layered from fast unit tests to real-container integration tests, why I/O is tested against real SQL Server, Valkey, and Keycloak, what makes a test deterministic, and how coverage and mutation score are used."
type: explanation
audience: [learners, contributors]
tools: [testcontainers-dotnet, cscheck, stryker-net, awesomeassertions, archunitnet]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Testing pyramid and determinism

A test that fails sometimes teaches a team to rerun and ignore. A suite that mocks every database call passes while the real database refuses the migration. Both failures have the same root: the tests do not describe what the system does. This repository answers with two rules. Use the most realistic dependency that is still fast enough, and make every result the same on every host and every rerun, or delete the test ([the testing strategy](../testing/strategy.md)). This page explains the layers, the use of real containers, and the techniques that remove nondeterminism.

## The idea

The pyramid is a rule about cost. A test that involves more real parts is more realistic and slower, so there are many cheap tests at the bottom and few expensive ones above. Realism matters most where a fake would lie: a mocked repository cannot show that SQL Server rejects a duplicate in a filtered unique index.

Eight .NET test projects exist in `tests` (counted 2026-12-01), plus Pester tests for the scripts and the CI helpers.

| Layer | Project | Real parts | What it proves |
| --- | --- | --- | --- |
| Unit | `Catalog.Domain.Tests` | None | The rules of the model, with example tests that use AwesomeAssertions and CsCheck properties ([Aggregates and invariants](aggregates-and-invariants.md)) |
| Unit | `Catalog.Application.Tests` | None; fakes and an in-memory catalog | The chain of decorators and the use cases ([CQRS with decorators](cqrs-with-decorators.md)) |
| Architecture | `Catalog.Architecture.Tests` | Reads assemblies and project files, never runs production code | The layer rules ([Clean Architecture boundaries](clean-architecture-boundaries.md)) |
| Contract | `Catalog.Contract.Tests` | Reads the authored contract and the documents | The model, the error catalog, and the contract agree |
| Integration | `Catalog.Infrastructure.Tests` | SQL Server and Valkey in containers | Mappings, migrations, the outbox, idempotency, and cache invalidation across nodes |
| Integration | `Catalog.Api.Tests` | The whole composition in process, with SQL Server, Valkey, and Keycloak in containers where the test needs them | HTTP semantics, the authorization matrix, the real realm file, and telemetry |
| Tooling | `Governance.Auditor.Tests`, `Documentation.Auditor.Tests` | Temporary repositories | The auditors that gate the repository |
| Scripts | Pester files in `scripts/tests` and `tools/ci` | The scripts themselves | The `dev` command and the CI helpers |

```mermaid
flowchart TD
  accTitle: How a catalog test waits for something
  accDescr: When a test needs time to pass and the code under test uses the injected TimeProvider, the test advances the FakeTimeProvider. When a library or a server owns the clock or the event, the test polls observable state with a bound through Poll.UntilAsync and fails with a reason when the bound passes. A test never pauses to make an assertion true.
  Need[A test needs time to pass] --> Own{Does the code use the injected TimeProvider?}
  Own -->|yes| Fake[Advance the FakeTimeProvider]
  Own -->|no, a library or a server owns it| Poll[Poll observable state<br/>with a bound]
  Poll -->|the bound passes| Fail[Fail and say what was awaited]
```

## How this repository applies it

**Real containers for I/O.** The Infrastructure tests start one SQL Server 2022 container for the whole assembly from the image that `compose.yaml` pins by digest, and give each test class a database of its own, so classes run in parallel without seeing each other's data ([ADR-0034](../adr/0034-integration-test-database-strategy-and-linux-run.md), REQ-QUA-001). `rowversion`, the filtered unique index, and the lock hints of the outbox are SQL Server behavior that a fake cannot show. Real parts found defects that a mock would have hidden: SQL Server refused to change the collation of a column that the primary key uses, and the first mapping compared idempotency keys without case, so `Abc` and `abc` were one key ([ADR-0036](../adr/0036-idempotency-store.md)). The Api tests import the real realm file into a Keycloak container, because the scope behavior of Keycloak is exactly what a hand-written token would not show ([OIDC and JWT validation](oidc-and-jwt-validation.md)).

**Every source of nondeterminism has a remedy.**

| Source | Remedy |
| --- | --- |
| The clock | The code takes a `TimeProvider`, and the tests use `FakeTimeProvider` from a fixed instant ([`Make.cs`](../../tests/Catalog.Domain.Tests/Support/Make.cs)) |
| Identifiers | Builders make identifiers from a counter, and the code takes an `IIdGenerator` |
| Randomness | CsCheck starts from a random seed and prints the seed of a failure. Setting `CsCheck_Seed` replays that case first on any host ([`Property.cs`](../../tests/Catalog.Domain.Tests/Support/Property.cs)) |
| Culture | `tests/Directory.Build.props` turns on the invariant culture, and the Infrastructure project sets it in code because SqlClient does not support the invariant mode |
| Order | One database for each class, and parallelism declared in `xunit.runner.json`. A test fails when a test project lacks the file (`Every_test_project_declares_its_parallelism_in_xunit_runner_json`, REQ-QUA-004) |
| A cache inside a tool | ArchUnitNET caches rule results by description, which made two tests depend on run order. The cache is switched off |
| Waiting | Never a pause, as the diagram shows |
| Process-wide state | Activity listeners and metric streams belong to the process, so the classes that read exported metrics run alone in a collection that disables parallelization ([`ExportedMetricsAlone`](../../tests/Catalog.Api.Tests/Support/ExportedMetricsAlone.cs)) |

**Tests do not sleep.** The only delays in the test code are two polls of observable state with a bound, in [`Poll.cs`](../../tests/Catalog.Infrastructure.Tests/Support/Poll.cs) and `CredentialSupport.cs`, and each fails with the reason when the bound passes. The outbox shows the better case: a fake clock ends each lease and each backoff, so `A_message_that_is_not_due_waits_until_its_time` and the death of a processor need no waiting ([Domain events and the outbox](domain-events-and-the-outbox.md), REQ-DATA-003).

**Coverage is a gate, and mutation is a report.** [`governance/policies/coverage-thresholds.json`](../../governance/policies/coverage-thresholds.json) holds the numbers: 90 percent of lines and 80 percent of branches for the Domain, 85 and 80 for the Application, and 80 percent of lines across the solution. [`Test-CoverageThresholds.ps1`](../../tools/ci/Test-CoverageThresholds.ps1) enforces them, and an assembly that has code and no coverage data fails, so "not measured" never reads as "covered" (REQ-QUA-005). Coverage says that a line ran. A mutation run changes the code and asks whether a test fails. The baselines scored the Domain tests at 94.62 percent (2026-10-12) and the Application tests at 96.92 percent (2026-11-01), and the score is a report because the preview runner of Stryker.NET is not generally available ([the domain record](../testing/evidence/2026-10-12-domain-mutation-baseline.md), [the application record](../testing/evidence/2026-11-01-application-mutation-baseline.md), REQ-QUA-006).

**The Linux run is the same suite.** The service `linux-tests` of [`tools/lint/compose.yaml`](../../tools/lint/compose.yaml) runs [`run-linux-tests.sh`](../../tools/lint/run-linux-tests.sh): it restores in locked mode, builds in Release with warnings as errors, and runs every test project with coverage in the pinned SDK image. Some defects appear only there, such as the coverage tool adding a tracker type to each assembly, which the layer rules then judged.

## Trade-offs and what would break

- **Containers cost time and need Docker.** One container serves the assembly, and a database for each class costs about a second of migration time (ADR-0034). Contributors on Apple Silicon cannot start the SQL Server image and run the suites in a Codespace or on an x86-64 host (ADR-0034, [ADR-0019](../adr/0019-resource-profiles-and-host-support.md)).
- **The Linux service mounts the Docker socket.** That gives the holder control of the daemon, so ADR-0034 names the exception, limits it to one service on a developer machine, and lists it in the threat model.
- **Some libraries own the wall clock.** The token handler of Microsoft.IdentityModel has no `TimeProvider`, and FusionCache computes expirations and its circuit breaker from the wall clock. Those tests keep a margin on the side that a slow run could break, or poll for the result with a bound, and say so in their comments (ADR-0040, ADR-0038).
- **A random seed means a failure can appear once.** The seed in the message is what makes it replayable. Pinning a seed would not make a whole run repeatable, because a fixed seed with a fixed iteration count replays only the first iteration (ADR-0029).
- **A rule that has never failed is not known to work.** Each architecture rule runs against a conforming and a violating fixture, so a rule that matches nothing fails the strict test.
- **Tests pass on a stale expectation.** The snapshot tests compare the error bodies and the generated paths with files that a person reads in review, and `SNAPSHOT_ACCEPT=1` accepts a change only outside CI ([the HTTP API reference](../reference/http-api.md#how-it-is-tested)).
- **Flaky tests are not tolerated.** The strategy quarantines a flaky test within a day and fixes or removes it within seven.

## Where to go next

- [The testing strategy](../testing/strategy.md): the suites, the determinism rules, and where each runs.
- [ADR-0018](../adr/0018-test-stack-and-quality-gates.md), [ADR-0034](../adr/0034-integration-test-database-strategy-and-linux-run.md), and [ADR-0029](../adr/0029-domain-model-and-mutation-baseline.md): the stack, the database strategy, and the mutation baseline.
- [Testcontainers for .NET](../reference/tools/testcontainers-dotnet.md), [CsCheck](../reference/tools/cscheck.md), [Stryker.NET](../reference/tools/stryker-net.md), [AwesomeAssertions](../reference/tools/awesomeassertions.md), and [ArchUnitNET](../reference/tools/archunitnet.md): the tool pages. The tool pages for xUnit v3, Microsoft.Testing.Platform, Microsoft Code Coverage, and Pester are planned for WP1.13.
- [Requirement traceability](requirement-traceability.md): how each test names the requirement that it proves.
- [Domain events and the outbox](domain-events-and-the-outbox.md): the fake clock at work.
- [Observability signals](observability-signals.md): the telemetry tests and their shared state.
