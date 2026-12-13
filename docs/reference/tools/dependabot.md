---
title: "Dependabot"
description: "GitHub's update service, configured in one file to open pull requests that bump the pinned actions every week and the NuGet packages, container images, and Dev Container features once a month, in groups."
audience: [learners, contributors]
tier: B
tools: [dependabot, nuget-license, docker-compose, github-cli]
introduced: "phase-1"
prerequisites: ["A clone of the repository", "The GitHub CLI, signed in, for step 2", "The .NET SDK 10.0.401 for step 3"]
estimated-time: "15 minutes"
last-verified: 2026-12-13
verified-against: { dependabot: "n/a" }
owner: "@RostomOhannessian"
---

# Dependabot

## Overview

This repository pins every version: actions by commit SHA, images by tag and digest, and packages in a lock file. A pin never moves by itself, so something must propose the next version. Dependabot reads [.github/dependabot.yml](../../../.github/dependabot.yml) and opens one pull request for each update, or for each group of updates, so a person reviews every change
(checked 2026-12-01 in [Configuring Dependabot version updates](https://docs.github.com/en/code-security/how-tos/secure-your-supply-chain/secure-your-dependencies/configure-version-updates)). Each `updates` entry names an ecosystem, a directory that holds the manifests, and a schedule.

| Ecosystem | Directory | Schedule | What it updates |
| --- | --- | --- | --- |
| `github-actions` | `/` | Weekly | The SHA-pinned actions of the workflows, in the group `actions` for minor and patch updates. The group leaves out `devcontainers/ci`, whose version the inventory records |
| `docker-compose` | `/tools/lint` | Monthly | The images of the lint services, in the group `lint` |
| `docker-compose` | `/` | Monthly | The images of the API stack, in the group `stack` |
| `nuget` | `/` | Monthly | The versions in `Directory.Packages.props` and the local tools in `.config/dotnet-tools.json`, in the groups `test-stack`, `opentelemetry`, and `nuget-minor-and-patch` |
| `docker` | `/.devcontainer` | Monthly | The base image of the Dev Container, with no group, because it is one image |
| `docker` | `/` | Monthly | The Dockerfile of the API image, which WP2.1 adds, in the group `api-image`. Until then Dependabot reports that it found no manifest |
| `devcontainers` | `/` | Monthly | The Dev Container features and their lock file, in the group `features` |

The weekly entry runs on Monday at 06:00 in `America/New_York`, and each monthly entry runs on the first day of the month at the same time (the `day` key applies to the weekly interval only, checked 2026-12-13 in the [Dependabot options reference](https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference)).
Every entry waits seven days after a release (the cooldown, which a security update ignores), allows five open pull requests, and prefixes the title with `chore(deps)`. The groups carry minor and patch updates, so a major update keeps its own pull request. Dependabot pull requests target `master`, and `master` is merged into the active phase branch at least weekly ([AGENTS.md](../../../AGENTS.md)).
Dependabot reads its configuration from the default branch, so an entry that a phase adds takes effect when the phase merges.

The cadence follows the drift check: the documentation auditor fails the bump of an image, a Dev Container feature, or a local tool until the inventory changes with it, and Dependabot cannot change the inventory, so a maintainer lands those bumps in one batch a month ([ADR-0020](../../adr/0020-dependency-intake-controls.md), update of 2026-12-13). The group names are short on purpose, so that a group title stays within the 72 characters of the title check, and the ADR gives the longest title of each group. A security update follows advisories and not the schedule.

Three entries carry an `ignore` rule for major updates: the image `dotnet/sdk` of `/tools/lint`, the image `devcontainers/dotnet` of `/.devcontainer`, and the tool `dotnet-ef` of the `nuget` entry. `global.json` pins SDK 10.0.401, so a move to .NET 11 is a later decision of the maintainer ([ADR-0020](../../adr/0020-dependency-intake-controls.md), update of 2026-12-13). For a Docker image, `dependency-name` is the name of the repository without the registry (checked 2026-12-13 in the [Dependabot options reference](https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference)).

## Decision rationale

[Plan section 3](../../plans/implementation-plan.md) chooses Dependabot for every supported ecosystem and defers Renovate, to avoid granting a third-party app write access. [ADR-0020](../../adr/0020-dependency-intake-controls.md) adds the NuGet controls that make an update reviewable.

| Criterion | What was found |
| --- | --- |
| License | A GitHub service, so the inventory records `service` |
| Maintenance | First-party and not pinned. The configuration is a file in the repository, and each update is a pull request that the `ci` and `governance` workflows check |
| Cost | No installation. A pull request is a review task for the maintainer |
| Trade-off | The `nuget` ecosystem can leave a downstream `packages.lock.json` stale when Central Package Management and project references combine. That fails the locked restore with `NU1004`. The upstream issue [dependabot-core#13950](https://github.com/dependabot/dependabot-core/issues/13950) was still open on 2026-12-01 |

Dependabot also cannot update the pins in [tools/versions.yaml](../../../tools/versions.yaml), so a maintainer updates those by hand ([ADR-0024](../../adr/0024-verified-tool-installer.md)). It cannot edit the tool inventory or the tool pages either, and the documentation auditor fails a pull request that moves a pin and leaves the inventory behind. [Runbook: Land a Dependabot pull request](../../runbooks/dependabot-updates.md) says how to land one.

## Setup tutorial

**Prerequisites:** a clone of the repository. Step 2 needs the GitHub CLI signed in, and step 3 needs the .NET SDK that `global.json` pins. Dependabot itself needs no setup, because the file in the default branch switches it on.

1. List the ecosystems and directories that the file covers.

   ```bash illustrative
   grep -E 'package-ecosystem|directory:' .github/dependabot.yml
   ```

   Expected output, with one pair of lines for each of the seven entries of the file:

   ```text
     - package-ecosystem: github-actions
       directory: /
     - package-ecosystem: docker-compose
       directory: /tools/lint
     - package-ecosystem: nuget
       directory: /
   ```

   The listing continues with the `docker`, `docker`, `devcontainers`, and `docker-compose` entries.

2. See what Dependabot opened.

   ```bash illustrative
   gh pr list --state all --author "app/dependabot" --limit 5
   ```

   Expected output: pull requests whose titles start with `chore(deps):`, such as a bump of an image in `tools/lint` (checked 2026-12-01).

3. Repair a NuGet pull request that fails the locked restore with `NU1004`. Check out its branch, regenerate the lock files, and commit every `packages.lock.json` that changed ([ADR-0020](../../adr/0020-dependency-intake-controls.md)).

   ```bash illustrative
   dotnet restore ProductCatalog.slnx --force-evaluate
   ```

**Cleanup:** none. Do not push a repair without the maintainer's approval.

## Further research

- [Configuring Dependabot version updates](https://docs.github.com/en/code-security/how-tos/secure-your-supply-chain/secure-your-dependencies/configure-version-updates): how to enable the feature with a `dependabot.yml` file (checked 2026-12-01)
- [Dependabot options reference](https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference): every key of the file, including `cooldown` and `groups` (checked 2026-12-01)
- [dependabot-core#13950](https://github.com/dependabot/dependabot-core/issues/13950): the stale lock file issue (checked 2026-12-01)
