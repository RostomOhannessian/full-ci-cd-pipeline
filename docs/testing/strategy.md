---
title: "Testing strategy"
description: "How the project tests itself: the suites, what each proves, how requirements trace to evidence, and the rules that keep tests deterministic."
audience: [maintainers, contributors, learners]
last-verified: 2026-12-12
owner: "@RostomOhannessian"
---

# Testing strategy

Testing is part of the architecture here, not a phase at the end. Every requirement is linked to a test or to explicit evidence, every phase
publishes a test plan, and the thresholds are numbers, not intentions. The tool choices and their evidence are in
[ADR-0018](../adr/0018-test-stack-and-quality-gates.md). The authoritative thresholds and rules are in section 10 of
[the implementation plan](../plans/implementation-plan.md).

## Principles

1. **Risk decides depth.** Domain invariants, authorization, data integrity, and credential handling get the deepest tests. Glue code gets less.
2. **Real dependencies for integration.** SQL Server, Valkey, and Keycloak run in Testcontainers. Mocks hide the failures that matter.
3. **Fast feedback first.** A typical pull request gets feedback within 15 minutes, because blast-radius analysis selects the jobs it needs.
   The comprehensive suite runs nightly.
4. **Negative paths are tests too.** Denied authorization, stale and missing concurrency headers, replayed idempotency keys, dependency outages, and
   rotated credentials each have a case.
5. **Deterministic or deleted.** A flaky test is quarantined within a day and fixed or removed within seven.

## The suites

```mermaid
flowchart TB
  accTitle: Test layers from unit tests to platform end-to-end tests
  accDescr: Four layers build on each other. Unit, property, architecture, and snapshot tests come first, then integration tests, then contract tests, and then platform end-to-end tests, drills, and performance smoke tests.
  E2E[Platform end-to-end, drills, performance smoke]
  CT[Contract: conformance, breaking change, Pact, Schemathesis]
  INT[Integration: infrastructure, API, identity, image]
  UNIT[Unit, property, architecture, snapshot]
  UNIT --> INT --> CT --> E2E
```

| Layer | Suites | What they prove |
| --- | --- | --- |
| Unit | Domain and application tests, property tests, architecture rules, snapshots | Invariants, handlers, validators, decorators, layer boundaries, and that served documents and error shapes do not change by accident |
| Integration | Infrastructure, API, identity contract, image tests | Persistence, migrations, the outbox, idempotency, cache invalidation across nodes, HTTP semantics, the authorization matrix, the real Keycloak realm, and the container's properties |
| Contract | OpenAPI conformance, breaking-change check, Pact, Schemathesis | The served API matches the authored contract, consumers keep working, and generated inputs do not break the API |
| Platform | Chainsaw probes, `kyverno test`, `terraform test`, rollback and failure drills | Network segmentation, admission policy, infrastructure modules, and recovery procedures |
| Quality | Mutation testing, k6 performance, documentation and onboarding checks | Test strength, SLO thresholds, and that a stranger can run the project |

The per-phase tables of suites, gates, and evidence are in each [phase plan](../plans/phases/phase-1-api-core.md).

## Traceability from requirement to evidence

Every requirement has an ID of the form `REQ-<AREA>-<NNN>`. A test declares which requirement it proves, and a generated report fails when an
in-scope requirement has no test or evidence.

- **.NET tests** carry a trait:

  ```csharp
  [Fact]
  [Trait("Requirement", "REQ-DATA-004")]
  public async Task Reusing_an_idempotency_key_with_a_different_payload_returns_422()
  ```

- **Other tests** (Chainsaw, Kyverno, k6, Pester, Terraform) declare IDs in a comment line that the auditor reads, for example
  `# requirements: REQ-QUA-004, REQ-QUA-005` (use `//` in a k6 file).
- **Manual drills and documents** record their proof in a file, and an entry in [the evidence register](evidence.yaml) names the
  requirements it proves.
