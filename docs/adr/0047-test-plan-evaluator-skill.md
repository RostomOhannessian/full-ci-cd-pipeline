---
title: "ADR-0047: Make the test-plan evaluator a read-only wrapper of governance trace and blast-radius, with no new command"
description: "Add the repository skill /test-plan-evaluator that runs governance trace in its comparing form and governance blast-radius, explains which requirements lack proof, and proposes cases and evidence, because the CLI already says what is missing and a skill must not become the policy engine."
status: accepted
date: 2026-12-01
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [governance-auditor, copilot-skills]
related-adrs: ["0018", "0021", "0022", "0030", "0045", "0046"]
evidence:
  - .github/skills/test-plan-evaluator/SKILL.md
  - tests/Governance.Auditor.Tests/RepositoryPolicyTests.cs
  - tests/Governance.Auditor.Tests/Fixtures/skills/test-plan-evaluator/expected-output.txt
  - docs/governance/ai-skills.md
  - docs/testing/evidence/2026-12-01-test-plan-evaluator-run.md
---

# ADR-0047: Make the test-plan evaluator a read-only wrapper of governance trace and blast-radius, with no new command

## Context and problem statement

[Plan section 13.2](../plans/implementation-plan.md) lists the skill `/test-plan-evaluator` for WP1.12: *runs `governance trace` and proposes test cases for uncovered requirements*, and
[ADR-0022](0022-generated-status-and-traceability.md) says that it reads `trace --all` to propose cases for what is missing. `REQ-AI-002` asks every repository skill to wrap deterministic tooling with a safe scope.
Two facts make the plan's sentence harder than it reads (checked 2026-12-01):

- `governance trace` without `--check` writes `docs/testing/traceability.md`, and `--all` changes the scope that it renders. A skill that runs `trace --all` as the plan words it would overwrite a committed, generated page with a different report,
  and a skill has no write scope ([the skill design rules](../governance/ai-skills.md)).
- `trace --check --all` does not write. It lists every active requirement without proof as `trace-missing-proof` (49 on the real register today, most of them delivered by later phases), and it adds one `trace-drift` finding,
  because the committed report is rendered without `--all`.

## Decision drivers

- The tool, and not the prompt, decides which requirement is in scope and whether it has proof (ADR-0021).
- The skill holds no write scope and can be shown to run only commands that exist.
- A requirement is never marked proven by a proposal, and a test is never tagged with an ID that it does not prove.
- No new command if the existing ones answer the question, because every command is code that the project maintains and an auditor must read closely.

## Considered options

1. A skill that runs `trace --check`, `trace --check --all`, `trace --check --phase`, and `blast-radius`, and proposes cases from the register and the strategy (chosen).
2. Add a command, for example `governance trace --list`, that prints the missing requirements with their modes and work packages, and let the skill wrap it.
3. A skill that runs `trace --all` and `git checkout`s the report afterwards.

## Decision outcome

Chosen option: **a read-only wrapper with no new command**, because the output of `trace --check --all` already names the requirement, its title, and the file, and the skill reads the register for the rest.

- The skill never runs `trace` without `--check`, and a test checks that every `trace` run that its text shows carries `--check`. Its answer to the `trace-drift` finding of `--all` is to call it noise and not to regenerate the report.
- A test runs `trace --check --all` over a fixture repository, compares the output with a reviewed file, and shows that the report on disk is byte for byte the same afterwards.
- The skill reads the `verification` modes of a requirement and the `kind` of its evidence entries to say which mode is still open, and it never changes a status. A requirement is `verified` only when every mode is proven, and the maintainer decides.
- The skill also runs `blast-radius`, which since [ADR-0046](0046-content-rules-of-the-blast-radius-evaluator.md) names the `tests` and `test-plan` documents that a change owes.
- The skill has the same structure as the other skills (purpose, inputs, allowed tools, read and write scope, procedure, outputs, failure behavior, prompt-injection controls, an example), and the structure tests of every skill run over it.

### Consequences

- Good: no code is added to the auditor, so no auditor change needs a close read for this skill, and the safe scope is checked by tests.
- Good: the output that the skill explains is a reviewed file, so a change to the wording of `trace` shows in review.
- Bad: `trace --check --all` prints one finding per requirement and a `trace-drift` finding that a person must learn to ignore. Mitigation: the skill says so, and the fixture shows it.
- Bad: the skill cannot list the open modes from the tool. It reads two registers and compares them, which is prompt logic. Mitigation: it only reports, a wrong answer cannot change a status, and `governance trace` stays the gate.
- Neutral: a later command that prints the modes (option 2) would move that comparison into code. This decision does not forbid it.

### Confirmation

- **WP1.12** delivers the skill, the structure tests over it (the commands exist, no write command, no Git write, untrusted inputs, a listed row that says `exists`), the fixture, and the test that the report is unchanged.
- The `governance` workflow runs the tests on every pull request, so the skill cannot drift from the commands.

## Pros and cons of the options

### A read-only wrapper with no new command

- Good: nothing new to maintain, and the scope is the smallest possible.
- Bad: the comparison of modes lives in the prompt.

### A new `governance trace --list` command

- Good: the comparison of modes is code with tests.
- Bad: a new command in the auditor, which needs a decision of its own, and the plan does not call for it.

### Run `trace --all` and restore the report

- Good: no drift finding.
- Bad: it writes a generated page and then undoes it, which is a write scope by another name, and a failed undo leaves a wrong report in the working tree.

## Revisit when

- The comparison of modes grows beyond what a prompt should hold, which is the trigger for a command (option 2).
- `governance trace` gets a form that prints findings without comparing the committed report.
- A skill host that runs this skill cannot run `dotnet`, and the skill needs a different way to read the output.

## Further reading

- [About agent skills](https://docs.github.com/en/copilot/concepts/agents/about-agent-skills): how a host loads a skill (checked 2026-12-01)
