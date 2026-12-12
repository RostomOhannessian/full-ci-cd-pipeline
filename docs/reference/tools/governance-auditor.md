---
title: "Governance.Auditor"
description: "The repository's own command line that validates the status files, traces requirements to tests, audits security, estimates the blast radius of a change, and advises on session boundaries."
audience: [learners, contributors]
tier: B
tools: [governance-auditor, github-cli, copilot-skills]
introduced: "phase-1"
prerequisites: ["The .NET SDK 10.0.401", "A clone of the repository"]
estimated-time: "20 minutes"
last-verified: 2026-12-01
verified-against: { governance-auditor: "n/a" }
owner: "@RostomOhannessian"
---

# Governance.Auditor

## Overview

The Governance.Auditor is a .NET command line, built from [Governance.Auditor.csproj](../../../tools/Governance.Auditor/Governance.Auditor.csproj) as the `governance` command. A check that decides whether a pull request may merge must give the same answer on a laptop, in the Dev Container, and in CI, so every rule is code with tests, and every number or pattern is data in [governance/policies](../../../governance/policies/security-policy.yaml). The repository skills explain its output and never decide anything ([GitHub Copilot custom skills](copilot-skills.md)).

| Command | What it answers | Runs in CI |
| --- | --- | --- |
| `status validate`, `status render` | Is `status.yaml` valid, and is the generated `STATUS.md` what it renders? | Yes, with `render --check` |
| `trace` | Does every requirement that is due have a test or an evidence entry? The report is `docs/testing/traceability.md` | Yes, with `--check` |
| `test-summary` | What do the TRX test results say, as Markdown? | No |
| `security` | Secret patterns, workflow permissions, action pinning, `secrets.*` use, license policy, commit identity, and Dockerfile, Compose, manifest, and Terraform rules | Yes |
| `blast-radius` | Which layers, jobs, docs, and reviews a change needs, and whether it contains a destructive migration or a breaking contract change | Yes. Its outputs are not consumed until WP2.2 |
| `session` | Does the next task belong in a fresh session? It reads `status.yaml` and the local Git state only | No. It is advice |
| `usage` | `validate` and `render` the AI usage ledger, and `estimate` the remaining work | `validate` and `render --check` |
| `github-sync` | The difference between GitHub and the labels, milestones, and work-package issues of the repository. It writes only with `--apply` | No. It uses [the GitHub CLI](github-cli.md) |

Exit code 0 means every check passed, 1 means a check failed or the arguments were wrong, and 2 means the tool could not do its work. A nonzero code always means "do not merge". The [governance workflow](../../../.github/workflows/governance.yml) runs the CI commands with a read-only token.

## Decision rationale

[ADR-0021](../../adr/0021-governance-auditor-cli.md) records the choice, and [ADR-0022](../../adr/0022-generated-status-and-traceability.md), [ADR-0030](../../adr/0030-session-boundaries-and-ai-paired-delivery.md), [ADR-0031](../../adr/0031-ai-usage-ledger-and-estimate.md), [ADR-0045](../../adr/0045-container-and-infrastructure-rules-of-the-security-auditor.md), and [ADR-0046](../../adr/0046-content-rules-of-the-blast-radius-evaluator.md) extend it. It beat PowerShell scripts, third-party tools only, and a Marketplace action, because one engine, one test suite, and one set of policy files serve every check.

| Criterion | What was found |
| --- | --- |
| License | First-party code under the repository license, Apache-2.0 ([ADR-0004](../../adr/0004-licensing-and-dependency-license-policy.md)). It links two MIT packages, [System.CommandLine](dependency-catalog.md#systemcommandline) and [YamlDotNet](dependency-catalog.md#yamldotnet) |
| Maintenance | The project maintains it. The inventory records the version as `n/a`, because the tool is built from the source of each pull request |
| Cost | A build of one project. Nothing to install |
| Trade-off | A pull request that changes the tool is audited by the changed tool. The blast-radius map flags a change under `tools/Governance.Auditor/` for a close human read, and the threat model records the residual risk. `Governance auditors` is one of the 14 required checks of both rulesets, which the maintainer applied on 2026-12-12 ([ADR-0050](../../adr/0050-settings-as-code-prepared-for-the-maintainer.md), checked 2026-12-12) |

## Setup tutorial

**Prerequisites:** the .NET SDK that `global.json` pins. The commands run from the repository root, and `dotnet run` builds the tool first. `--help` lists the eight commands of the table.

1. Validate the status file.

   ```bash illustrative
   dotnet run --project tools/Governance.Auditor -- status validate
   ```

   Expected output, with exit code 0 (checked 2026-12-01):

   ```text
   status validate: passed (0 warnings).
   ```

2. Run the security auditor. Without `--base`, it cannot check the commits of a pull request, and it says so. Before you open a pull request, pass the branch that it targets, as in `--base origin/phase/1-api-core`.

   ```bash illustrative
   dotnet run --project tools/Governance.Auditor -- security
   ```

   Expected output, with exit code 0 (checked 2026-12-01):

   ```text
   warning [commit-identity] No --base was given, so no commit was checked. In a pull request, pass the base and head commits.
   security: passed (1 warnings).
   ```

3. Read a failure. Each finding is one line with its severity, rule, file, and the fix, and the summary follows. For example, `trace` fails when the report is older than the tests and the evidence. The fix is to run `trace` without `--check` and commit the result. Never edit a generated page by hand.

   ```text
   error [trace-drift] docs/testing/traceability.md: The report is not what the requirements, tests, and evidence give. Run 'governance trace' and commit the result.
   trace: failed (1 errors, 0 warnings).
   ```

**Cleanup:** none. `status render`, `trace`, and `usage render` write generated pages, so run them without `--check` only when you mean to commit the result.

## Further research

- [ADR-0021](../../adr/0021-governance-auditor-cli.md): the design, the hostile-input rules, and the alternatives
- [AGENTS.md](../../../AGENTS.md): the full list of commands and when to run each one
- [System.CommandLine overview](https://learn.microsoft.com/en-us/dotnet/standard/commandline/): the library that parses the commands (checked 2026-12-01)
- [YamlDotNet](https://github.com/YamlDotNet/YamlDotNet): the library that reads the policy and status files (checked 2026-12-01)
