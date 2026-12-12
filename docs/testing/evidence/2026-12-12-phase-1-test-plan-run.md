---
title: "Evidence record: the Phase 1 test plan and the requirement statuses (2026-12-12)"
description: "A dated record of the third pull request of WP1.13: what ran where, the full suite with coverage in the Linux image, the coverage policy after the API exemption ended, the requirements whose status changed and the proof of each, the threat model review, and what the run did not show."
type: evidence-record
date: 2026-12-12
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-12
owner: "@RostomOhannessian"
---

# Evidence record: the Phase 1 test plan and the requirement statuses (2026-12-12)

This record is the evidence for the third pull request of WP1.13 (Learning content and phase exit): [the Phase 1 test plan](../phase-1-test-plan.md), the end of the coverage exemption of `Catalog.Api` ([ADR-0049](../../adr/0049-end-the-coverage-exemption-of-the-api-assembly.md)), the requirement statuses, the Phase 1 traceability report, and the review of [the threat model](../../security/threat-model.md). It continues [the record of the labs and the seed](2026-12-01-labs-and-seed-run.md).

## What ran where

The Windows host had only the .NET SDK 11.0.100, and `global.json` pins 10.0.401, so no `dotnet` command of the repository runs natively there (the same state as on 2026-12-01). Every .NET step ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by the digest in `tools/lint/compose.yaml`), in a scratch copy of the repository inside a container, and the governance and documentation auditors were published from that copy and run in the same image against the repository, with `.git` kept. The lint services, the Pester tests, and `./dev` ran on the Windows host with PowerShell 7 and Docker Desktop. No host setting was changed.

| Where | Command | Result |
| --- | --- | --- |
| Linux SDK image | `docker compose -f tools/lint/compose.yaml run --rm linux-tests` (locked restore with `CI=true`, Release build with warnings as errors, every test project with coverage, the coverage thresholds) | 2,522 tests passed, 0 failed, 0 skipped. The first start failed at `dotnet tool restore` (the download of PowerShell 7.6.6 failed, a transient network error), and the same command passed on the next start |
| Linux SDK image | `dotnet format whitespace` and `dotnet format ProductCatalog.slnx --verify-no-changes --no-restore` | No change needed |
| Linux SDK image | `dotnet nuget-license ... -err` | No finding |
| Windows | `pwsh -NoProfile -File scripts/Invoke-ScriptTests.ps1` | See "The script tests" below |

## The full suite

The suite ran three times in the image. The first and second runs held 2,521 tests, and the third, after the foreign-key test below, held 2,522:

| Project | Tests passed |
| --- | --- |
| `Catalog.Api.Tests` | 428 |
| `Catalog.Application.Tests` | 277 |
| `Catalog.Architecture.Tests` | 151 |
| `Catalog.Contract.Tests` | 113 |
| `Catalog.Domain.Tests` | 173 |
| `Catalog.Infrastructure.Tests` | 292 |
| `Documentation.Auditor.Tests` | 265 |
| `Governance.Auditor.Tests` | 823 |

The suite took 1 minute 24 seconds after the build. The coverage gate printed the same five rows as in the run of 2026-12-01, with the exemption of `Catalog.Api` removed from the policy:

| Scope | Metric | Required | Actual |
| --- | --- | --- | --- |
| `Catalog.Application` | lines | 85% | 99.54% |
| `Catalog.Application` | branches | 80% | 99.58% |
| `Catalog.Domain` | lines | 90% | 99.63% |
| `Catalog.Domain` | branches | 80% | 98.41% |
| Solution | lines | 80% | 97.44% (3,580 of 3,674) |

The gate does not print the assemblies that have no threshold of their own. Their line rates, merged from the Cobertura files by line (the highest hit count of each line, migrations and generated code left out), were 96.38 percent for `Catalog.Api` (1,226 of 1,272), 96.90 percent for `Catalog.Infrastructure` (1,186 of 1,224), 98.48 percent for `Catalog.CrossCutting` (453 of 460), and 100 percent for `Catalog.Contracts` (11 of 11). The sum of the six assemblies is the 3,580 of 3,674 of the solution row.

## The coverage policy

`governance/policies/coverage-thresholds.json` had one exemption, for `Catalog.Api` until WP1.10. The API tests start the real host, so the assembly has coverage data, and the exemption did nothing but state a falsehood. It is removed, and no number changed ([ADR-0049](../../adr/0049-end-the-coverage-exemption-of-the-api-assembly.md)). The Pester test of an exemption in `tools/ci/CoverageThresholds.Tests.ps1` read the real policy, so it failed once the exemption was gone (`Expected 'Exempt' but was 'Fail'`). It now builds a policy with an exemption of its own, so the mechanism stays tested without a placeholder in the real policy.

