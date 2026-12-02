---
title: "GitHub Copilot custom skills"
description: "The nine task skills of this repository, each a SKILL.md that wraps a deterministic command or a template and holds no policy of its own."
audience: [learners, contributors]
tier: B
tools: [copilot-skills, copilot-instructions, governance-auditor, documentation-auditor]
introduced: "phase-1"
prerequisites: ["A clone of the repository", "The .NET SDK 10.0.401 for steps 2 and 3", "A Copilot client that supports skills, to run one"]
estimated-time: "15 minutes"
last-verified: 2026-12-01
verified-against: { copilot-skills: "n/a" }
owner: "@RostomOhannessian"
---

# GitHub Copilot custom skills

## Overview

A skill is a folder with a `SKILL.md` file: instructions, and optionally scripts and resources, that Copilot loads when a task needs them. The Agent Skills specification is an open standard, and project skills live under `.github/skills`
(checked 2026-12-01 in [Agent skills](https://docs.github.com/en/copilot/concepts/customizations/agent-skills)). A client runs a skill by its name, as in `/documentation-auditor`. This repository keeps nine, and each one is thin: it runs a deterministic command or fills a template, and the command stays the source of truth.

| Skill | What it runs or fills | What it may write |
| --- | --- | --- |
| `adr-assistant` | The ADR template and the ADR index | One ADR and its index entry |
| `advanced-security-auditor` | `governance security` | Nothing |
| `ai-usage-recorder` | `governance usage`, and the session store | Its own records in the AI usage ledger |
| `blast-radius-evaluator` | `governance blast-radius` | Nothing |
| `documentation-auditor` | `documentation audit` | The missing sections of one tool page |
| `session-boundary-advisor` | `governance session` | Nothing |
| `session-handoff` | `governance status render`, the lint commands, `ai-usage-recorder`, and `governance session` | The status files, and the ledger through `ai-usage-recorder` |
| `test-plan-evaluator` | `governance trace --check` and `governance blast-radius` | Nothing |
| `tool-doc-author` | The tool page template and the inventory | One tool page and its inventory entry |

Every `SKILL.md` has the front matter keys `name` and `description` and nine sections: Purpose, Inputs, Allowed tools, Read and write scope, Procedure, Outputs, Failure behavior, Prompt-injection controls, and Examples. The table of [AI skills governance](../../governance/ai-skills.md) lists the skills with their work packages.

## Decision rationale

[ADR-0021](../../adr/0021-governance-auditor-cli.md) puts the policy in a command and keeps the skill as the explainer. [ADR-0030](../../adr/0030-session-boundaries-and-ai-paired-delivery.md), [ADR-0031](../../adr/0031-ai-usage-ledger-and-estimate.md), and [ADR-0047](../../adr/0047-test-plan-evaluator-skill.md) apply the same rule to sessions, usage, and the test plan.

| Criterion | What was found |
| --- | --- |
| License | A GitHub service, so the inventory records `service`. The skill files are repository files under the repository license ([ADR-0004](../../adr/0004-licensing-and-dependency-license-policy.md)) |
| Maintenance | The format is the open Agent Skills specification, and GitHub documents where each client reads skills (checked 2026-12-01). No external skill is installed: each one would first pass the review in [AI skills governance](../../governance/ai-skills.md) |
| Cost | Markdown files that are reviewed like code |
| Trade-off | A skill is prompt text, so it can misread an output. The tests therefore check its structure and run its command over a fixture, and no CI job depends on a skill to decide a merge |

## Setup tutorial

**Prerequisites:** a clone of the repository. Steps 2 and 3 need the .NET SDK that `global.json` pins.

1. List the sections of one skill. The folders of `.github/skills` are the nine skills of the table.

   ```bash illustrative
   grep '^## ' .github/skills/documentation-auditor/SKILL.md
   ```

   Expected output: the nine section headings, from `## Purpose` to `## Examples`.

2. Run the command that the skill wraps. The skill and CI run the same command. CI runs this step, which is a workflow step, so the lines below are YAML.

   [!code-bash[Audit the inventory, the tool pages, and every page](../../../.github/workflows/docs.yml#audit)]

3. Run the tests that check the documentation skill. `SkillTests` in `tests/Documentation.Auditor.Tests` checks its structure and runs its command over a fixture. `RepositoryPolicyTests` in `tests/Governance.Auditor.Tests` does the same for the skills that wrap a governance command, and it checks the structure of every skill.

   ```bash illustrative
   dotnet test --project tests/Documentation.Auditor.Tests --configuration Release --filter-class "*SkillTests"
   ```

   Expected output, without the `duration` line (checked 2026-12-01 on Linux):

   ```text
   Test run summary: Passed!
     total: 8
     failed: 0
     succeeded: 8
     skipped: 0
   ```

**Cleanup:** none.

## Further research

- [Agent skills](https://docs.github.com/en/copilot/concepts/customizations/agent-skills): what a skill is, which clients use it, and where it is stored (checked 2026-12-01)
- [Adding agent skills for GitHub Copilot](https://docs.github.com/en/copilot/how-tos/copilot-on-github/customize-copilot/customize-cloud-agent/add-skills): how to create a skill folder and its `SKILL.md` (checked 2026-12-01)
- [The Agent Skills specification](https://github.com/agentskills/agentskills): the open standard behind the format (checked 2026-12-01)
- [AI skills governance](../../governance/ai-skills.md): the design rules, the external skill review, and the prompt-injection controls of this repository
