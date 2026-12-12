---
title: "Conventional Commits"
description: "The convention for commit messages and pull request titles that this repository enforces, so that history and release notes read as structured data."
audience: [learners, contributors]
tier: B
tools: [conventional-commits, git-cliff]
introduced: "phase-0"
prerequisites: ["Git", "A shell that runs Bash, such as Git Bash or the Dev Container"]
estimated-time: "10 minutes"
last-verified: 2026-12-01
verified-against: { conventional-commits: "n/a" }
owner: "@RostomOhannessian"
---

# Conventional Commits

## Overview

Conventional Commits is a convention for the first line of a commit message, `type(scope): summary`, so that a person and a tool read the same structure. The specification gives `fix` and `feat` a meaning in Semantic Versioning, marks a breaking change with `!` or a `BREAKING CHANGE:` footer, and allows other types
(checked 2026-12-01 in [version 1.0.0 of the specification](https://www.conventionalcommits.org/en/v1.0.0/)). This repository narrows the convention:

| Element | The specification | This repository ([CONTRIBUTING.md](../../../CONTRIBUTING.md#commit-messages-and-pull-request-titles)) |
| --- | --- | --- |
| Type | `fix` and `feat` have a meaning, and other types are allowed | One of ten: `feat`, `fix`, `docs`, `test`, `refactor`, `perf`, `build`, `ci`, `chore`, `revert` |
| Scope | An optional noun in parentheses | Optional, in lower case, such as `api`, `domain`, `docs`, or `deps` |
| Breaking change | `!` before the colon, or a `BREAKING CHANGE:` footer | `!`, with the change explained in the body |
| Length | Not set | 72 characters or fewer, in the imperative |

The title of a pull request is the subject of its squash commit, so the title is what the history of the phase branch shows ([squash commit message](../../../CONTRIBUTING.md#squash-commit-message)). The `Conventional Commit title` job in [ci.yml](../../../.github/workflows/ci.yml) checks it on every pull request.
A plan amendment is its own `docs(plan):` pull request. Release notes from these messages with git-cliff are planned: WP1.13 generates the notes of `v0.1.0`, and WP2.6 adds the release workflow. No `cliff.toml` exists yet.

## Decision rationale

[ADR-0003](../../adr/0003-branch-and-work-package-protocol.md) squash-merges each work-package pull request with a Conventional Commit title, because the history of the repository is also a teaching artifact that must read well.

| Criterion | What was found |
| --- | --- |
| License | MIT, for the specification repository (checked 2026-12-01 on [GitHub](https://github.com/conventional-commits/conventionalcommits.org)) |
| Maintenance | A convention and not software, so there is no version to update. The inventory records the version as `n/a` |
| Cost | A short script in `ci.yml` instead of a third-party action (WP1.1). The title reaches the script only through an environment variable, because a title is untrusted input |
| Trade-off | The script checks the format and the 72-character limit. A reviewer judges whether the title names the whole deliverable. A squash merge appends the pull request number, so a merged subject can exceed 72 characters by that suffix |

## Setup tutorial

**Prerequisites:** a Bash shell. Nothing is installed.

1. Write the title of your change as `type(scope): summary`, for example `feat(api): add the product search endpoint`.

2. Check it with the pattern that CI uses. The pattern is copied from the `pr-title` job in `ci.yml`, so keep the two in step.

   ```bash illustrative
   pattern='^(feat|fix|docs|test|refactor|perf|build|ci|chore|revert)(\([a-z0-9][a-z0-9._-]*\))?!?: [^ ].*$'
   for title in 'feat(api): add the product search endpoint' 'style: tidy the readme' 'fix(API): wrong case scope'; do
     if [[ ${#title} -le 72 && $title =~ $pattern ]]; then echo "accepted: $title"; else echo "rejected: $title"; fi
   done
   ```

   Expected output. `style` is not one of the ten types, and a scope must be lower case:

   ```text
   accepted: feat(api): add the product search endpoint
   rejected: style: tidy the readme
   rejected: fix(API): wrong case scope
   ```

3. When you merge a work-package pull request, pass the subject and the body, so that the squash commit says what the pull request changed. Replace `N` with the pull request number.

   ```bash illustrative
   gh pr merge N --squash --subject "type(scope): summary" --body "- what changed"
   ```

**Cleanup:** none.

## Further research

- [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/): the specification, with examples of scopes and breaking changes (checked 2026-12-01)
- [The specification repository](https://github.com/conventional-commits/conventionalcommits.org): the source and the license (checked 2026-12-01)
- [Pull request merges](https://docs.github.com/en/pull-requests/reference/pull-request-merges): how a squash merge builds the commit (checked 2026-12-01)
- [git-cliff git configuration](https://git-cliff.org/docs/configuration/git/): how a changelog tool parses these messages (checked 2026-12-01)
