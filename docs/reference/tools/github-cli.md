---
title: "GitHub CLI"
description: "GitHub's command line, which gives the maintainer a signed-in way to call GitHub and carries every request of governance github-sync, so that the repository's tools store no token."
audience: [learners, contributors]
tier: B
tools: [github-cli, governance-auditor]
introduced: "phase-0"
prerequisites: ["A GitHub account with access to the repository", "The GitHub CLI 2.48 or newer"]
estimated-time: "10 minutes"
last-verified: 2026-12-01
verified-against: { github-cli: "2.102.0" }
owner: "@RostomOhannessian"
---

# GitHub CLI

## Overview

The GitHub CLI, `gh`, is GitHub's official command line (checked 2026-12-01 on the [repository](https://github.com/cli/cli)). It works with pull requests, issues, and workflow runs, and `gh api` sends an authenticated request to any endpoint of the GitHub API. Four ideas cover its use here:

| Idea | What it means | Example in this repository |
| --- | --- | --- |
| Sign-in | `gh auth login` stores a token in the system credential store of the machine. `GH_TOKEN` supplies one in an environment variable | The maintainer signs in once, and every command below uses that account |
| `gh api` | One call to one endpoint. `{owner}` and `{repo}` fill in from the current repository | [governance/github/README.md](../../../governance/github/README.md) applies the rulesets with `gh api` |
| Pagination | `--paginate` follows every page, and `--slurp` wraps the pages in one JSON array | `governance github-sync` reads labels, milestones, and issues this way |
| Standard input | `--input -` sends a request body from standard input | `github-sync` sends each body that way, so text from a document is never parsed as a command |

Three things use it. [Governance.Auditor](governance-auditor.md) runs `gh` for `github-sync`, which compares the labels, the milestones, and the work-package issues with the repository and shows the difference. It writes only with `--apply`, and `--apply` refuses to run in GitHub Actions.
The maintainer runs `gh pr merge N --squash --subject "..." --body "..."` to merge a pull request ([CONTRIBUTING.md](../../../CONTRIBUTING.md#squash-commit-message)). The Dev Container installs it with the `github-cli` feature ([dependency catalog](dependency-catalog.md#github-cli-dev-container-feature)).

## Decision rationale

[ADR-0021](../../adr/0021-governance-auditor-cli.md) has the sync talk to GitHub through the signed-in CLI, so the tool uses the maintainer's own sign-in and stores no token.

| Criterion | What was found |
| --- | --- |
| License | MIT (checked 2026-12-01 on the [repository](https://github.com/cli/cli)) |
| Maintenance | GitHub's own project. The inventory records 2.102.0, the version that ran the WP1.2 evidence on 2026-10-08. The Dev Container feature installs the latest release unless a version is set, so your version can be newer. `github-sync` needs 2.48 or newer for `gh api --paginate --slurp` |
| Cost | Free to install. The sync needs no token of its own |
| Trade-off | `gh` keeps the token: in the system credential store, or in a plain text file when no store is found (checked 2026-12-01 in [gh auth login](https://cli.github.com/manual/gh_auth_login)). Run `gh auth logout` on a machine that you retire ([machine migration](../../runbooks/machine-migration.md)) |

## Setup tutorial

**Prerequisites:** `gh` 2.48 or newer, and access to the repository. The Dev Container already has it.

1. Check the version, sign in with the default browser flow, and check the account.

   ```bash illustrative
   gh --version
   gh auth login
   gh auth status
   ```

   Expected output: a first line that reads `gh version 2.48.0` or newer, and later a line that contains `Logged in to github.com account` and names your account.

2. Make the call that `github-sync` makes for milestones. The quotes keep PowerShell from reading the braces.

   ```bash illustrative
   gh api "repos/{owner}/{repo}/milestones?state=all" --jq '.[].title'
   ```

   Expected output, one line for each milestone (checked 2026-12-01):

   ```text
   Phase 0: Foundation
   Phase 1: API core
   Phase 2: Secure CI
   Phase 3: Zero-trust platform
   Phase 4: Contracts and GitOps
   v1.0 launch
   ```

3. Compare GitHub with the repository. `governance github-sync` makes the same kind of call, shows the difference, and writes nothing until you pass `--apply`, which needs the maintainer's approval. [Governance.Auditor](governance-auditor.md) shows how to run the governance commands.

**Cleanup:** sign out with `gh auth logout` if the machine is not yours.

## Further research

- [gh api](https://cli.github.com/manual/gh_api): the endpoint, placeholders, pagination, and `--input` (checked 2026-12-01)
- [gh auth login](https://cli.github.com/manual/gh_auth_login): the browser flow, `--with-token`, and where the token is stored (checked 2026-12-01)
- [The GitHub CLI repository](https://github.com/cli/cli): the source, the license, and the releases (checked 2026-12-01)
