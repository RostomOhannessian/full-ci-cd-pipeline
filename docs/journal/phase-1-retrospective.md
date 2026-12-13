---
title: "Phase 1 retrospective"
description: "What Phase 1 built, the exit gate item by item with its honest status, what went well and what went wrong, what the sessions cost, the usage that is still owed, the decisions that stay open, and what carries into Phase 2."
type: retrospective
audience: [maintainers, contributors, learners]
last-verified: 2026-12-12
owner: "@RostomOhannessian"
---

# Phase 1 retrospective

Phase 1 built the API core, the data layer, and the engineering foundation: a Clean Architecture catalog API that runs on one machine with one command, and the governance, documentation, and testing machinery that every later phase relies on. It started on `phase/1-api-core` after Phase 0 closed on 2026-10-04. This record was first written on 2026-12-12, and it was updated the same day after the maintainer applied the required checks, the label, and the closure of the Issues, and accepted six gaps as carry-overs. **Phase 1 exited on 2026-12-12 with the merge of the phase pull request** (number 67, merge commit `2bf42a3`, after all 14 required checks passed). The annotated tag `v0.1.0` is pushed on that commit, the release is a draft that the maintainer publishes, and GitHub Pages is live with its banner. The exit gate is in the table below with the evidence of each item.

## What Phase 1 built

| Area | Result |
| --- | --- |
| Decisions | [ADR-0020 to ADR-0052](../adr/README.md), which are 33 decisions on top of the 19 of Phase 0. Phase 1 also accepted ADR-0012, ADR-0016, ADR-0017, and ADR-0018, and amended ADR-0004 for one license exception |
| Code | Six server projects under Clean Architecture boundaries, and eight test projects. In the Linux SDK image with coverage, 2,522 tests pass and the solution covers 97.44 percent of its lines (checked 2026-12-12, [the record](../testing/evidence/2026-12-12-phase-1-test-plan-run.md)) |
| Domain and use cases | The Product and Category aggregates with value objects and eight versioned events, ten use cases behind explicit CQRS handler interfaces, six decorators in a fixed order, and typed results (WP1.6, WP1.7) |
| Persistence and cache | EF Core mappings and two migrations, the transactional outbox with leases and receipts, the idempotency store, credential rotation with pool clearing, and FusionCache over Valkey with an invalidation policy (WP1.8, WP1.9) |
| HTTP API | Ten operations under `/api/v1` from an authored OpenAPI contract, strong ETags, idempotency keys, keyset pages, JWT validation, an authorization matrix, and a served document that oasdiff compares with the contract (WP1.5, WP1.10) |
| Observability | OpenTelemetry traces, metrics, and redacted logs, two Grafana dashboards, and seven alert rules as files (WP1.11) |
| Governance tooling | The governance auditor (status, trace, security, blast-radius, session, usage, github-sync) and the documentation auditor, with skills, 827 and 271 tests, and the container, migration, and contract rules of WP1.12 |
| Developer environment | The Dev Container, the `dev` command, the verified tool installer, the API-only Compose stack, `dev seed`, and eight scripted labs |
| Documentation | The DocFX site, tool pages for every tool in use, ten concept pages, eight labs, three runbooks of the phase and a fourth for the release notes, and the generated status, usage, and traceability pages |
| Release and publication | The 14 required checks and the label `migration:contract-phase` are applied (2026-12-12, [ADR-0050](../adr/0050-settings-as-code-prepared-for-the-maintainer.md)). The auditor entries of CODEOWNERS are on `master` with the phase merge, git-cliff produced the notes of `v0.1.0` (46 entries, generated over `cd35156..3f4cc2f`), the tag is pushed and the release is a draft, and the documentation site is live on GitHub Pages with its banner (WP1.13, ADR-0051, ADR-0052) |

## Exit gate

The gate is in [the Phase 1 plan](../plans/phases/phase-1-api-core.md). Each line has the evidence that exists on 2026-12-12 and a status that says whether the item is met. An item that depends on a setting or an action that only the maintainer takes is **not met** until it is done.

