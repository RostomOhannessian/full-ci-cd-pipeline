---
title: "Requirement traceability"
description: "How each requirement of the repository is linked to the tests and the evidence that prove it, how governance trace checks the links and generates the report, what in scope means, and what the check cannot tell you."
type: explanation
audience: [learners, contributors]
tools: [governance-auditor]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Requirement traceability

A claim such as "a stale `If-Match` is refused" is only as good as the test that shows it, and only useful if someone can find that test from the claim. In most projects the link between a requirement and its proof lives in a spreadsheet or in one person's memory, so it rots as soon as code moves. This repository keeps the link inside the tests and the evidence files themselves, and a command checks it on every pull request. This page explains how the links work and what the check does and does not tell you.

## The idea

Traceability is a path in both directions. From a requirement you reach the tests and records that prove it. From a test you reach the requirement that it protects. The path is only trusted if a tool walks it, so the repository has one.

| Term | Meaning here |
| --- | --- |
| Requirement | One testable statement with an ID of the form `REQ-<AREA>-<NNN>`, such as `REQ-API-003` |
| Register | [`requirements.yaml`](../requirements/requirements.yaml), with the statement, the work packages that deliver it, and its status |
| Trait | The attribute `[Trait("Requirement", "REQ-...")]` on a .NET test, which says what the test proves |
| Evidence | A file that proves what no automated test can, such as a manual review or a drill transcript, named in [`evidence.yaml`](../testing/evidence.yaml) |
| Proof | A tagged test or an evidence entry whose file exists |
| In scope | A requirement for which a missing proof is a failure and not a to-do |
| Status | `planned`, `in_progress`, `verified`, `deferred`, or `withdrawn`, as [the schema](../requirements/requirements.schema.json) lists |

```mermaid
flowchart LR
  accTitle: How governance trace builds the traceability report
  accDescr: The requirements register, the status file, the tests that carry a requirement trait, and the evidence register are the inputs of governance trace. It writes the traceability report and fails when an in-scope requirement has no proof, when a test names an unknown requirement, or when an evidence file is missing.
  Register[requirements.yaml] --> Trace{governance trace}
  Status[status.yaml] --> Trace
  Tests[Tests with a Requirement trait] --> Trace
  Evidence[evidence.yaml and its files] --> Trace
  Trace --> Report[traceability.md]
  Trace --> Exit[Exit code 1 on a missing proof]
```

## How this repository applies it

**The register is the source.** Each requirement in `requirements.yaml` has a statement, a source, the brief rows it helps satisfy, the work packages that deliver it, the kinds of verification that prove it, and a status. The register groups them into 21 areas, from `ARC` to `AI` (checked 2026-12-01). [The brief traceability table](../requirements/brief-traceability.md) ties each outcome of the original brief to the requirements that capture it, and those rows are locked: removing or weakening one needs the maintainer's approval.

**A test names its requirement.** A .NET test carries one or more Trait attributes. The architecture test `Every_requirement_has_at_least_one_rule_and_every_rule_has_a_violating_fixture` carries eight. A test in another language declares its IDs in a comment line that starts with `# requirements:` or `// requirements:`, which the tool reads in Pester, Chainsaw, Kyverno, Terraform, and k6 files ([ADR-0022](../adr/0022-generated-status-and-traceability.md)). This is why the other concept pages name a requirement beside each test.

**Evidence covers what a test cannot.** `REQ-ARC-002` says that no business logic lives in the composition root. The rules of the architecture tests hold the part that a machine can check. The rest is a reading of every file of the Api, recorded with its method in [the review of the composition root](../testing/evidence/2026-11-04-composition-root-review.md) and listed in the evidence register. An entry names the requirement, the kind of proof, a path that must exist, a summary, and the date it was recorded.

