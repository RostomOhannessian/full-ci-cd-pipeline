---
title: "Lab 8: Add a destructive migration and watch the blast-radius evaluator flag it"
description: "On a scratch branch, commit a migration whose Up method drops a column, read the error of the blast-radius evaluator, record the decision in an ADR, and read the warning that remains."
audience: [learners]
tools: [governance-auditor, efcore, dotnet-sdk, github-actions]
introduced: "phase-1"
prerequisites: ["A Dev Container, or Git and the .NET SDK 10.0.401 (see the native setup guide)", "No change to a tracked file: the lab switches to a scratch branch"]
estimated-time: "20 minutes"
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Lab 8: Add a destructive migration and watch the blast-radius evaluator flag it

A migration that drops or narrows something is safe only when no running release still uses it. The plan's expand and contract policy splits such a change in two releases
(plan section 8.10), and `governance blast-radius` makes the contract step visible in the pull request ([ADR-0046](../adr/0046-content-rules-of-the-blast-radius-evaluator.md)). This lab commits the contract step on a scratch branch and reads what the evaluator says. No database is involved: the evaluator reads the migration file and nothing applies it.

The commands start with `./dev`. On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run `dev.cmd`.

## Objectives

By the end you can:

- Say what the evaluator reads, and which operations it counts as destructive.
- Read an error of `destructive-migration` and find the migration, the line, and the call.
- Explain what the record of an ADR changes, and what it does not.

## Prerequisites and setup

The setup checks that no tracked file has a change, because the lab switches branches, and it builds the governance tool.

[!code-powershell[Set up the lab](scripts/lab-08.ps1#setup)]

```bash illustrative
./dev lab 8 setup
```

## Steps

```bash illustrative
./dev lab 8 run
```

### 1. Start a scratch branch

[!code-powershell[Remember the base and start a branch](scripts/lab-08.ps1#branch)]

**You should see:** the short hash of the commit that you are on, and the branch `lab-8-destructive-migration`. The hash is the base: the evaluator compares the change since this commit.

### 2. Commit a migration that drops a column

Predict: the file is a migration that no database has applied, and the model snapshot does not match it. Will the evaluator care?

[!code-powershell[Add and commit the migration](scripts/lab-08.ps1#migration)]

### 3. Ask the evaluator

[!code-powershell[Run blast-radius](scripts/lab-08.ps1#flag)]

**You should see (checked 2026-12-01):** `exit code 1` and a line that starts `error [destructive-migration]` with the path of the migration and the line of the call. The message says that the migration drops the column `Description` of the table `Products`, that the previous release may still use what it removes,
and that the contract step needs a record in an ADR or a runbook entry that names `20261201150000_DropProductNotes`, the label `migration:contract-phase`, and code owner review. The lines `flags: migration, migration-destructive` and `reviews: codeowners, migration-contract-phase` follow.
The evaluator reads the `Up` method for `DropColumn`, `DropTable`, a rename, a narrowing `AlterColumn`, a `NOT NULL` column without a default, and raw SQL that does the same.

### 4. Record the decision and ask again

[!code-powershell[Record the decision in an ADR](scripts/lab-08.ps1#decide)]

**You should see (checked 2026-12-01):** `exit code 0` and a `warning [destructive-migration]` that names the ADR (`docs/adr/0999-lab-drop-product-notes.md`) and still asks for the label and the code owner review. The record turns an unexplained destructive change into a decided one, and a person still has to approve it.
The label does not exist in `governance/github/labels.json` yet, so the evaluator can ask for it by name and nothing more ([the evidence record](../testing/evidence/2026-12-01-blast-radius-rules-run.md) lists that gap as an open decision).

## Break it

Edit the migration on the scratch branch so that it narrows a column and not drops one: replace the `DropColumn` call with `AlterColumn<string>(name: "Name", schema: "catalog", table: "Products", type: "varchar(50)", maxLength: 50, nullable: false)` for a column that is wider today.
Commit, run the evaluator against the base, and read which phrase the message uses. Then add a `NOT NULL` column without a default and compare. Run `git switch lab-8-destructive-migration` first if you left the branch.

## Cleanup

The cleanup switches back to the branch that you started on and deletes the scratch branch with its two commits. They never leave your machine.

[!code-powershell[Clean up](scripts/lab-08.ps1#cleanup)]

```bash illustrative
./dev lab 8 cleanup
```

## Check your understanding

1. Why does the evaluator treat a column drop as a risk even when the code no longer uses the column?
2. What does the ADR change in the result, and what does it leave to a person?
3. Why does the evaluator hide comments and strings before it looks for a call?
4. Why is a later commit that only edits the migration not flagged again?

<details>
<summary>Answers</summary>

1. During a rolling release the previous version of the application still runs against the new schema, and it may read the column. Expand and contract removes the column only after no running release uses it.
2. The error becomes a warning, because the step is now decided and recorded. The label and the code owner review stay, because a person must approve a contract step.
3. Text in a comment or a string that mentions `DropColumn` is not a call, so it must not be a finding. The reader is a scanner and not a compiler: it reads the calls that EF Core generates, and a call with arguments that it cannot judge is reported and not passed ([ADR-0046](../adr/0046-content-rules-of-the-blast-radius-evaluator.md)).
4. The rule compares the migration at the base and at the head. A drop that the base already had is not new in the change ([the evidence record](../testing/evidence/2026-12-01-blast-radius-rules-run.md), step 3 of the drill).

</details>

## Further reading

- [ADR-0046: Content rules of the blast-radius evaluator](../adr/0046-content-rules-of-the-blast-radius-evaluator.md) and [the governance rules reference](../reference/governance-rules.md)
- [The runbook that applies a migration](../runbooks/database-migration.md)
- [Entity Framework Core](../reference/tools/efcore.md) for how migrations are generated and applied
- [GitHub Actions](../reference/tools/github-actions.md) for the `governance` job that runs the evaluator on every pull request
