---
title: "Runbook: Write the release notes"
description: "Generate the notes of a release with git-cliff from the Conventional Commits of a range of the history, read them against the history and the changelog, correct a message that history cannot change, and roll the file back."
audience: [maintainers, contributors]
tools: [git-cliff, docker-compose, conventional-commits]
introduced: "phase-1"
last-verified: 2026-12-12
owner: "@RostomOhannessian"
---

# Runbook: Write the release notes

## When to use this

Use it before a release tag, after the last pull request of the phase has merged into the phase branch, and again when a commit message turns out to be wrong. The notes are a generated file under `docs/releases`, and the tool, the configuration, and the reason for each choice are in [ADR-0052](../adr/0052-release-notes-with-git-cliff.md) and [the git-cliff page](../reference/tools/git-cliff.md).

## Impact and risk

- **Blast radius:** one generated file, `docs/releases/<tag>.md`. The service mounts the repository read-only and has no network, so nothing else changes and nothing is sent anywhere.
- **Reversible:** yes. The file is committed, so a revert restores the old one.
- **Needs confirmation from:** the maintainer, who reads the notes before the release is published. A tag and a release are the maintainer's actions ([the settings record](../governance/github-settings.md)).

## Before you start

- Docker running, and a clone with the history of the phase branch and of `master`: `git fetch origin`.
- A clean working tree, so that the file that you commit is the file that the command wrote.
- The range. The notes of `v0.1.0` cover `cd35156..origin/phase/1-api-core`, where `cd35156` is the last commit of `master` before the phase merge. After the phase branch is deleted, pass the SHA of its last commit instead of the branch name.

## Procedure

1. Generate the file. The defaults are the notes of `v0.1.0`. For another release, set `RELEASE_TAG` and `RELEASE_RANGE` first.

   ```bash illustrative
   docker compose -f tools/lint/compose.yaml run --rm release-notes
   ```

   Expected output: one line, `INFO  git_cliff > Using configuration from: cliff.toml`, and the file `docs/releases/v0.1.0.md`. On PowerShell, set the variables with `$env:RELEASE_TAG = 'v0.2.0'` and `$env:RELEASE_RANGE = '<base>..<tip>'`.

2. Count the entries against the history. The number of squash commits of the range must equal the number of entries.

   ```bash illustrative
   git rev-list --count cd35156..origin/phase/1-api-core
   ```

3. Read the notes. Look for a subject that does not say what its commit did, a body that is missing, a change that the changelog names and the notes do not, and the other way round. `CHANGELOG.md` is written by work package and the notes by pull request, so the two need not match line by line, but they must not contradict each other.

4. Correct a wrong message. Do not edit the generated file. Add a commit preprocessor to `cliff.toml` that matches the exact subject, give the reason in a comment beside it, and run step 1 again. The correction of pull request 26, which omitted plan amendment 2.1.0, is the example.

5. Run the documentation checks on the file, because it is a page of the site.

   ```bash illustrative
   docker compose -f tools/lint/compose.yaml run --rm markdownlint
   docker compose -f tools/lint/compose.yaml run --rm spelling
   docker compose -f tools/lint/compose.yaml run --rm links
   ```

   Expected output: no issue. A word of a commit body that the dictionary does not know goes into `.cspell/project-words.txt`, sorted and in lower case.

## Verify

- The file starts with the front matter, one `## <tag>` heading, and groups of entries (Features, Fixes, Documentation, and so on).
- Each entry links its pull request, and no entry holds a `Co-authored-by` line or a `Part of` line.
- A second run gives the same file, except for the `last-verified` date.

## Roll back

Revert the commit that holds the file, or restore it with `git checkout -- docs/releases/<tag>.md` before the commit. A change to `cliff.toml` is reverted the same way. Nothing outside the repository holds the notes until the maintainer publishes the release.

## After the procedure

- Hand the file to the maintainer for the release. The tag and the release are the maintainer's actions.
- Compare the section `Unreleased` of `CHANGELOG.md` with the notes, and let the maintainer decide how the release section reads.

## Rehearsal log

| Date | Who | Environment | Result | Changes made to this runbook |
| --- | --- | --- | --- | --- |
| 2026-12-12 | @RostomOhannessian with an AI pair | Windows, Docker Desktop | Pass: the command wrote 41 entries for the 41 commits of the range, the entry of pull request 26 names plan amendment 2.1.0, and markdownlint, spelling, and the links check passed on the file (see [the evidence record](../testing/evidence/2026-12-12-settings-pages-and-notes-run.md)) | First version |
