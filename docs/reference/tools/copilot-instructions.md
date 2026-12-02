---
title: "GitHub Copilot custom instructions"
description: "The repository-wide and path-scoped instruction files that give Copilot the repository's rules for coding and review, kept short and pointing at the documents that decide."
audience: [learners, contributors]
tier: B
tools: [copilot-instructions, copilot-skills]
introduced: "phase-0"
prerequisites: ["A clone of the repository", "Docker, for the Markdown lint"]
estimated-time: "10 minutes"
last-verified: 2026-12-01
verified-against: { copilot-instructions: "n/a" }
owner: "@RostomOhannessian"
---

# GitHub Copilot custom instructions

## Overview

Custom instructions are Markdown files that Copilot reads as extra context, so that you do not repeat the same rules in every prompt. GitHub supports three kinds in a repository: repository-wide instructions in `.github/copilot-instructions.md`, path-specific instructions in `NAME.instructions.md` files under `.github/instructions`
that start with an `applyTo` glob, and agent instructions in `AGENTS.md` (checked 2026-12-01 in the [GitHub documentation](https://docs.github.com/en/copilot/how-tos/copilot-on-github/customize-copilot/add-custom-instructions/add-repository-instructions)). This repository uses all three, plus a review checklist:

| File | Applies to | What it holds |
| --- | --- | --- |
| [copilot-instructions.md](../../../.github/copilot-instructions.md) | Every request in the repository | The short list of rules: the doctrine, what is planned and what is built, what never to suggest, the session rule, and the checks to run |
| [instructions/](../../../.github/instructions/docs.instructions.md) | Files that match `applyTo` | Seven files for C# source, tests, docs, workflows, Terraform, Kubernetes manifests, and policies |
| [AGENTS.md](../../../AGENTS.md) | Coding agents | The long form: the repository map, the protocols, the commands, and the prohibited actions |
| [REVIEW.md](../../../REVIEW.md) | Human and AI reviewers | The checklist and the severity scale |

Three of the seven path-scoped files govern code that is planned. The Terraform rules apply from WP3.1, the policy rules from WP3.6, and the Kubernetes rules from WP3.8, and each file says so in its first lines.
The instruction files steer an assistant. They do not decide anything: the plan, the ADRs, and the deterministic checks stay authoritative ([plan section 13.1](../../plans/implementation-plan.md)).

## Decision rationale

No ADR records this choice. [Plan section 13.1](../../plans/implementation-plan.md) lists the files, and [AI skills governance](../../governance/ai-skills.md) explains how the repository configures AI help.

| Criterion | What was found |
| --- | --- |
| License | A GitHub service, so the inventory records `service`. The files are repository files under the repository license ([ADR-0004](../../adr/0004-licensing-and-dependency-license-policy.md)) |
| Maintenance | GitHub owns the format and changes it. The old 4,000-character limit on code review instructions was removed (GitHub changelog of 2026-06-12, checked 2026-10-04), and this repository still keeps `copilot-instructions.md` short |
| Cost | Plain Markdown that is reviewed like code. Nothing to install |
| Trade-off | Copilot may not follow an instruction in exactly the same way every time (checked 2026-12-01 in the [GitHub documentation](https://docs.github.com/en/copilot/concepts/prompting-and-context/custom-instructions)), so an instruction is guidance and never a gate. The gates are the CLIs and the CI checks |

## Setup tutorial

**Prerequisites:** a clone of the repository, and Docker for step 2.

1. List the path-scoped files and the paths that each one covers.

   ```bash illustrative
   grep -H '^applyTo' .github/instructions/*.instructions.md
   ```

   Expected output, with one line for each of the seven files:

   ```text
   .github/instructions/csharp.instructions.md:applyTo: "src/**/*.cs,src/**/*.csproj,src/**/*.props"
   .github/instructions/docs.instructions.md:applyTo: "docs/**/*.md,*.md,.github/*.md,.github/instructions/**/*.md,.github/skills/**/SKILL.md"
   .github/instructions/kubernetes.instructions.md:applyTo: "k8s/**/*.yml,k8s/**/*.yaml"
   .github/instructions/policies.instructions.md:applyTo: "policies/**/*.yml,policies/**/*.yaml,governance/policies/**/*.yml,governance/policies/**/*.yaml"
   .github/instructions/terraform.instructions.md:applyTo: "infra/**/*.tf,infra/**/*.tfvars,infra/**/*.hcl"
   .github/instructions/tests.instructions.md:applyTo: "tests/**/*"
   .github/instructions/workflows.instructions.md:applyTo: ".github/workflows/**/*.yml,.github/workflows/**/*.yaml"
   ```

2. Change a rule and lint it. The docs rules cover the instruction files themselves, so the Markdown lint reads them. CI runs this step, which is a workflow step, so the lines below are YAML.

   [!code-bash[Lint Markdown](../../../.github/workflows/docs.yml#markdown)]

   Expected output ends with `Summary: 0 issues in 0 files`.

3. Open a pull request with the change. Copilot code review reads the instruction files from the head branch of the pull request, so you can test a new rule in the pull request that introduces it ([AI skills governance](../../governance/ai-skills.md)).

**Cleanup:** none. Revert the edit of step 2 if you made one only to try the lint.

## Further research

- [Custom instructions for GitHub Copilot](https://docs.github.com/en/copilot/concepts/prompting-and-context/custom-instructions): the kinds of instructions and where each client reads them (checked 2026-12-01)
- [Adding repository custom instructions](https://docs.github.com/en/copilot/how-tos/copilot-on-github/customize-copilot/add-custom-instructions/add-repository-instructions): file names, `applyTo` globs, and which features read path-specific files (checked 2026-12-01)
- [Using custom instructions to unlock the power of Copilot code review](https://docs.github.com/en/copilot/tutorials/customize-code-review): what to write and what to leave out (checked 2026-12-01)
- [The AGENTS.md format](https://github.com/agentsmd/agents.md): the open format of agent instructions (checked 2026-12-01)