## The requirement statuses

A requirement is `verified` only when every mode of its `verification` list is proven.

| Requirement | Before | After | Proof of each mode |
| --- | --- | --- | --- |
| `REQ-DOM-004` | in progress | verified | unit: `DomainEventTests`. snapshot: `OutboxPayloadTests`. integration: `OutboxInterceptorTests`, `AggregateRoundTripTests` |
| `REQ-DOM-005` | in progress | verified | unit: `ProductTests`, `CategoryTests`, `ProductLifecyclePropertyTests`. integration: `AggregateRoundTripTests`, with a new test that shows that the foreign key refuses a product whose category was never stored (SQL error 547) |
| `REQ-API-008` | planned | verified | e2e: `RepresentativeFlowTests`. docs: Labs 1 to 3 and [the record of the labs](2026-12-01-labs-and-seed-run.md) |
| `REQ-DATA-007` | planned | verified | integration: `SeedDataTests`, `MigrationTests`. docs: ADR-0048 and the seed transcript |
| `REQ-DOC-005` | in progress | verified | docs: the documentation auditor. ci: the `docs` workflow (markdownlint, links, spelling, diagrams, the DocFX build) |
| `REQ-DOC-004` | planned | in progress | The audit checks every page, and the pages of Phases 2 to 4 are owed to WP2.7, WP3.10, and WP4.7 |
| `REQ-DOC-006` | planned | in progress | The labs of Phase 1 ran against a real stack. The manual mode needs a learner, and the later labs are owed |
| `REQ-DOC-001` | planned | in progress | The docs tree follows the Diataxis sections. The manual mode and the final structure belong to WP4.7 |
| `REQ-DOC-007` | planned | in progress | The README exists. The Pages workflow is a later pull request of WP1.13 and is live only when the maintainer enables Pages. The portfolio assets are owed to WP4.7 and the launch |
| `REQ-QUA-003` | planned | in progress | ci: `trace --check` runs on every pull request. docs: the Phase 1 report. WP4.8 owes the run over the whole register |

The other in-progress requirements of Phase 1 were left as they are, because each has a mode that a later work package owes: the performance proof of WP4.4 (`REQ-API-007`, `REQ-CACHE-002`, `REQ-CACHE-003`, `REQ-DATA-003`, `REQ-DATA-006`, `REQ-OBS-002`), the cluster proof of WP3.5 (`REQ-IDN-001`, `REQ-IDN-002`, `REQ-IDN-005`), the provider verification of WP4.2 (`REQ-QUA-001`), the first deprecation of WP4.1 (`REQ-API-002`), the migration rehearsal of WP4.6 (`REQ-DATA-008`), the Vault side of the rotation (`REQ-DATA-005`), the macOS and Linux native runs (`REQ-DX-002`), a second person at a second machine (`REQ-GOV-003`), and the settings that the maintainer applies (`REQ-CI-002`, `REQ-GOV-007`).

## The Phase 1 traceability report

`governance trace --phase 1 --output docs/testing/traceability-phase-1.md` wrote the report, and `trace --check --phase 1 --output docs/testing/traceability-phase-1.md` and the plain `trace --check` both passed: 123 requirements, 48 in scope and covered, 0 in scope and missing proof, 30 covered before they are due, and 45 not yet due. The two reports are byte for byte the same today, because every requirement that is delivered by Phase 1 or earlier is also in scope by its work packages. They differ again as soon as a work package of Phase 2 completes in part.

## The threat model review

Every boundary of the threat model was read against the code and the ADRs of Phase 1, and the page now holds a section that lists the result for each boundary. It fixed one stale row (the Testcontainers row said planned for WP1.8), one stale remark (input validation in the row on SQL injection), added a row for the license exception for the SNI runtime of SqlClient, a row for the seed command and the lab scripts, and a note on the advisory outage of 2026-12-10, and it named the work package of every row that is still planned. ADR-0035 also gained an update, because it called the dead-letter alert planned although WP1.11 delivered it.

## The script tests

The first run of `scripts/Invoke-ScriptTests.ps1` on the Windows host passed 377 tests and failed 1, the test of the exemption that is described above. After the fix, the file passed alone with 18 tests. The full run is recorded in the pull request.

## What the run did not show

- **Native Linux and macOS.** Nothing here ran on a Linux or macOS host outside a container, so the doctor and build smoke tests of the exit gate are not shown for those hosts.
- **The hosted run.** The hosted workflows run on the pull request, and their result is in the description of the pull request and not in this record.
- **A mutation run.** The mutation scores are the ones of 2026-10-12 and 2026-11-01. No source of the domain or the application layer changed, so they were not measured again.
