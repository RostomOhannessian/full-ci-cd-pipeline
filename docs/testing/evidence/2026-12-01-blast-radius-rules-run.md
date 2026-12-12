---
title: "Evidence record: the content rules of the blast-radius evaluator (2026-12-01)"
description: "A dated record of the second pull request of WP1.12: what ran where, a drill of the destructive-migration rule and the contract rule against a scratch clone with a real Git range, how the two real migrations are judged, the Dev Container path check, and what the run did not show."
type: evidence-record
date: 2026-12-01
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Evidence record: the content rules of the blast-radius evaluator (2026-12-01)

This record is the evidence for the second pull request of WP1.12 (Auditor depth and AI skills): the rules `destructive-migration` and `contract-breaking` of `governance blast-radius`, the `content-rules` section of `governance/policies/blast-radius-map.yaml`,
the document `test-plan`, and the test that compares the path filter of a workflow with the map
([ADR-0046](../../adr/0046-content-rules-of-the-blast-radius-evaluator.md), [the rules reference](../../reference/governance-rules.md)). It continues [the record of the first pull request](2026-12-01-container-rules-run.md).

## What ran where

The Windows host had only the .NET SDK 11.0.100, and `global.json` pins 10.0.401, so every .NET step ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by its digest in `tools/lint/compose.yaml`), in a scratch copy of the repository inside a container with `.git` kept.
The lint services ran on the Windows host with Docker Desktop 29.9.2. No host setting was changed.

| Where | Command | Result |
| --- | --- | --- |
| Linux SDK image | `dotnet test --project tests/Governance.Auditor.Tests/Governance.Auditor.Tests.csproj -c Release` | 816 passed. The first run found three tests of the old map that held no `content-rules` section (now required), the golden output that gained `test-plan`, and a `trace-drift` after new tests |
| Windows, Docker Desktop | `docker compose -f tools/lint/compose.yaml run --rm linux-tests` | 2,511 passed, 0 failed, with coverage. The solution covers 97.44 percent of its lines, and the coverage gate passed |
| Linux SDK image | `dotnet format ProductCatalog.slnx --verify-no-changes --no-restore` | No changes |
| Linux SDK image | `dotnet nuget-license -i ProductCatalog.slnx -t -a governance/policies/license-policy.json -override governance/policies/license-overrides.json -err` | Passed, with no package added |
| Linux SDK image | `dotnet run --project tools/Documentation.Auditor -c Release -- audit`, and `pwsh tools/ci/Invoke-DocFx.ps1` (`metadata`, `build`) | Passed, 0 warnings and 0 errors |
| Windows, Docker Desktop | `markdownlint`, `links`, `spelling`, `diagrams`, `secrets-worktree`, `secrets` | All passed (`unjudgeable` was reworded, because the dictionary does not hold it) |
| Linux SDK image | `governance status validate`, `status render --check`, `usage validate`, `usage render --check`, `trace --check`, `security --base`, `blast-radius --base origin/phase/1-api-core` | All passed. The blast radius of this pull request is 25 paths, the flags `auditor-change` and `policy-change`, and every job that it names ran above |

## The two real migrations

`governance blast-radius --path` over `InitialCreate` and `CaseSensitiveIdempotencyKeys` passes both, with the flag `migration` and no `migration-destructive`. The second one drops a primary key, alters two columns, and adds the key again,
and it is judged by what it does: the type, the length, and the nullability do not change, only the collation, and a dropped and re-created key is not a dropped column. Two tests prove that the judgment reads the file. The first changes the first `type` of the real text from `varchar(128)` to `varchar(64)`, and the rule reports
`from varchar(128) to varchar(64)`. The second adds a `DropColumn` before the `AddPrimaryKey`, and the rule reports the column. `--all-files` over the whole repository reports no destructive migration either.

## A drill with a real Git range

A script cloned the repository inside the container and ran the built command over real commits (`--base <commit> --head HEAD`, with `git ls-tree`, `git show`, and `git merge-base` answering). This is the scenario of lab 8, which WP1.13 writes.

| Step | Change | Result |
| --- | --- | --- |
| 1 | A migration `20261201150000_DropProductNotes` whose `Up` calls `DropColumn` on `Products.Description` | Exit 1, `error [destructive-migration]` at the line of the call, with the flags `migration` and `migration-destructive` and the review `migration-contract-phase` |
| 2 | The same migration and an ADR that names it | Exit 0, `warning [destructive-migration]` that names the ADR and still asks for the label and the code owner review |
| 3 | A later commit that only touches the migration, with the drop in the base | Exit 0, no finding and no destructive flag, because the base already had the operation |
| 4 | A commit that renames the first path of the authored contract | Exit 0, `warning [contract-breaking]` (`the path paths > /api/v1/categories was removed`), the flags `contract-breaking` and `contract-change`, and the reviews `breaking-change`, `contract-review`, and `codeowners` |

## The Dev Container path check

`Every_path_that_can_start_the_dev_container_job_requires_it_in_the_map` reads the filter of `.github/workflows/devcontainer.yml` for `pull_request` and for `push`, and shows that the two lists are the same, and that every path of them requires the job `devcontainer` in the map.
It passed on the map as it was, so the paths of WP1.11 (`observability/**`, `scripts/**`, `identity/**`, `compose.yaml`) are covered. A second test fails when a rule leaves the job out: it removes `devcontainer` from the `scripts` rule and shows that `scripts/** does not require devcontainer`.
A third test applies the same check to every workflow that has a path filter, and it fails if none has one, so it cannot pass by reading nothing.

## Findings

- **The map needed a required section.** A map without `content-rules` is refused, so the rules cannot pass by reading no list. Three tests held maps without it and were updated.
- **`blast-radius` now exits 1.** It exited 0 for every change that it could read. The `governance` workflow already runs it and fails the job on a nonzero code, so it needs no change and no new permission.
- **The label `migration:contract-phase` does not exist** in `governance/github/labels.json`, and the offline tool cannot see a label. The output asks for it by name. Adding it is a settings change for the maintainer.
- **A reader that is not a compiler.** An operation that a helper method builds is not seen, and the reference page and ADR-0046 say so.
- **The environment.** A leftover `_site` folder of a DocFX build inside the scratch copy made the container rules read copies of the repository, so the scratch folder is cleaned before the tests.

## What the run did not show

- No migration that a person wrote beyond the two real ones and the fixtures. The first real contract step will show whether the reader needs a construct that it does not know.
- The hosted `governance` job over a pull request with a destructive migration. The drill ran the same command with the same arguments over real commits.
- The N-1 job and the rehearsal of a contract step (WP4.4 and WP4.6, planned). `REQ-DATA-008` stays in progress until then.
- The hosted checks of the pull request are listed in its body.