| Item | Status | Evidence or what is missing |
| --- | --- | --- |
| Locked restore and build with zero warnings | Met | The Linux image build and the hosted runs of the merged pull requests, each of which passed the hosted checks that run on a pull request (the status page records the count for each work package) |
| Unit, architecture, snapshot, integration, identity-contract, and conformance suites pass | Met | 2,522 tests in the Linux image, and the hosted `Build and test` job of each merged pull request |
| Thresholds met, and the mutation score reported | Met | Coverage gate with five rows and no exemption ([ADR-0049](../adr/0049-end-the-coverage-exemption-of-the-api-assembly.md)). Mutation scores of 94.62 percent (Domain) and 96.92 percent (Application) are reported and not enforced |
| A clean database migrates, and the representative flow proves commit, outbox delivery, cache fill, and invalidation across two hosts | Met | `RepresentativeFlowTests` and `MigrationTests` ([the record](../testing/evidence/2026-12-01-labs-and-seed-run.md)) |
| The Dev Container CI completes the quick start from a fresh environment | Met, with a limit | The `Dev Container onboarding` job runs doctor, the build, and the unit tests, and it passed on the phase pull request. A fresh Dev Container ran Lab 1 end to end ([the record](../testing/evidence/2026-10-10-dev-container-quick-start.md)). At the exit it ran only for the paths that its workflow listed, which missed paths that the blast-radius map names (item 15, closed after the exit by pull request 83, checked 2026-12-12) |
| The native Windows, Linux, and macOS doctor and build smoke tests pass | **Accepted gap** | Only Windows ran natively, and the hosted Dev Container job covers Linux in a container. No session ran Linux natively or macOS, so `REQ-DX-002` stays in progress. The maintainer accepted the gap as a carry-over on 2026-12-12 |
| DocFX builds clean, and every new tool passes the inventory and section audit | Met | DocFX reports 0 warnings, and the documentation audit reports 0 warnings and 0 notes (checked 2026-12-12) |
| Pages is live with a WIP banner | Met | The workflow and the banner are tested ([ADR-0051](../adr/0051-github-pages-publication.md)). The maintainer restricted the `github-pages` environment to `master` and enabled Pages on 2026-12-12, the merge of the phase pull request ran the first deployment (both jobs succeeded), and the address `https://rostomohannessian.github.io/full-ci-cd-pipeline/` answers HTTP 200 and shows the banner as the first element of the page, checked in a browser |
| Both auditors are required and green | Met | Both are green on every pull request, and both are required: on 2026-12-12 the maintainer applied the 14 required checks to both rulesets, and the GitHub API reports them as the effective rules of `master` and of the phase branches ([ADR-0050](../adr/0050-settings-as-code-prepared-for-the-maintainer.md), [the record](../testing/evidence/2026-12-12-applied-settings-run.md)) |
| Status, Issues, the Milestone, and the retrospective are complete | Met | Status says that Phase 1 is completed, and this retrospective is merged. The label `migration:contract-phase` exists, and Issues 2 to 14, 24, and 25 were closed on 2026-12-12 by `github-sync --apply`. After the phase pull request merged, a second `github-sync --apply` closed Issue 15 and the Milestone `Phase 1: API core`, which now shows 16 closed Issues and none open |
| The session boundary check and the usage ledger are in use, and every completed work package has its usage recorded | Met, with a gap | Both are in use, and all 16 completed work packages of Phase 1 have a record and a `changes` entry. The records of 6 sessions are floors with tails that are owed (see "What the sessions cost"). The maintainer accepted the tails as a carry-over on 2026-12-12 |
| `v0.1.0` is tagged | Met, with a limit | The annotated tag `v0.1.0` is pushed on the merge commit `2bf42a3`. The release is a draft that the maintainer publishes, because immutable releases are on and a published release can never change. The notes were generated over `cd35156..3f4cc2f` with 46 entries for 46 commits, and the correction of pull request 26 is in them |

## What went well

- **Contract first paid for itself.** The authored contract, the Spectral rules, and the oasdiff comparison with the served document caught the gaps between the contract and the use cases before any client existed (two gaps, the category status filter and the SKU in the product search, were closed in the use cases in WP1.10), and WP1.10 left the contract unchanged.
- **Real dependencies found real defects.** Tests against SQL Server, Valkey, and Keycloak in containers found a Valkey restart that returned before the server listened, a host name that a stopped container does not have, and a Keycloak that grants a scope to a user without the mapped role (risk R21). A mock would have passed each of them.
- **Gates that read the repository.** `trace --check` and `usage render --check` failed a pull request that left a report stale, the documentation auditor failed a package that the inventory did not name (the advisory pin of 2026-12-10), and the blast-radius test found a path of a workflow filter that required too few jobs.
- **Small, stacked pull requests.** Most work packages were three or four pull requests that each passed 14 hosted checks, with a status pull request that closed the work package. The squash body names every change, and `git log` reads as the history of the phase.
- **Every deviation has an ADR.** The Verify decision, the API tests that live in `Catalog.Api.Tests`, `KnownIPNetworks`, the Valkey ACL, and the coverage exemption each have a record, and the plan was not edited behind them.

