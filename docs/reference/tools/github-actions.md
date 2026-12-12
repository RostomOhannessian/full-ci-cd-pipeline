---
title: "GitHub Actions"
description: "The CI service that runs this repository's build, test, documentation, governance, and onboarding workflows on every pull request, with a read-only token and SHA-pinned actions."
audience: [learners, contributors]
tier: A
tools: [github-actions, devcontainers-ci, dependabot, github-rulesets, governance-auditor]
introduced: "phase-1"
prerequisites: ["A clone of the repository", "The GitHub CLI, signed in, for step 2", "The .NET SDK 10.0.401 or the Linux image of the .NET SDK page, for step 4"]
estimated-time: "35 minutes"
last-verified: 2026-12-01
verified-against: { github-actions: "n/a" }
owner: "@RostomOhannessian"
---

# GitHub Actions

## Overview

GitHub Actions runs automation in response to events in a repository. A workflow is a YAML file in `.github/workflows`. It starts on an event, runs one or more jobs, and each job runs its steps on a fresh runner (checked 2026-12-01 on [Understanding GitHub Actions](https://docs.github.com/en/actions/get-started/understand-github-actions)). Here it builds, tests, lints, audits, and reports on every change before a person merges it.

| Concept | What it is | Where it appears here |
| --- | --- | --- |
| Event | What starts a run: `pull_request`, `push`, `schedule`, `workflow_dispatch` | Pull requests to `master` and `phase/**`, pushes to `master`, nightly and weekly schedules |
| Job and runner | Steps that run together on one virtual machine. Jobs run in parallel unless one needs another | Every job runs on `ubuntu-24.04` |
| Action | A reusable step, referenced as `owner/repo@version` | `actions/checkout`, `actions/setup-dotnet`, `actions/upload-artifact`, `devcontainers/ci` |
| Token permissions | The scopes of the job's `GITHUB_TOKEN` | `permissions: {}` at the top, then `contents: read` for each job |
| Status check | The result of a job on a pull request, which a ruleset can require | `Markdown style`, `Build and test`, `Governance auditors` |
| Environment | A named deployment target with its own rules and secrets | Planned: `publish` and `release` (WP2.2 to WP2.6) |

```mermaid
flowchart LR
  accTitle: How a pull request reaches the checks
  accDescr: A pull request to master or a phase branch starts four workflows. The ci workflow builds and tests, the docs workflow checks the documentation, the governance workflow runs the auditors, and the devcontainer workflow runs when the Dev Container or what it runs changes. Each job reports a status check, and the rulesets require 14 of them, which are six jobs of ci, seven jobs of docs, and the one job of governance. The devcontainer job is not required.
  PR["Pull request to master or phase/**"] --> CI["ci: build, test, format, license, contract"]
  PR --> DOCS["docs: Markdown, links, spelling, site, audit"]
  PR --> GOV["governance: status, trace, security, blast radius"]
  PR --> DC["devcontainer: onboarding, on matching paths"]
  CI -->|"6 jobs are required"| M["Merge"]
  DOCS -->|"7 jobs are required"| M
  GOV -->|"1 job is required"| M
```

## Decision rationale

The repository records no comparison with another CI service, so this page makes none. [Plan section 4.2](../../plans/implementation-plan.md) states the consequence: build, test, scan, sign, and publish happen in GitHub Actions, and deploy, verify, promote, and roll back happen in the cluster.
[ADR-0013](../../adr/0013-shift-left-security-toolchain.md) (proposed, accepted in WP2.5) sets the controls that every workflow must meet: SHA pinning, `persist-credentials: false`, least-privilege tokens, and no `pull_request_target` job that runs pull request code. It cites the tj-actions/changed-files and trivy-action compromises as the reason (checked 2026-10-04 in the ADR).

| Criterion | What was found |
| --- | --- |
| License | A hosted service under GitHub's terms, so the inventory records `service` |
| Maintenance | First-party. Actions pins come from Dependabot (`github-actions` ecosystem, weekly, [dependabot.yml](../../../.github/dependabot.yml)) |
| Cost | Standard GitHub-hosted runners are free and unlimited in public repositories (checked 2026-12-01 on [the runners reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)), and this repository is public |
| Trade-off | Jobs run on GitHub's machines, which cannot reach a cluster on a laptop. The plan moves deployment into the cluster for that reason |

## Setup tutorial

Actions needs no installation: a workflow file on the default branch or in a pull request switches it on. This tutorial reads the files and runs their commands locally.

**Prerequisites:** the prerequisites in the front matter.

1. Read the shape of a workflow. Open [ci.yml](../../../.github/workflows/ci.yml) and find the `on:` block, the top-level `permissions: {}`, the `concurrency` group, and the job `build-test`. A job lists its `runs-on`, `timeout-minutes`, `permissions`, and `steps`.
2. Look at the recent runs of one workflow.

   ```bash illustrative
   gh run list --workflow ci --limit 3
   ```

   Expected output has one row for each run, with its status, conclusion, title, workflow, branch, event, run ID, elapsed time, and start time (checked 2026-12-01).

3. Run the command of a job locally. The `docs` workflow runs the commands of the lint Compose file, so a local run is the CI result. This is the step of the `Markdown style` job:

   [!code-bash[Lint Markdown](../../../.github/workflows/docs.yml#markdown)]

4. Run the workflow rules of the governance auditor. These are the rules that the `governance` job runs on every pull request, restricted to the workflow rules.

   ```bash illustrative
   dotnet run --project tools/Governance.Auditor -- security --rule workflow-parse --rule workflow-permissions --rule action-pinning --rule workflow-secrets --rule checkout-credentials --rule pull-request-target --rule workflow-limits
   ```

   Expected output, with exit code 0 (checked 2026-12-01 in the Linux image):

   ```text
   security: passed (0 warnings).
   ```

**Cleanup:** none. Nothing is created.

## How this project uses it

| Workflow | Runs on | Jobs |
| --- | --- | --- |
| [ci.yml](../../../.github/workflows/ci.yml) | Pull requests, pushes to `master`, manual | `Build and test`, `Script tests`, `Contract lint`, `Format verification`, `License gate`, and `Conventional Commit title` for a pull request |
| [docs.yml](../../../.github/workflows/docs.yml) | The same, and nightly | `Markdown style`, `Internal links`, `Secret scan (full history)`, `Spelling`, `Diagrams`, `Documentation site`, `Documentation auditor`, and `External links` (nightly and manual only) |
| [governance.yml](../../../.github/workflows/governance.yml) | Pull requests, pushes to `master`, manual | `Governance auditors` |
| [devcontainer.yml](../../../.github/workflows/devcontainer.yml) | Changes to the Dev Container or what it runs, weekly, manual | `Dev Container onboarding` |

- **One shape for every job.** Each job sets `timeout-minutes`, asks for `contents: read` or nothing, and checks out with `persist-credentials: false`. Each workflow has a `concurrency` group that cancels a superseded run. The 15 checkout steps all set the option, and `governance security` fails when one does not.
- **Pinned actions.** Every action is pinned to a full commit SHA with its version beside it. The GitHub-owned actions are checkout 7.0.1, setup-dotnet 6.0.0, and upload-artifact 7.0.2, and the one third-party action is `devcontainers/ci`, which runs with `push: never` and a read-only token.
- **The same commands as a person.** A job runs the command of [AGENTS.md](../../../AGENTS.md). The docs workflow marks its commands with `# <name>` regions that tool pages include, so a command in the documentation is a command that CI runs:

  [!code-bash[Lint the OpenAPI contract](../../../.github/workflows/ci.yml#contract-lint)]

- **Untrusted text stays out of scripts.** The `Conventional Commit title` job reads the pull request title from an environment variable, and the governance job gets its commit range the same way.
- **Artifacts are short-lived.** `test-results` and `docs-preview` are kept for seven days. The site that a pull request builds is a preview. The `pages` workflow deploys the site from `master` once the maintainer has enabled Pages ([ADR-0051](../../adr/0051-github-pages-publication.md), [GitHub settings](../../governance/github-settings.md)).
- **The governance job.** It runs the status, traceability, usage, security, and blast-radius checks. It also publishes the blast-radius result as job outputs, and nothing consumes them yet, because job selection arrives with WP2.2. [Lab 8](../../labs/flag-a-destructive-migration.md) runs the same evaluator.

**Required checks.** In the repository settings, both rulesets require 14 checks: the six jobs of `ci`, the seven jobs of `docs` that run on a pull request, and the one job of `governance`, each reported by the GitHub Actions app. The maintainer applied them on 2026-12-12, and the GitHub API reads them back as the effective rules of `master` and of the phase branches (checked 2026-12-12, matching [governance/github/rulesets](../../../governance/github/rulesets/master.json)).
The nightly `External links` job and the `devcontainer` workflow, which runs only for the paths that it uses, are not required. A test fails when a ruleset and the jobs of the three workflows disagree ([ADR-0050](../../adr/0050-settings-as-code-prepared-for-the-maintainer.md), [GitHub settings](../../governance/github-settings.md)).

**Planned.** WP2.2 adds reusable workflows, job selection by blast radius, the `actionlint` and `zizmor` gates, and the `publish` and `release` environments. WP2.3 adds CodeQL and dependency review, WP2.4 image scanning, WP2.5 provenance and signing, and WP2.6 the release workflow ([Phase 2 plan](../../plans/phases/phase-2-secure-ci.md)).

## Validation and troubleshooting

`governance security` reads every workflow, and the `Governance auditors` job runs it on each pull request ([the rules](../governance-rules.md)).

| Symptom | Cause | Fix |
| --- | --- | --- |
| `action-pinning` error | An action or image is pinned by a tag | Pin the full commit SHA and keep the version in a comment. The repository setting that requires SHA pinning is on as well |
| `checkout-credentials` error | A checkout step lacks `persist-credentials: false` | Add it |
| `workflow-permissions` error | A write scope has no reason, or a job has no `permissions` block | Grant the narrowest scope in the job and record why |
| `workflow-limits` error | A job lacks `timeout-minutes`, or an artifact lacks `retention-days` | Add both |
| A required check stays pending | The job was renamed, so the name in the ruleset no longer matches | Keep job names stable, and change the ruleset and the name together |
| A job fails in CI and passes locally | CI sets `CI=true`, which turns on the locked restore, and the runner has a clean cache | Run with `CI=true`, or in the Linux image ([.NET SDK](dotnet-sdk.md)) |
| A pull request from a fork has no checks | Workflows from outside contributors wait for approval | The maintainer reads the change, then approves the run |

## Security and operations

- **Token.** The default token is read-only, every workflow starts with `permissions: {}`, and no workflow uses a secret beyond the platform token (rule `workflow-secrets`). Both settings are on in the repository (checked 2026-12-01 through the GitHub API: default workflow permission `read`, and Actions may not approve pull requests).
- **Untrusted code.** Every workflow uses `pull_request`, and none uses `pull_request_target`. GitHub warns that `pull_request_target` with a checkout of an untrusted pull request exposes the repository (checked 2026-12-01 on [the secure use reference](https://docs.github.com/en/actions/reference/security/secure-use)).
- **Supply chain.** The repository allows GitHub-owned actions, verified creators, and an explicit allowlist, requires SHA pinning, and requires approval for fork workflows ([GitHub settings](../../governance/github-settings.md)). GitHub's secure use reference now calls a workflow dependency lockfile, the file `.github/workflows/actions.lock` that `gh actions-lock` generates, the strongest protection, and says it supersedes SHA pinning for a repository that adopts it (checked 2026-12-01). The repository has no lockfile and has recorded no decision about one.
- **Review.** `/.github/` is in [CODEOWNERS](../../../.github/CODEOWNERS), and the blast-radius map marks a workflow change for security review and runs every job ([blast-radius-map.yaml](../../../governance/policies/blast-radius-map.yaml)).
- **Updates.** Dependabot opens weekly pull requests for the pinned actions ([Dependabot](dependabot.md)). Read the release notes before merging one, because a new version is code that runs with the repository token.
- **Docker socket.** No workflow mounts it, and the `linux-tests` service that does is for a developer machine only.

## Lab

[Lab 8: Add a destructive migration and watch the blast-radius evaluator flag it](../../labs/flag-a-destructive-migration.md) runs the evaluator that the `governance` job runs on every pull request. On a scratch branch you commit a migration whose `Up` method drops a column, run `governance blast-radius` against the base commit, and read the `destructive-migration` error. You then record the decision in an ADR, read the warning that remains, and delete the branch.

## Further research

- [Understanding GitHub Actions](https://docs.github.com/en/actions/get-started/understand-github-actions): workflows, events, jobs, actions, and runners (checked 2026-12-01)
- [Workflow syntax for GitHub Actions](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax): every key of a workflow file (checked 2026-12-01)
- [Secure use reference](https://docs.github.com/en/actions/reference/security/secure-use): tokens, script injection, untrusted code, and third-party actions (checked 2026-12-01)
- [GitHub-hosted runners reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners): the machines, their labels, and their cost (checked 2026-12-01)
- [Workflow dependency lockfiles](https://docs.github.com/en/actions/concepts/security/workflow-dependency-lockfiles): pinning every action and its dependencies (checked 2026-12-01)
