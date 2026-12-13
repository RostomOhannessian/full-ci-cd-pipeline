---
title: "ADR-0046: Read the content of a change in the blast-radius evaluator to find a destructive migration and a breaking contract change"
description: "Add two rules to governance blast-radius that read the files of a change at both ends, fail a destructive migration that no ADR or runbook records, warn about a possible breaking change of the contract, and name the test-plan evidence a change owes, with the policy in the blast-radius map."
status: accepted
date: 2026-12-01
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [governance-auditor, efcore, oasdiff, openapi, yamldotnet]
related-adrs: ["0017", "0021", "0033", "0036", "0042", "0045"]
evidence:
  - governance/policies/blast-radius-map.yaml
  - tools/Governance.Auditor/BlastRadius/ChangeRules.cs
  - tools/Governance.Auditor/BlastRadius/MigrationReader.cs
  - tools/Governance.Auditor/BlastRadius/OpenApiChanges.cs
  - tools/Governance.Auditor/BlastRadius/ChangeContent.cs
  - tests/Governance.Auditor.Tests/DestructiveMigrationTests.cs
  - tests/Governance.Auditor.Tests/ContractChangeTests.cs
  - tests/Governance.Auditor.Tests/BlastRadiusPolicyTests.cs
  - docs/testing/evidence/2026-12-01-blast-radius-rules-run.md
---

# ADR-0046: Read the content of a change in the blast-radius evaluator to find a destructive migration and a breaking contract change

## Context and problem statement

The blast-radius evaluator of [ADR-0021](0021-governance-auditor-cli.md) maps the paths of a change to layers, jobs, documents, and reviews, and it flags a migration by its path. Plan section 8.10 asks for more:
*the blast-radius evaluator flags destructive operations in migration diffs, and a flagged pull request requires the `migration:contract-phase` label, an ADR or a runbook entry, and CODEOWNERS review.*
Plan section 10.1 lists the oasdiff suites that compare the contract, and WP1.12 adds contract-change detection and the documents and the test-plan evidence that a change owes. The requirements are `REQ-DATA-008` (destructive schema changes use expand and contract) and `REQ-CI-002`.
A path cannot say whether a migration drops a column or adds one, so the evaluator has to read the change. The facts that shaped the design (checked 2026-12-01):

- The repository has two migrations. `InitialCreate` creates the schema, and `CaseSensitiveIdempotencyKeys` drops the primary key of `IdempotencyRecords`, alters two key columns (the collation changes and the type, the length, and the nullability do not), and adds the primary key again.
  The runbook calls both expand steps ([the migration runbook](../runbooks/database-migration.md), [ADR-0036](0036-idempotency-store.md)), so a rule must judge the second one as it is and not by the word `Drop`.
- `Down` is never run in a deployment, and every `Down` drops what `Up` created, so only `Up` can be a contract step.
- The auditors are offline. They cannot see the labels of a pull request, and they cannot run `oasdiff`, which is a container image ([ADR-0017](0017-contract-first-api-design.md)).
- The label `migration:contract-phase` is not in `governance/github/labels.json`, and creating a label is a settings change that needs the maintainer.
- WP1.9 showed that a job can start for a path that the map does not name, and a defect slipped through (the notes of WP1.11 repeat the lesson).

## Decision drivers

- A destructive migration cannot merge without a recorded contract step (REQ-DATA-008), and the check is deterministic and offline.
- The list of destructive operations is data in the policy, and a test fails when the rule and the policy disagree.
- A check that cannot answer fails the tool (exit 2), and never passes.
- A rule that guesses must say so, and a deliberate change of the contract must stay possible before the first release.
- No new package.

## Considered options

1. Read the files of the change in the evaluator, judge the `Up` method of each migration and the contract against its base, and keep the lists in the map (chosen).
2. Generate the SQL of the migrations with `dotnet ef migrations script` and scan it.
3. Flag by path only and ask for the label, as before.

## Decision outcome

Chosen option: **read the content**, because it is the only option that is offline, fast, and exact about the two migrations that exist.

The design:

- **A reader of the change.** `ChangeContent` reads a file at the end of the change and at the commit where the change branched off. A file that is not in a commit gives null, through `git ls-tree`, which answers with an empty list for an absent path and fails only for a real problem. Every other failure is an error of the tool, so a rule never passes because Git could not answer. A list of paths and `--all-files` read the working tree and have no base.
- **`destructive-migration`.** It reads the `Up` method of each migration that the change adds or changes (the folder `Migrations`, without the designer and the model snapshot), after hiding comments and strings. It reports a dropped or renamed table or column, a column that is narrowed (a type that is not a widening, a shorter length, a lower precision, nullable to NOT NULL, or Unicode removed), a column that is added as NOT NULL without a default, a nullable flag, a computed column, or a row version (a table that the same migration creates is exempt), and raw SQL that drops, renames, truncates, deletes, or alters a column, because it cannot judge that.
  A change of the collation alone is not narrowing, and neither is a dropped and re-created key, so the two real migrations pass. An operation that the base already had is not reported again, so touching an old migration does not raise an old alarm.
- **Evidence.** A destructive migration is an error unless the change also holds an ADR or a runbook file (`docs/adr` or `docs/runbooks`) that names the migration by its identifier or its class. With such a file it is a warning that still asks for the label `migration:contract-phase` and for code owner review, because the offline tool cannot see either. Touching an unrelated page is no evidence.
- **Exit codes.** `governance blast-radius` now exits 1 for an error of a content rule, as `governance security` does for a rule. It used to exit 0 for every change that it could read. The `governance` workflow needs no change, because it already runs the command and fails the job on a nonzero code.
- **`contract-breaking`.** For each `contracts/openapi/**/*.openapi.yaml` that the change touches, it compares the base and the head as trees and flags a removed path, operation, successful response, request body type, property, or schema, a changed type or format, a lost enum value, a new required property, parameter, or request body, and a parameter that became required.
  It does not know whether a schema is read or written, so it may flag a safe change, and it is a **warning with a flag and not a failure**: the contract may change before the first release, and oasdiff in the conformance job decides. A removed contract is a warning, and a contract that cannot be read is an error.
