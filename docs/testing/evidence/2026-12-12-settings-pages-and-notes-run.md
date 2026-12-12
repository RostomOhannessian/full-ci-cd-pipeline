---
title: "Evidence record: the settings as code, the Pages workflow, and the release notes (2026-12-12)"
description: "A dated record of the fourth pull request of WP1.13: what ran where, the required checks read from the live settings, the github-sync dry run, the tests of the rulesets and the Pages workflow, the DocFX build with the banner, the release notes that git-cliff wrote, and what the run did not show."
type: evidence-record
date: 2026-12-12
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-12
owner: "@RostomOhannessian"
---

# Evidence record: the settings as code, the Pages workflow, and the release notes (2026-12-12)

This record is the evidence for the stacked branch `wp/1.13-settings-as-code` of WP1.13 (Learning content and phase exit): the required checks, the label, and the code owner entries ([ADR-0050](../../adr/0050-settings-as-code-prepared-for-the-maintainer.md)), the Pages workflow and its banner ([ADR-0051](../../adr/0051-github-pages-publication.md)), and git-cliff with the notes of `v0.1.0` ([ADR-0052](../../adr/0052-release-notes-with-git-cliff.md)). It continues [the record of the test plan](2026-12-12-phase-1-test-plan-run.md). **Nothing here changed GitHub.** No setting was applied, Pages was not enabled, and no tag was created.

## What ran where

The Windows host had only the .NET SDK 11.0.100 (and the runtime 10.0.15), and `global.json` pins 10.0.401, so no `dotnet` command of the repository ran natively through the SDK. Every build and test ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by the digest in `tools/lint/compose.yaml`), in a scratch copy of the repository. The `github-sync` dry run needs the signed-in GitHub CLI, which exists only on the host, so the host ran the dll that the image had built (`dotnet governance.dll github-sync --root .`, which the host runtime 10.0.15 can load). The lint services, the Pester tests, and git-cliff ran on the host with Docker Desktop. No host setting was changed.

## The required checks, read from the live settings

`gh api repos/RostomOhannessian/full-ci-cd-pipeline/rulesets` listed two active rulesets, `master protection` (24472816) and `phase branch protection` (24472817). Both required three checks. The check runs of the head of pull request 62 (`gh api repos/.../commits/<sha>/check-runs`) gave the names that GitHub reports and the app that reports them:

| Check name | Reported by | Required now | Required in the prepared files |
| --- | --- | --- | --- |
| Markdown style, Internal links, Secret scan (full history) | GitHub Actions (15368) | yes | yes |
| Spelling, Diagrams, Documentation site, Documentation auditor | GitHub Actions (15368) | no | yes |
| Build and test, Script tests, Contract lint, Format verification, License gate, Conventional Commit title | GitHub Actions (15368) | no | yes |
| Governance auditors | GitHub Actions (15368) | no | yes |
| External links | GitHub Actions (15368), skipped on a pull request | no | no (nightly) |
| Dev Container onboarding | GitHub Actions, runs only for the paths of the Dev Container | no | no (path filter) |

The live `master` ruleset also holds `require_extra_approval_for_unattributed_changes` and `required_reviewers`, which the file in the repository never named, and they have their default values. The prepared files change only the list of required checks.

## The github-sync dry run

`governance github-sync` without `--apply`, run on the host against the repository on this branch:

```text
github-sync: RostomOhannessian/full-ci-cd-pipeline
  would create the label 'migration:contract-phase'.
  would issue #2 (WP1.0): close it, because WP1.0 is completed.
  ... (the same line for the issues #3 to #14, #25 and #24, because their work packages are completed)
github-sync: dry run. 16 changes would be made. Run again with --apply to make them.
github-sync: passed (0 warnings).
```

That is one label and 15 Issues (2 to 14, 24, and 25). The command offers no way to apply only the label, so `--apply` closes the 15 Issues too. It was **not** run with `--apply`, because it needs the maintainer's approval and refuses to run in GitHub Actions.