**The command walks the path.** `governance trace` reads the four inputs, decides what is in scope, and writes [the traceability report](../testing/traceability.md), which is generated and never edited by hand. [`TraceAnalyzer`](../../tools/Governance.Auditor/Trace/TraceAnalyzer.cs) fails for an in-scope requirement with no proof, for a test or an evidence entry that names an unknown requirement, for an evidence file that does not exist, and for a work package that the register names and the status file lacks. It warns when a requirement has proof, is fully delivered, and is still `planned`. The option `--check` fails when the committed report differs, `--all` puts every active requirement in scope to list what is still missing, and `--phase` does the same for one phase at its exit gate. The report at 2026-12-01 lists 123 requirements, 45 in scope and covered, none in scope with a missing proof, 29 covered before they are due, and 49 not yet due (the summary of [the report](../testing/traceability.md)). The tool is tested by `TraceTests`, `TraceCommandTests`, and `RepositorySelfCheckTests` (REQ-QUA-003).

**The scope rule keeps the check honest.** A requirement is in scope when every work package that delivers it is completed, or when its status is `verified`. A deferred or withdrawn requirement is never in scope. Most requirements are delivered across several work packages and phases, and a check that demanded proof as soon as the first package merged would fail for work that is planned and not yet built. When ADR-0022 considered that option on 2026-10-08, 34 of the 121 requirements had a completed work package and 29 of them had no tagged test. A requirement whose tests already exist shows as covered early, and one that is not due shows as not yet due, which is honest about planned work. The State column of the report takes one of five values.

| State | Meaning |
| --- | --- |
| Covered | A tagged test or an evidence entry exists, whether or not the requirement is due |
| Missing proof | The requirement is in scope and has no proof, which fails the check |
| Not yet due | The requirement is not in scope and has no proof yet |
| Deferred, Withdrawn | The status says so, and the requirement is never in scope |

## Trade-offs and what would break

- **The check counts proof and does not judge it.** `HasProof` in the analyzer is true when a tagged test or an evidence entry exists. A test can carry an ID and prove little, so the quality of proof comes from review, from the violating fixtures of the architecture rules, and from the mutation reports ([Testing pyramid and determinism](testing-pyramid-and-determinism.md)).
- **A requirement that many packages deliver is checked late.** It is not due until the last package completes, so ADR-0022 relies on early tags and on `trace --phase` at the phase exit gate. WP1.13 runs it at the exit of Phase 1 (planned).
- **The report changes whenever the data does.** A pull request that touches a test, an evidence entry, or the status file must also regenerate the page, and CI fails with a message that names the command.
- **A typo is a failure.** A test that names `REQ-API-33` fails the check, because the ID does not have the form `REQ-<AREA>-<NNN>`, and an evidence entry that points to a moved file fails it too.
- **The register is a locked promise.** The outcomes of the plan and the rows of the brief traceability table do not change without explicit maintainer approval, so a requirement that proves too hard is deferred through a decision and not rewritten.
- **A status can lag the proof.** The analyzer warns only when everything that delivers a requirement is completed and the status is still `planned`. A requirement `in_progress` may be partly met for a reason that its notes give.

The repository skill `/test-plan-evaluator` reads `trace --check` and `trace --check --all`, explains which requirements still lack proof, and proposes the tests and evidence that they need. It never writes a test, an evidence entry, or a status ([ADR-0047](../adr/0047-test-plan-evaluator-skill.md)).

## Where to go next

- [The testing strategy](../testing/strategy.md): how tests declare requirement IDs and where each suite runs.
- [The traceability report](../testing/traceability.md): the generated map, with the tests and evidence of every requirement.
- [The requirements register](../requirements/requirements.yaml) and [the brief traceability table](../requirements/brief-traceability.md): the source and the locked outcomes.
- [ADR-0021](../adr/0021-governance-auditor-cli.md) and [ADR-0022](../adr/0022-generated-status-and-traceability.md): the tool and the scope rule.
- [The Governance Auditor tool page](../reference/tools/governance-auditor.md): the commands of the tool.
- [Governance rules](../reference/governance-rules.md): the other governance commands.
- [Testing pyramid and determinism](testing-pyramid-and-determinism.md): what the proof looks like in the suites.
- [Clean Architecture boundaries](clean-architecture-boundaries.md): an example of requirements proved by rules with fixtures.
