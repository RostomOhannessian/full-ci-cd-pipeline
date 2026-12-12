---
title: "Evidence record: the test-plan evaluator skill (2026-12-01)"
description: "A dated record of the third pull request of WP1.12: what ran where, what the read-only commands of the skill report on the real repository, the check that they leave the traceability report unchanged, the findings, and what the run did not show."
type: evidence-record
date: 2026-12-01
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Evidence record: the test-plan evaluator skill (2026-12-01)

This record is the evidence for the third pull request of WP1.12 (Auditor depth and AI skills): the repository skill `/test-plan-evaluator`, its structure and fixture tests, and the status of `REQ-AI-002`
([ADR-0047](../../adr/0047-test-plan-evaluator-skill.md), [AI skills governance](../../governance/ai-skills.md)). It continues [the record of the second pull request](2026-12-01-blast-radius-rules-run.md).

## What ran where

The Windows host had only the .NET SDK 11.0.100, and `global.json` pins 10.0.401, so every .NET step ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by its digest in `tools/lint/compose.yaml`), in a scratch copy of the repository inside a container with `.git` kept.
The lint services ran on the Windows host with Docker Desktop 29.9.2. No host setting was changed.

| Where | Command | Result |
| --- | --- | --- |
| Linux SDK image | `dotnet test --project tests/Governance.Auditor.Tests/Governance.Auditor.Tests.csproj -c Release` | 823 passed, 0 failed |
| Windows, Docker Desktop | `docker compose -f tools/lint/compose.yaml run --rm linux-tests` | 2,518 passed, 0 failed, with coverage. The solution covers 97.44 percent of its lines (3,580 of 3,674), and the coverage gate passed |
| Linux SDK image | `dotnet format ProductCatalog.slnx --verify-no-changes --no-restore`, and the license gate `dotnet nuget-license` | No changes, and passed with no package added |
| Linux SDK image | `dotnet run --project tools/Documentation.Auditor -c Release -- audit`, and `pwsh tools/ci/Invoke-DocFx.ps1` (`metadata`, `build`) | Passed, 0 warnings and 0 errors |
| Windows, Docker Desktop | `markdownlint`, `links`, `spelling`, `diagrams`, `secrets-worktree`, `secrets` | All passed |
| Linux SDK image | `governance status validate`, `status render --check`, `usage validate`, `usage render --check`, `trace --check`, `security --base`, `blast-radius --base origin/phase/1-api-core` | All passed |

## What the skill reports on the real repository

The commands that the skill runs were run over this repository, from the committed state of `phase/1-api-core` plus this branch, and the report `docs/testing/traceability.md` was compared byte for byte before and after each one.

| Command | Exit code | What it reports |
| --- | --- | --- |
| `governance trace --check` | 1 before the report was regenerated, 0 after | One `trace-drift` finding while `REQ-AI-002` had changed its status and the report had not been regenerated, which is the stale-report case that the skill hands to the maintainer, and no missing proof |
| `governance trace --check --all` | 1 | 49 `trace-missing-proof` findings, which are the active requirements that no test or evidence proves yet and that later work packages deliver, and one `trace-drift` finding that the skill calls noise. The report was unchanged |
| `governance trace --check --phase 1` | 1 | 2 `trace-missing-proof` findings that WP1.13 owes: `REQ-API-008` (representative product flows and labs 1 to 3) and `REQ-DATA-007` (the seed command transcript). The report was unchanged |

The three runs left the working tree as it was. The test `The_test_plan_skill_fixture_gives_the_reviewed_output_and_leaves_the_report_unchanged` shows the same on a fixture repository, where the output of `trace --check --all` is a reviewed file.

## The tests of the skill

The structure tests of every skill (front matter, sections, commands that exist, no Git write and no edit, untrusted inputs, and the row in the AI skills record that says `exists`) now run over the new skill. Two tests are new. The first checks that every `trace` run in the text of the skill carries `--check`,
and that the skill forbids the writing form, edits to the registers and to `status.yaml`, and an invented requirement ID. The second runs `trace --check --all` over a fixture repository with one requirement that has no proof, one that is not yet due, and two that have proof, compares the output with `Fixtures/skills/test-plan-evaluator/expected-output.txt`, and shows that the report is unchanged.

## Findings

- **The plan's wording would overwrite a generated page.** `governance trace` without `--check` writes the report, and `--all` changes its scope, so a skill that ran `trace --all` as plan section 13.2 words it would need a write scope. The skill runs `trace --check --all`, which compares and never writes, and ADR-0047 records the decision. The plan is not amended.
- **The drift message names the writing form.** The finding says `Run 'governance trace' and commit the result`, and the skill treats that text as data and hands it to the maintainer.
- **`REQ-AI-002` is verified.** Its three modes are proven: the docs by the AI skills record and the structure tests that read every skill folder, the script by the tests that run the commands of the skills over fixtures, and the ci by the `governance` and `ci` workflows that run those tests on every pull request.
- **Two requirements of Phase 1 still lack proof.** `REQ-API-008` and `REQ-DATA-007` are delivered by WP1.13, which owes the labs and the seed transcript, and `trace --check --phase 1` at the phase exit gate fails until they exist.

## What the run did not show

- The skill ran as a set of commands and as text that the tests read. No Copilot host loaded it in this session, so how a host picks it from its description was not observed.
- The hosted checks of the pull request are listed in its body.
