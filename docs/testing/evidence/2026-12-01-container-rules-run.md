---
title: "Evidence record: the container, manifest, and Terraform rules of the security auditor (2026-12-01)"
description: "A dated record of the first pull request of WP1.12: what ran where, what the eight new rules of governance security report on the real repository and on the fixtures, the findings that shaped the policy, and what the run did not show."
type: evidence-record
date: 2026-12-01
status: verified
audience: [maintainers, contributors]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Evidence record: the container, manifest, and Terraform rules of the security auditor (2026-12-01)

This record is the evidence for the first pull request of WP1.12 (Auditor depth and AI skills): the eight rules of `governance security` that read Dockerfiles, Compose files, Kubernetes manifests, and Terraform,
the `containers` section of `governance/policies/security-policy.yaml`, and the tests that prove each rule on a file that passes and a file that fails
([ADR-0045](../../adr/0045-container-and-infrastructure-rules-of-the-security-auditor.md), [the rules reference](../../reference/governance-rules.md)). It says what ran where, so a reader can tell which host proved which claim.

## What ran where

The Windows host had only the .NET SDK 11.0.100 on 2026-12-01, and `global.json` pins 10.0.401, so no `dotnet` command of the repository could run natively. No host setting was changed.
Every .NET step ran in the pinned Linux SDK image (`mcr.microsoft.com/dotnet/sdk:10.0.401`, by its digest in `tools/lint/compose.yaml`), in a scratch copy of the repository inside a container, with `.git` kept for the commands that read the history.
The lint services ran on the Windows host with Docker Desktop 29.9.2.

| Where | Command | Result |
| --- | --- | --- |
| Linux SDK image | `dotnet test --project tests/Governance.Auditor.Tests/Governance.Auditor.Tests.csproj -c Release` | 730 passed, 0 failed. The first run of the new tests passed 100 of 100, and the only failure before the report was regenerated was `trace --check` |
| Windows, Docker Desktop | `docker compose -f tools/lint/compose.yaml run --rm linux-tests` | 2,425 passed, 0 failed, with coverage. The solution covers 97.44 percent of its lines (3,580 of 3,674), the Domain 99.63 percent, and the Application 99.54 percent, and the coverage gate passed |
| Linux SDK image | `dotnet format ProductCatalog.slnx --verify-no-changes --no-restore` | No changes. It found one missing space in a test on the first run, which was fixed |
| Linux SDK image | `dotnet nuget-license -i ProductCatalog.slnx -t -a governance/policies/license-policy.json -override governance/policies/license-overrides.json -err` | Passed, with no package added |
| Linux SDK image | `dotnet run --project tools/Documentation.Auditor -c Release -- audit` | Passed, 0 warnings and 18 notes of tool pages that WP1.13 owes |
| Linux SDK image | `pwsh tools/ci/Invoke-DocFx.ps1 -Command metadata` and `-Command build` | Passed, 0 warnings and 0 errors |
| Windows, Docker Desktop | `docker compose -f tools/lint/compose.yaml run --rm markdownlint`, `links`, `spelling`, `diagrams`, `secrets-worktree`, `secrets` | All passed: 0 issues, 0 errors, 0 words (after `heredoc`, `heredocs`, and `containerfile` joined the project dictionary), 27 diagrams, and no leak in the working tree or in 154 commits |
| Linux SDK image | `governance status validate`, `status render --check`, `usage validate`, `usage render --check`, `trace --check` | All passed |
| Linux SDK image | `governance security --base origin/phase/1-api-core` | Passed, 0 warnings, over the committed branch |
| Linux SDK image | `governance blast-radius --base origin/phase/1-api-core` | 28 changed paths, layers Tests and Tooling, flags `auditor-change` and `policy-change`, and the jobs `build-test`, `diagrams`, `docs-audit`, `docs-site`, `format`, `license`, `links`, `markdown`, `pr-title`, `secrets`, and `spelling`, each of which ran above |

## The new rules over the real repository

`governance security` ran the eight new rules over this repository as it is. It passed with no finding and no warning. The files that the policy names today are `.devcontainer/Dockerfile`, `compose.yaml`, and `tools/lint/compose.yaml`.
No file of `k8s/` or `infra/` exists yet, so the manifest and Terraform rules passed by reading nothing, which is why every rule also has a failing fixture (see below).

A test removes the two exceptions of the policy and runs the rules again. The repository then fails exactly two rules and nothing else: `container-user` for `.devcontainer/Dockerfile`, and `host-mounts` for the service `linux-tests` of `tools/lint/compose.yaml`, which mounts the Docker socket.
So the exceptions are the only thing that lets the repository pass, and each has its reason in the policy.

## The fixtures

Each rule has a conforming file that passes and a violating file that fails, with the line and the message checked. The fixtures are built in the tests and never stored in a file that a glob of the policy names, so the real repository never reads them.
A reviewed golden output, `Fixtures/skills/advanced-security-auditor/expected-container-output.txt`, shows what the skill explains for a Dockerfile, a Compose file, a manifest, and a Terraform stack that break 18 rules between them.

| Area | What the tests show |
| --- | --- |
| Reading | A Dockerfile with continuation lines, comments inside them, `ARG` before `FROM`, and both `ENV` forms. A manifest of several documents. Terraform with heredocs, comments, strings that hold braces and hash signs, one-line objects, interpolations, and for expressions. Blocks, objects, and strings that nest without end are refused, and so is a file that cannot be read |
| Rules | Every rule rejects each way of breaking it that the policy lists, passes the nearest conforming file, and a finding never shows a secret value |
| Policy | A missing section, an exception without a reason, and a pattern that is not valid are refused, and an exception covers exactly the file, the service, and the source that it names |
| YAML | The opt-in reads aliases and merge keys, an explicit key wins over a merged one, and an alias bomb stops at 50,000 nodes. Without the opt-in an anchor is still refused |

## Findings

- **`tools/lint/compose.yaml` uses a YAML anchor and a merge key**, which the shared reader refused (ADR-0021). The reader now has an opt-in with a node limit, and only the Compose reader passes it.
- **A relative bind mount is not a host path.** `compose.yaml` mounts `./identity/...` and `./observability/...`, and the lint file mounts the repository itself as `../..`. The rule defines a host path as a path outside the repository, so these pass, and the one mount that does not is the Docker socket.
- **The Dev Container Dockerfile sets no `USER`.** Its base image provides the user `vscode` (ADR-0025), so the policy has an exception with that reason, and no rule was weakened.
- **The session boundary check answered `stop` at the start**, because two untracked files exist that the maintainer's IDE created on 2026-11-07 (`launchSettings.json` under `src/Catalog.Api` and `tests/Catalog.Api.Tests`). They are expected, were never touched, and were never staged.
- **`dotnet nuget-license` is the command, and `dotnet tool run dotnet-nuget-license` is not**, which cost one retry.

## What the run did not show

- No Dockerfile of the API, no Terraform, and no manifest exists, so a rule has not met a real file of those kinds. The API image arrives in WP2.1, Terraform in WP3.1, and the manifests in WP3.8 (planned).
- The rules read each file as written. A setting that Kustomize adds in an overlay, or that a Terraform module hides, is not seen, and the plan keeps Trivy IaC, tflint, and Kyverno for that.
- The hosted checks of the pull request are not part of this record. The pull request body lists them.