## What went wrong

1. **An unpushed branch held the only reproduction.** The WP1.8 persistence branch (commit `a2ac582`) was not pushed when the license gate failed on the native Windows runtime of SqlClient, and the real failure could not appear on `phase/1-api-core`, where SqlClient was not a dependency yet. The record of the exception ran on a throwaway branch made from the unpushed one ([the record](../testing/evidence/2026-11-03-sni-runtime-license-exception-run.md)). A branch that holds the only copy of a failure is a handoff gap that the session boundary check now reports.
2. **Smart App Control blocked freshly built binaries.** A new test assembly failed to load with error `0x800711C7` on 2026-11-02, and Stryker.NET cannot start on a Windows host that enforces it. The Linux image is the answer (`linux-tests`, `mutation`), and every record now says which host ran what.
3. **The machine had only the .NET SDK 11.** On 2026-11-30 and again on 2026-12-12 no `dotnet` command of the repository ran natively, because `global.json` pins 10.0.401. Every .NET step ran in the pinned image, and the setup and cleanup of Labs 3 to 7 as written have never run on that machine.
4. **The usage ledger has gaps that the stores cause.** When WP1.7 was recorded, the local store held no rows for any session after 2026-10-12, the cloud store ends before the end of a session, and a session that stops at a question to the maintainer loses its last calls. WP1.7 to WP1.10 are 100 percent derived and WP1.11 is 54 percent derived, so 27.7 percent of all AIU in the ledger is a floor. The cloud fallback of `/ai-usage-recorder` is the fix of ADR-0031.
5. **Estimates were exceeded for the packages with most hosted fixes.** WP1.11 cost 4,238 AIU, the maximum of the nine size M packages, against an estimate of 1,236 to 1,934. WP1.10 cost at least 3,652 AIU against 2,600 to 3,270. The previous session of WP1.13 used 4,281.825 AIU for a size M package whose estimate is 1,236 to 4,238. The three hosted defects of WP1.11, the Dev Container job that had not run since WP1.9, and the docker-compose checksum failures were the extra work.
6. **A test library moved from free to sponsored.** Verify 33 and later fail the build unless the owner declares a sponsorship or an exemption (SC021), which broke the plan row. The maintainer chose an in-repository snapshot helper ([ADR-0042](../adr/0042-served-contract-conformance-and-snapshots.md)), and the plan row is not met as written.
7. **One license exception.** `Microsoft.Data.SqlClient.SNI.runtime` 7.1.0 has a license that is not OSI-approved and is a transitive dependency of SqlClient. It is the only exception, and no shipped artifact may contain the package ([ADR-0004](../adr/0004-licensing-and-dependency-license-policy.md), amendment of 2026-11-03). The check on a real publish output runs by hand until the image build of WP2.1.
8. **A squash message that did not say enough.** The squash of pull request 26 names only the session boundary check and omits plan amendment 2.1.0. History is never rewritten, so the notes correct it with a preprocessor ([ADR-0052](../adr/0052-release-notes-with-git-cliff.md)), and `CONTRIBUTING.md` now says that a plan amendment is its own `docs(plan):` pull request.
9. **An advisory broke every build.** On 2026-12-10 the advisory GHSA-jhxf-6qff-p2jg for `Microsoft.Bcl.Cryptography` made the NuGet audit, which runs with warnings as errors, fail every restore of every branch. A transitive pin to 10.0.16 (pull request 61) cured it, and the inventory and the dependency catalog needed entries for the pin.
10. **DocFX was not run before a first push.** A link to a folder passed the Markdown link check and is rejected by DocFX. Run the metadata and build steps before the first push of a documentation branch.
11. **Dev Container paths were not required.** The Dev Container job did not run on a pull request between the first pull request of WP1.9 and the second of WP1.11, so it missed `CacheOutageTests` and then failed on its first run with a host name that a stopped container does not have. The blast-radius map did not require the job for every path of the filter of its workflow. WP1.12 added a test that fails when a path of a workflow filter does not require every job of that workflow ([ADR-0046](../adr/0046-content-rules-of-the-blast-radius-evaluator.md)).
12. **Sessions stopped without a handoff.** Several sessions paused at a question to the maintainer, and the commit of the close-out, the status pull request, its merge, and the handoff came later or in another session. Those calls are in no ledger record. The session boundary check exists to stop this, and it still depends on a session running it.
13. **The work of the last session waited for an answer.** The maintainer did not answer the question about pushing on 2026-12-12, so the work of that session stayed on three local branches (`wp/1.13-test-plan`, `wp/1.13-settings-as-code`, and `wp/1.13-retrospective`) until the coordinating session asked again. The maintainer then approved each push and merge, and the first two branches merged as pull requests 63 and 64 (checked 2026-12-12). A session that is idle with unpushed work is the same handoff gap as item 1.
14. **A pull request title of 73 characters failed the title check.** The `Conventional Commit title` job allows 72 characters, and the title of pull request 64 had 73. Editing a title does not run the job again, because the `ci` workflow has no `edited` trigger, and a re-run of the job reads the old event, so the pull request was closed and reopened. Count the title before opening a pull request. The squash subject adds the number of the pull request in parentheses and is not checked.
15. **The Dev Container job did not start for paths that the map says need it.** The blast-radius map asks for the job when `tools/ci/**` or `observability/**` change, but the path filter of `devcontainer.yml` listed neither, so the job did not start for pull request 63, which changed a Pester test under `tools/ci` (checked 2026-12-12). WP1.12 closed the opposite gap, a path of the filter that the map does not name. The gap is closed: a test now compares the filter with the map in both directions, and it failed on four paths that the map requires and the filter lacked, `tools/ci/**`, `observability/**`, `Dockerfile`, and `.dockerignore` (the last two are files that do not exist yet). The fix of pull request 83 added them to both filters and left the map alone (checked 2026-12-12). One difference stays on purpose: the rule of the map for `.github/workflows/**` and its fallback say `all`, and the filter lists only its own workflow file, because a filter cannot list every unmapped path and a change to another workflow does not change what the job runs ([ADR-0046](../adr/0046-content-rules-of-the-blast-radius-evaluator.md), update of 2026-12-12).
16. **The ruleset files omitted two fields that the live rulesets have.** `master.json` and `phase.json` lacked `required_reviewers` and `require_extra_approval_for_unattributed_changes` in the `pull_request` rule, and only the Phase 0 snapshot held them. A `PUT` replaces the whole ruleset, so applying the prepared files as written would have dropped the second field without an error. The coordinating session found it by reading the live JSON before the apply step and sent the live JSON with only the list of required checks replaced, and the files now equal the live rulesets and a test asserts both fields ([ADR-0050](../adr/0050-settings-as-code-prepared-for-the-maintainer.md)). The lesson is that a file that is applied with a replacing call must be compared with the live object field by field before it is sent.