- **Documents and test-plan evidence.** The map has a document `test-plan` (tag each test with the requirement it protects, record proof that no test can carry in `docs/testing/evidence.yaml`, and run `governance trace`) for every rule that owes `tests`, and for migrations, contracts, platform files, identity, and workflows. The document `contract-docs` names `api-contract.md` and `error-catalog.md`, and a test checks that every file that a catalog text names exists.
- **The map checks itself against the workflows.** A test reads the path filter of every workflow that has one and fails when a path of the filter does not require every job of that workflow in the map. Today it covers `devcontainer.yml`, and it covers a new filter on the day it is written.

### Consequences

- Good: a pull request that drops a column fails the `governance` job until the contract step is recorded, and the output names the migration, the line, and what to add.
- Good: the lists of operations, patterns, and evidence paths are in the map, which CODEOWNERS covers, and a test shows that an unlisted operation is not judged.
- Bad: the reader of C# is a scanner and not a compiler. It reads the calls that EF Core generates and a hand edit in the same style. A call with positional arguments that it cannot judge is reported and not passed, but an operation that a helper method builds is not seen. Mitigation: the reviewer of the migration (CODEOWNERS) reads it anyway.
- Bad: the label cannot be checked offline, and it does not exist yet. Mitigation: the output names it, and the maintainer decides whether to add it to `labels.json` and to apply it (not part of this work package).
- Bad: the breaking-change check is a subset of oasdiff and may be wrong in both directions. Mitigation: it is a warning, the conformance job stays authoritative, and the planned job against the last release (WP4.1) replaces it.
- Neutral: the N-1 compatibility job of Phase 4 (WP4.4, WP4.6) proves the same requirement against a real previous image. This rule is the early gate and does not replace it, so `REQ-DATA-008` stays in progress until then.

### Confirmation

- **WP1.12** delivers the rules, the map, and the tests: each operation that the policy names against a conforming and a violating migration, the two real migrations judged as expand steps, the real second migration mutated into a narrowing and a drop, the base comparison, the evidence rules, the contract comparison, the policy checks, and the reviewed output of the skill for a destructive migration.
- **WP4.4 and WP4.6** run the N-1 job and the migration rehearsal that REQ-DATA-008 also names.
- **WP4.1** adds oasdiff against the last release.

## Pros and cons of the options

### Read the files of the change

- Good: offline, deterministic, and exact for the migrations of the repository.
- Bad: the project maintains a reader of C# and of OpenAPI changes.

### Script the SQL of the migrations

- Good: it judges the real SQL.
- Bad: it needs a build, the tool `dotnet-ef`, and a model, and it cannot run in the job that already runs in seconds. It cannot tell a re-created key from a dropped one without reading the SQL as well.

### Flag by path only

- Good: nothing to maintain.
- Bad: every migration is flagged, including the expand steps, so the flag means nothing, and a destructive one needs nothing more than the flag that it already has.

## Revisit when

- A migration needs a construct that the reader cannot judge, which is a sign to add it to the policy or to read the SQL as well.
- The N-1 job of WP4.4 runs, which could replace the evidence rule with a proof.
- The label `migration:contract-phase` exists and the tool may read it through the GitHub CLI.
- oasdiff against the last release runs in CI (WP4.1), which could retire the comparison of the contract.

## Further reading

- [EF Core: migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/) (checked 2026-12-01)
- [oasdiff: breaking changes](https://github.com/oasdiff/oasdiff/blob/main/docs/BREAKING-CHANGES.md): the authority that this rule approximates (checked 2026-12-01)

## Update of 2026-12-12 (the filter of the Dev Container workflow, pull request 83)

The decision above is unchanged. The check of the workflow path filters read one direction only, and retrospective item 15 of Phase 1 was the other direction: the map required the job `devcontainer` for four paths that the filter of `devcontainer.yml` did not list, so a pull request that changed only one of them did not start the job.

- **Both directions are checked.** A second test, `Every_path_that_the_map_requires_the_dev_container_job_for_is_in_its_path_filter_and_every_path_of_the_filter_is_named_by_the_map`, reads the rules of the map that name a job of the workflow. Each path of such a rule must be matched by the filter of the `pull_request` event and of the `push` event, and each path of the filter must be matched by a rule that names a job of the workflow. A second test proves that the check fails for a filter that omits a path, adds a path that no rule names, or lacks the file of the workflow. It runs for every workflow that has a path filter, as the first test does.
- **The filter followed the map.** The map is the policy and the workflow is the implementation, so the fix adds `tools/ci/**`, `observability/**`, `Dockerfile`, and `.dockerignore` to both filters and leaves the map alone. The last two are files that do not exist yet, and the map already names them for the container build of WP2.1.
- **Two exemptions are on purpose.** The workflow file itself is in the filter and needs no rule that names it, because the rule for `.github/workflows/**` says `all`. And a rule that says `all`, with the fallback, is not a requirement for any one path: the fallback covers every unmapped path, which a filter cannot list, and a change to `ci.yml` or `docs.yml` does not change what the Dev Container onboarding builds or runs, so the filter does not list `.github/workflows/**`. If the maintainer wants the job to run for every change to a workflow, one entry in both filters does it, and the check still passes.
