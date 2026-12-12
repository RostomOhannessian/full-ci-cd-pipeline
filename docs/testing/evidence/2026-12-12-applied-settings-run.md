---
title: "Evidence record: the settings that the maintainer applied (2026-12-12)"
description: "A dated record of the first close-out pull request of WP1.13: the 14 required checks, the label, and the closed Issues that the maintainer applied, what was read back from GitHub, the finding about two omitted fields of the pull_request rule, the snapshot compared field by field, the github-sync dry run, the tests and gates and where they ran, and what the run did not show."
type: evidence-record
date: 2026-12-12
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-12
owner: "@RostomOhannessian"
---

# Evidence record: the settings that the maintainer applied (2026-12-12)

This record is the evidence for the pull request of WP1.13 (Learning content and phase exit) that records the settings which the maintainer applied on 2026-12-12: the 14 required checks of both rulesets, the label `migration:contract-phase`, and the closure of the Issues of the completed work packages ([ADR-0050](../../adr/0050-settings-as-code-prepared-for-the-maintainer.md)). It continues [the record of the settings, Pages, and notes](2026-12-12-settings-pages-and-notes-run.md), which prepared them as files. **This session changed no live setting.** The coordinating session applied the changes with the maintainer's explicit approval, and this session read the live state back, compared it with the repository, and recorded it.

## What ran where

The Windows host had only the .NET SDK 11.0.100 (and the runtime 10.0.15), and `global.json` pins 10.0.401, so no `dotnet` command of the repository ran natively through the SDK. The tests, the format check, and the governance and documentation commands ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by the digest in `tools/lint/compose.yaml`), in a scratch copy of the repository with `.git` kept. The `github-sync` dry run needs the signed-in GitHub CLI, which exists only on the host, so the host ran the dll that the image had published (`dotnet governance.dll github-sync --root .`, which the host runtime 10.0.15 loads). The `gh api` reads, the lint services, and the comparison scripts ran on the host. No host setting was changed, and the published folder was deleted afterwards.

## What the maintainer applied

| Change | How it was applied |
| --- | --- |
| The 14 required checks of `master protection` (24472816) and `phase branch protection` (24472817) | A `PUT` of the live JSON of each ruleset with only the list of required checks replaced. Strictness, code owner review, thread resolution, the bypass actor (the admin role, `pull_request` mode), and every other field were left as they were |
| The label `migration:contract-phase` | `governance github-sync --apply` |
| The closure of the Issues of the completed work packages (2 to 14, 24, and 25) | `governance github-sync --apply`. The command offers no way to apply only the label, so the 15 closures came with it, as the dry run of the earlier record said |

## What was read back

Each result is from `gh api` on 2026-12-12, run by this session after the apply step:

| Read | Result |
| --- | --- |
| `rulesets` | Two active rulesets: `master protection` (24472816) and `phase branch protection` (24472817), updated on 2026-12-12 |
| `rulesets/24472816` and `rulesets/24472817` | 14 required checks each: Markdown style, Internal links, Secret scan (full history), Spelling, Diagrams, Documentation site, Documentation auditor, Build and test, Script tests, Contract lint, Format verification, License gate, Conventional Commit title, and Governance auditors, all with integration id 15368. `current_user_can_bypass` is `pull_requests_only` |
| `rules/branches/master` and `rules/branches/phase%2F1-api-core` | The effective rules: `deletion`, `non_fast_forward`, `pull_request`, and `required_status_checks` with 14 checks for `master`, and `non_fast_forward`, `pull_request`, and `required_status_checks` with 14 checks for the phase branch |
| `labels` | 20 labels, and each one equals its entry in `labels.json` by name, color, and description, `migration:contract-phase` included |
| `issues?state=all` | Issues 2 to 14, 24, and 25 are closed (all on 2026-12-12), and Issue 15 is open |
| `milestones?state=all` | `Phase 0: Foundation` is closed, `Phase 1: API core` is open with 15 closed Issues and 1 open Issue, and the other milestones are open and empty |
| `codeowners/errors` | No error in the `CODEOWNERS` file of `master` |
| `pages` | HTTP 404: Pages is not enabled, and no environment exists yet |

## The finding: two omitted fields

The input files `governance/github/rulesets/master.json` and `phase.json` did not name two fields of the `pull_request` rule that the live rulesets have, `required_reviewers` (an empty list) and `require_extra_approval_for_unattributed_changes` (true). The Phase 0 `snapshot.json` held both. A `PUT` replaces the whole ruleset, so a `PUT` of the prepared files would have dropped the second field without any error, which is why the coordinating session sent the live JSON instead.