## What changed in the plan

- The plan is still version 2.1.0, and nothing in it was amended during Phase 1 except the one amendment that pull request 26 carried by mistake (section 5.8, WP1.14, WP1.15, `REQ-AI-004`, `REQ-AI-005`, and risk R23).
- Where the plan differs from what the code needed, the ADRs say so and the plan stays as written: the Verify row (ADR-0042), `KnownNetworks` (ADR-0040), the test project names (ADR-0042), the Valkey ACL and the removal of L2 in section 8.5 (ADR-0038, ADR-0039), and the way `/test-plan-evaluator` runs `trace` (ADR-0047).
- Deviations from the Phase 1 plan: the API tests are in `Catalog.Api.Tests` and not in two projects, the mutation baseline covers the Domain and the Application layer and not the Infrastructure, and two work packages (WP1.14, WP1.15) were added by amendment 2.1.0.

## What the sessions cost

[AI-USAGE.md](../project/AI-USAGE.md) is generated from the ledger. At the time of this record the ledger holds 18 sessions, 31 slices, 7,348 calls, and 51,760 AIU, of which 14,312 AIU (27.7 percent) are derived and therefore floors. Phase 1 holds 42,638 AIU: 39,044 of delivery, 1,619 of coordination, 1,569 of fixes, and 406 of planning. The slice of this session is one of them: 267 calls and 1,395 AIU, against the estimate of 1,236 to 4,238 AIU for a size M work package.