- `governance trace` generates [the traceability report](traceability.md), which maps requirements to tests to evidence. It fails when a
  requirement that is in scope has neither, and `governance trace --check` fails when the committed report is out of date
  ([ADR-0022](../adr/0022-generated-status-and-traceability.md)). A requirement is in scope once every work package that delivers it is
  completed, or when its status is `verified`.
- At a phase exit gate, `governance trace --phase N --output docs/testing/traceability-phase-N.md` renders the report for every requirement that
  phase N and the earlier phases deliver, as a file of its own. CI checks only the plain report, so the phase report is a record of the exit gate
  and is rendered again when the gate is run again. [The Phase 1 report](traceability-phase-1.md) is the first.
- The skill `/test-plan-evaluator` reads that check and proposes the cases and the evidence that a requirement lacks. It runs `trace --check`, and
  `trace --check --all` for every requirement that has no proof yet, and it never writes a test, a register entry, or a status
  ([ADR-0047](../adr/0047-test-plan-evaluator-skill.md), [AI skills governance](../governance/ai-skills.md)). A requirement is `verified` only
  when every mode of its `verification` list is proven.

The requirement list starts in [the brief traceability table](../requirements/brief-traceability.md).

## Determinism rules

- Time comes from `FakeTimeProvider` and identifiers from an injected generator, never from the system clock or `Guid.NewGuid()` in tests.
- Tests run under the invariant culture. Property-test seeds are logged so a failure can be replayed.
- Container images are pinned by digest. Containers are shared through assembly fixtures and started once per test assembly.
- No test depends on the order of other tests. Parallelism is declared per assembly, in the `xunit.runner.json` of each test project.
- Test data comes from builders and synthetic data, never from real people or production.

Two checks keep these rules from eroding. A test fails when a test project lacks `xunit.runner.json`, and `tests/Directory.Build.props`
sets the invariant culture for every test project. WP1.1 also found a rule-evaluation cache that made two tests depend on run order, so
shared caches in a test tool are switched off, and each suite runs in both Debug and Release before it is trusted.

## Quality thresholds

The initial values are in plan section 10.4 and in the ADR: line coverage of at least 90 percent for the domain and 85 percent for the application layer,
80 percent across the solution, branch coverage of at least 80 percent for the domain and the application layer, a domain mutation score of at least
70 percent once the mutation runner is generally available, zero analyzer warnings, zero documentation warnings, and the k6 thresholds from the
service-level objectives. Changing a threshold needs an ADR.

The numbers are enforced from `governance/policies/coverage-thresholds.json` by `tools/ci/Test-CoverageThresholds.ps1`, which CI runs after the tests.
An assembly that contains code but has no coverage data fails the check, so "not measured" never reads as "covered". An exemption names its reason
and the work package that ends it. The policy has no exemption now: the API tests start the real host, so the composition root is measured, and
[ADR-0049](../adr/0049-end-the-coverage-exemption-of-the-api-assembly.md) records that no number changed.

## What a test case records

Every case in a phase test plan records its purpose, preconditions, where it is automated, the expected result, how to diagnose a failure,
and the evidence it leaves. Start from [the test plan template](../templates/test-plan-template.md).

## Reports and evidence

CI publishes bounded, machine-readable reports (test results, coverage, scan output) and a readable summary on each run. Releases from `v0.2.0` on carry an
evidence bundle: test reports, coverage, SBOMs, scan results, and verification transcripts. [The status page](../project/STATUS.md) links the evidence for
each completed work package.

## Where tests run