This pull request adds both fields to both files. A script then compared each file with the live ruleset after removing the volatile fields that the API adds (`id`, `source_type`, `source`, `node_id`, `created_at`, `updated_at`, `current_user_can_bypass`, and `_links`), with the keys of each object sorted: `master.json` equals ruleset 24472816, and `phase.json` equals ruleset 24472817. `RulesetRequiredCheckTests` has a new test that fails when a file lacks either field.

## The snapshot

`governance/github/snapshot.json` was updated from the live state: the date of the capture, and the 14 required checks of both rulesets. A script then compared every section of the file with the live values that `gh api` returned, with the keys sorted:

| Section | Source | Result |
| --- | --- | --- |
| `repository` (visibility, default branch, features, merge options, merge messages, and the 16 topics) | `repos/OWNER/REPO` | Equal |
| `security` (secret scanning, push protection, private vulnerability reporting, Dependabot alerts, Dependabot security updates) | `repos/OWNER/REPO`, `private-vulnerability-reporting`, and `vulnerability-alerts` | Equal |
| `actions` (permissions, SHA pinning, the selected actions, fork approval, the default token, and the approval of pull requests) | `actions/permissions` and its four sub-resources | Equal |
| `immutable_releases` | `immutable-releases` | Equal |
| `rulesets` | `rulesets/24472816` and `rulesets/24472817` | Equal |

The file holds no token, no key, and no email address (a scan for token prefixes, private key headers, and the shape of an email address found nothing).

## The github-sync dry run

`governance github-sync` without `--apply`, run on the host against the repository on the branch of this pull request:

```text
github-sync: RostomOhannessian/full-ci-cd-pipeline
github-sync: GitHub already matches the repository.
github-sync: passed (0 warnings).
```

It was **not** run with `--apply`.

## The tests and the gates

| Where | Command | Result |
| --- | --- | --- |
| Linux SDK image | `dotnet test --project tests/Governance.Auditor.Tests --configuration Release` after a locked restore with `CI=true` | 829 tests passed (827 before, plus the two cases of the new test). The first run after the edits of the registers failed one test, `Every_in_scope_requirement_has_proof_and_the_traceability_report_is_current`, which is correct, because the requirement register and the evidence register had changed and the generated report was stale. It passed after `governance trace` wrote the report again |
| Linux SDK image | The six tests of `RulesetRequiredCheckTests` (the two cases of the new test are the fields of the `pull_request` rule) | 6 passed, 0 failed |
| Linux SDK image | `dotnet build tests/Governance.Auditor.Tests --configuration Release` | 0 warnings, 0 errors |
| Linux SDK image | `dotnet format ProductCatalog.slnx --verify-no-changes --no-restore` | No change needed |
| Linux SDK image | `governance status validate`, `status render`, `usage validate`, `usage render`, `trace`, and `trace --phase 1 --output docs/testing/traceability-phase-1.md`, then each with `--check` | All passed with 0 warnings. `STATUS.md` and the two traceability reports were written by the tool and not by hand, and `AI-USAGE.md` did not change |
| Linux SDK image | `governance security --base origin/phase/1-api-core` and `governance blast-radius --base origin/phase/1-api-core` on the commit | Both passed with 0 warnings. The blast radius names the layer Tests, the flags `auditor-change` and `policy-change`, the reviews `codeowners`, `governance-tooling`, and `security-review`, and the jobs of the documentation and build gates, and not the Dev Container job |
| Linux SDK image | `dotnet run --project tools/Documentation.Auditor -- audit` (built from the lock file) | 0 warnings and 0 notes |
| Linux SDK image | `Invoke-DocFx.ps1 -Command metadata` and `-Command build`, after a locked restore of the solution | 0 warnings and 0 errors |
| Windows host | The Docker lint services `markdownlint`, `links`, `spelling`, `diagrams`, `secrets`, and `secrets-worktree` | markdownlint: 0 issues in 230 files. links: 4,031 total, 0 errors. spelling: 0 issues in 265 files. diagrams: 40 files, 0 failed. secrets: 193 commits scanned, no leaks. secrets-worktree: no leaks |

## What the run did not show

- **A pull request under the 14 required checks.** This pull request is the first one that runs under them, and its own checks are recorded in its description, not here.
- **A required check that blocks a merge.** Nobody opened a pull request with a failing required check on purpose, so the proof that a failing check blocks is the effective rules that the API reports, and not a blocked merge. The earlier smoke test of Phase 0 showed the behavior for three checks ([the settings record](../../governance/github-settings.md)).
- **The `CODEOWNERS` entries.** They are prepared and take effect when the file reaches `master`, so GitHub has not asked for the review of an auditor path yet.
- **Pages.** It is not enabled (the `pages` read above is HTTP 404), and the first deployment and the look of the banner in a browser are not shown.
- **The bypass.** Nobody used it in this session. The record of the phase pull request says what the `master` ruleset reports for it.