| Size | Completed | Minimum AIU | Median AIU | Maximum AIU |
| --- | --- | --- | --- | --- |
| S | 2 | 1,337 | 1,405 | 1,474 |
| M | 9 | 1,236 | 1,889 | 4,238 |
| L | 4 | 2,599 | 3,071 | 3,652 |

The input for Phase 2, from `governance usage estimate` (checked 2026-12-12): Phase 2 is 10,188 to 25,611 AIU with a sum of medians of 13,659, Phase 3 is 17,681 to 44,860 with 24,321, and Phase 4 is 15,311 to 33,620 with 20,061. Planning, coordination, and fixes were 15.1 percent of the ledger and belong on top of a phase budget. The ranges rest on 15 work packages, and the estimate assumes the models and efforts of the work that built it (61 percent `claude-sonnet-5.5` at `xhigh`).

### Usage that is still owed

A session records only itself, so nobody can append these tails for another session. The local store of the maintainer's machine still holds the calls of four sessions after the end of their recorded windows, and the numbers below were read from it on 2026-12-12 and are lower bounds that grow while a session is active:

| Session | What the ledger ends at | What the local store holds after it |
| --- | --- | --- |
| The coordinating session (`dcf73ed7`) | 1,254 calls and 8,192 AIU, until 2026-10-12T22:47Z | 99 more calls and about 2,624 AIU |
| The previous session of WP1.13 (`fc0ed436`) | 711 calls and 4,281.8 AIU, until 2026-12-12T06:58Z | 17 more calls and about 119 AIU |
| The session of WP1.12 (`da3ed8c4`) | 266 calls and 2,180.8 AIU, until 2026-12-02T03:51Z | 31 more calls and about 243 AIU |
| The session of WP1.11 (`3267b037`), second slice | 296 calls and 1,947.4 AIU, until 2026-12-01T06:15Z | 38 more calls and about 295 AIU |

Together these are about 185 calls and 3,281 AIU. Other sessions have tails that the local store does not hold, and the cloud store was not read for them: the session of the license exception (`2fc37633`, no record after 2026-11-03T06:00Z), the session of WP1.9 (`f784fcdc`, until 2026-11-03T15:26Z), the session of WP1.10 (`78384335`, two slices that leave a gap from 2026-11-04T05:52Z to 15:22Z and everything after 15:29Z), the first slice of WP1.11 (until 2026-11-05T05:46Z, with the push and the merge of pull request 50 in neither store), and the sessions `6f91000a` and `a41f0966`. The missing AIU of those cannot be estimated from the repository, so the totals above are floors by at least the 3,281 AIU of the table and by an unknown amount more. The coordinating session is the one that can append its own tail.

## Decisions taken and decisions that stay open

On 2026-12-12 the maintainer approved the apply step of [ADR-0050](../adr/0050-settings-as-code-prepared-for-the-maintainer.md): the 14 required checks of both rulesets, the label `migration:contract-phase`, and the closure of the Issues of the completed work packages with `governance github-sync --apply`. The `CODEOWNERS` entries of the auditors take effect when the file reaches `master`, which the merge of the phase pull request did, and `REQ-CI-002` is verified. The same day the maintainer accepted six gaps as carry-overs of Phase 1, and none of them is closed: the native Linux and macOS smoke tests, no learner for the labs, no second reviewer for `REQ-GOV-003`, the path filter of the Dev Container workflow (item 15), the owed usage tails, and plan sections 8.5 and 8.7. The close-out marked WP1.13 and Phase 1 completed on that basis. The path filter was closed afterward by pull request 83 (checked 2026-12-12), and the other five stay open.

The exit steps then ran in this order, each with the maintainer's approval: the `github-pages` environment was restricted to `master` and Pages was enabled with the source GitHub Actions, the phase pull request merged with a merge commit (`2bf42a3`, two parents), and its push ran the first Pages deployment, which succeeded and showed the banner ([ADR-0051](../adr/0051-github-pages-publication.md), [the settings record](../governance/github-settings.md)). The annotated tag `v0.1.0` was pushed on the merge commit, the release was created as a draft, and `governance github-sync --apply` closed Issue 15 and the Milestone `Phase 1: API core`. Enabling Pages before the merge was deliberate: the workflow runs on every push to `master`, so the other order would have made the first run fail.