| Where | What runs |
| --- | --- |
| Local, through the `dev` command (from WP1.4) | Any suite that exists, through `dev test [unit\|architecture\|scripts\|docs\|all]`, with the same commands as CI. The integration suites use the same containers as CI from WP1.8 |
| Pull request CI | the `ci` workflow: restore from lock files, build with warnings as errors, every test project of the solution with coverage (the unit, property, architecture, snapshot, integration, identity-contract, and API suites, which start SQL Server, Valkey, and Keycloak in Docker on the runner), the coverage thresholds, the check of the served contract against the authored one, the contract lint, the script tests (the `dev` command's Pester tests and the analyzer, from `scripts/Invoke-ScriptTests.ps1`), the format check, the license gate, and the pull-request title check. The `governance` workflow: the status files, the generated pages, requirements traceability, the security auditor, and the blast-radius evaluator. The `docs` workflow: Markdown style, relative links and anchors, spelling, Mermaid diagrams, the documentation site build with warnings as errors, the documentation auditor, and a full-history secret scan. The `devcontainer` workflow, for a change to a path that the blast-radius map requires it for (the Dev Container, the `dev` command, the scripts and `tools/ci`, the Compose stack, the Keycloak realm, the Grafana files, the container build files, or the tool manifest, and a test compares the filter with the map in both directions, checked 2026-12-12): it builds the Dev Container and runs `dev doctor`, the build, and the unit tests inside it. All four workflows still run every job. The blast-radius outputs that select jobs are published by the `governance` workflow, and the selection arrives with WP2.2 |
| `master` and nightly | The comprehensive suites, mutation, the external link check (the `docs` workflow runs it nightly), image re-scans, and a weekly run of the Dev Container onboarding check |
| Release | Performance, onboarding, rollback drills, and every gate above |

Phase 0 has no application code, so its tests are checks on content, history, and settings. They are listed in the
[Phase 0 test plan](../plans/phases/phase-0-foundation.md). Phase 1 started the code suites, and [the Phase 1 test plan](phase-1-test-plan.md)
lists every suite with the requirements it proves, the negative and failure cases, and the exit criteria. In short, `tests/Catalog.Architecture.Tests`
holds the architecture, reference, and dependency rules (WP1.1), `tests/Governance.Auditor.Tests` and `tests/Documentation.Auditor.Tests` hold the tests of the two auditors (WP1.2, WP1.3, WP1.12, WP1.14, WP1.15), the Pester tests in `scripts/tests` and `tools/ci` hold
the `dev` command, the installer, the Compose stack, the realm, and the CI scripts (WP1.3, WP1.4, WP1.5), `tests/Catalog.Contract.Tests` compares the authored contract with the code (WP1.5, WP1.6), `tests/Catalog.Domain.Tests` and
`tests/Catalog.Application.Tests` hold the example and property tests of the model and the use cases with the mutation baselines (WP1.6, WP1.7), `tests/Catalog.Infrastructure.Tests`
runs the persistence, the outbox, the idempotency store, the credential rotation, and the cache against real SQL Server and Valkey containers (WP1.8, WP1.9), and `tests/Catalog.Api.Tests` runs the HTTP semantics, the authorization matrix,
the snapshots, the served contract, the real Keycloak realm, the telemetry, and the representative flow over two hosts (WP1.10, WP1.11, WP1.13).

## Property tests and mutation testing

An example test shows that a rule works for one input, a property test states the rule for every input that a generator can make, and a mutation run shows whether the tests would notice a change to the code.

- **Property tests** use CsCheck. Each one states a rule as an exactly-when property and checks it against an oracle that shares no code with the model, such as integer digit arithmetic for money or a regular expression copied from the contract.
  CsCheck starts every run from a random seed and prints the seed of a failure, and setting `CsCheck_Seed` to it replays the failing case first, so the tests pin no seed (checked 2026-10-12).
- **Mutation testing** uses Stryker.NET in a Linux container, with `docker compose -f tools/lint/compose.yaml run --rm mutation` for the domain and the argument `application` for the application layer. The score of the domain is 94.62 percent (checked 2026-10-12) and the score of the application layer is 96.92 percent (checked 2026-11-01), they are reported and not a gate, and every survivor is
  either killed by a new test or recorded as an equivalent mutant ([the domain record](evidence/2026-10-12-domain-mutation-baseline.md), [the application record](evidence/2026-11-01-application-mutation-baseline.md), [ADR-0029](../adr/0029-domain-model-and-mutation-baseline.md)). A nightly report job is a follow-up.