## The tests

| Where | Command | Result |
| --- | --- | --- |
| Linux SDK image | `dotnet test --project tests/Governance.Auditor.Tests` | 827 passed, 0 failed. The new `RulesetRequiredCheckTests` fail before the files change (the rulesets did not require the jobs, and the label set lacked the label), and they pass after |
| Linux SDK image | `dotnet test --project tests/Documentation.Auditor.Tests` | 271 passed, 0 failed. The new `PagesWorkflowTests` check the triggers, the permissions, the pins, the condition of the deploy job, the build commands, and the banner |
| Linux SDK image | `BlastRadiusTests` (every code owner path is covered by a rule that asks for the review) | Passed after the map asked for the review of the two auditors and of their test projects |
| Linux SDK image | `governance security` through `Every_workflow_passes_the_permission_pinning_secret_and_limit_rules` | The first run failed with two errors, because `pages.yml` grants `pages` and `id-token` write access. The two entries of `security-policy.yaml`, each with a reason, are the fix |
| Linux SDK image | `WorkflowRuleTests` (two tests that replace the empty list of write exceptions in the real policy) | Failed once the real policy held the two entries, because the replace found nothing. The tests now name their own list in place of the real one |
| Linux SDK image | `dotnet format whitespace`, `dotnet format --verify-no-changes`, and `dotnet nuget-license ... -err` | No change needed, and no license finding |

## The DocFX build with the banner

`Invoke-DocFx.ps1 -Command metadata` and `-Command build` in the same image, with the template layer `docs/_template` added: no warning and no error. `_site/public/main.js` holds the banner text, `_site/public/main.css` holds the style, and the modern template loads `main.js` and calls its `start` hook (read in `docfx.min.js` of DocFX 2.81.0: `let{start:c}=await M();c?.()`). The first build failed with one warning, a link from ADR-0050 to this record before it existed, and the warning went away with the file. Nobody opened the built site in a browser, so the look of the banner is not shown.

## The release notes

The command that the runbook documents, `docker compose -f tools/lint/compose.yaml run --rm release-notes`, ran on the host. git-cliff 2.14.2 came from the image `ghcr.io/orhun/git-cliff/git-cliff` by the digest `sha256:1e696a38…`, which reports `git-cliff 2.14.2`. The range was `cd35156..origin/phase/1-api-core`, which holds 41 commits and no merge commit (`git rev-list --count` and `--merges --count`).

- The file `docs/releases/v0.1.0.md` has 41 entries under Features, Fixes, and Documentation, one for each squash commit, each with its body.
- The entry of pull request 26 reads "Add the session boundary check and plan amendment 2.1.0", with the two bullets of the correction, and no other message was changed.
- The first drafts failed markdownlint (a heading without a blank line, double blank lines, a bare `Result<T>` read as HTML) and cspell (`usecase`, a metric name in a body). The postprocessors, the backticks for the generic type, and the word in the dictionary fixed them, and `markdownlint`, `spelling`, and `links` pass on the file.
- The file is a **draft of the notes**: it covers the history through pull request 62 and not the pull requests that follow it. The command must run again after the last pull request of Phase 1 merges ([the runbook](../../runbooks/release-notes.md)).

## What the run did not show

- **The live rulesets, the label, and CODEOWNERS.** None is applied, so no pull request has shown a required check that the rulesets did not require before, and the code owner entries have not yet asked for a review.
- **Pages.** The workflow did not run, because it runs from `master`, and Pages is not enabled. The first deployment, the page at the address, and the look of the banner in a browser are the maintainer's proof.
- **The hosted run.** The hosted workflows run on a pull request, and nothing was pushed.
- **A signed git-cliff archive.** The image is pinned by digest. The `.sha512` and `.sig` files of the archive were not downloaded or checked.
- **Notes against the final history.** The notes are a draft until the last pull request of the phase merges.