The decisions below were open at the exit, and none is for a session to take, except the last row, which was a defect and is closed.

| Decision | Where it is recorded | Effect while open |
| --- | --- | --- |
| Publish the draft release of `v0.1.0` | [The runbook](../runbooks/release-notes.md), [ADR-0052](../adr/0052-release-notes-with-git-cliff.md) | The tag exists and the release is a draft. Immutable releases are on, so publishing is irreversible, and a mistake after it needs a `v0.1.1` |
| Plan section 8.5: the Valkey ACL patterns and the removal of L2 | [ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md), [ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md) | The plan text differs from the verified behavior. A plan amendment is its own `docs(plan):` pull request that needs approval |
| Plan section 8.7: scope and role in the token | [ADR-0026](../adr/0026-api-only-compose-stack-and-catalog-realm.md), risk R21 | Same |
| A per-assembly coverage threshold for the API, Infrastructure, and CrossCutting assemblies | [ADR-0049](../adr/0049-end-the-coverage-exemption-of-the-api-assembly.md) | The three assemblies sit at 96 to 98 percent under the solution floor of 80 |
| A second person who follows the resume protocol on a second machine, and a first learner who runs the labs | `REQ-GOV-003`, `REQ-DOC-006` | Both requirements stay in progress |
| The path filter of `devcontainer.yml` and the blast-radius map disagreed for `tools/ci/**` and `observability/**` | Retrospective item 15, [ADR-0046](../adr/0046-content-rules-of-the-blast-radius-evaluator.md) | Closed by pull request 83 (checked 2026-12-12): both filters list every path that the map requires the job for, and a test compares them in both directions |

## Stale notes and newer versions

The tool-page authors of WP1.13 found notes that were wrong and corrected the factual ones: the count of the `ci` jobs in the settings record (six, with the title check), the number of workflows in four inventory notes, the coverage file that was empty until WP1.6, the users of the Linux SDK image, and the parallelism attribute of xUnit v3. The two that this record found were corrected in the same branch: the note of the Docker Compose entry dated the version that the Dev Container and Docker Desktop ran (v5.8.1 on 2026-12-12, and the version field is not a pin), and the Dependabot entry no longer cites ADR-0013, which is about the security toolchain and does not discuss Dependabot (ADR-0020 does). Nothing was upgraded. The pinned versions in `tools/versions.yaml`, the lint images of `tools/lint/compose.yaml`, and the `.config/dotnet-tools.json` tools were not compared with their newest releases in this phase, and Dependabot proposes the updates that it can.

## Evidence

- The 46 squash commits of `phase/1-api-core` since the close-out of Phase 0 (`cd35156..3f4cc2f`, which the notes list), and the hosted runs of each pull request.
- [The Phase 1 test plan](../testing/phase-1-test-plan.md) and [the Phase 1 traceability report](../testing/traceability-phase-1.md).
- The evidence records of WP1.13: [the labs and the seed](../testing/evidence/2026-12-01-labs-and-seed-run.md), [the test plan](../testing/evidence/2026-12-12-phase-1-test-plan-run.md), [the settings, Pages, and notes](../testing/evidence/2026-12-12-settings-pages-and-notes-run.md), and [the applied settings](../testing/evidence/2026-12-12-applied-settings-run.md).
- [The release notes of v0.1.0](../releases/v0.1.0.md), generated with git-cliff over `cd35156..3f4cc2f`. The status close-out is the one commit after that range.

## Carry-over to Phase 2

- Create `phase/2-secure-ci` from `master` only after the phase pull request merges ([ADR-0003](../adr/0003-branch-and-work-package-protocol.md)), and start with WP2.0, the risk spikes.
- The image build of WP2.1 runs `Test-NoWindowsNativeRuntime.ps1` on the real publish output, which closes the condition of the license exception.
- WP2.3 adds dependency review, WP2.5 signs and attests the images, and WP2.6 adds the release workflow that can run the release notes in CI.
- Run `governance session --moment start` first, run the .NET steps in the pinned image on a machine without the SDK, and run DocFX before the first push of a documentation branch.
