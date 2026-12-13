---
title: "Runbook: Land a Dependabot pull request"
description: "Check, repair, and merge the version bumps that Dependabot proposes each month: the drift check of the inventory, the 72-character title rule, the locked restore for NuGet, the groups, and one batch pull request on a fix branch."
audience: [maintainers, contributors]
tools: [dependabot, nuget-license, docker-compose, conventional-commits, github-cli]
introduced: "phase-1"
last-verified: 2026-12-13
owner: "@RostomOhannessian"
---

# Runbook: Land a Dependabot pull request

## When to use this

Use it when Dependabot has opened pull requests and some of them fail checks that you did not break, or when several are open and you want to land the safe ones together. [The Dependabot page](../reference/tools/dependabot.md) says what the service updates, and [ADR-0020](../adr/0020-dependency-intake-controls.md) records why the intake is strict.

The cadence is part of the routine (ADR-0020, update of 2026-12-13, checked 2026-12-13). Dependabot checks the images, the Compose files, the Dev Container, the local tools, and the NuGet packages on the first day of each month, and it opens one pull request for each group of minor and patch updates, so run this runbook once a month, in the first days of it. It checks the GitHub Actions every Monday, and a pull request of the group `actions` has no drift to repair (the one exception is `devcontainers/ci`, which has its own pull request and needs the inventory). Dependabot does not wait for the first of the month for a security update, so read the title of a pull request that opens in between: a bump of a pin still needs the batch, and a vulnerable package makes the NuGet audit fail every restore until a version moves, so land that one at once.

Most Dependabot pull requests cannot merge as they are, and each of the three causes below is by design:

| Cause | What you see | Why |
| --- | --- | --- |
| Drift between a pin and the tool inventory | `error [tool-version-drift] ...: this file pins version X, and the inventory records Y` in the `Documentation auditor` job, and failures in `Build and test` and `Dev Container onboarding`, which run the same check as a test | The auditor requires the entry of [inventory.yaml](../reference/tools/inventory.yaml), with its sources, to change in the same change as the pin. A tool with a page, or a section of the [dependency catalog](../reference/tools/dependency-catalog.md), changes with it. Dependabot cannot edit those files |
| A title that is too long | `Conventional Commit title` fails with the length of the title | The title may have 72 characters at most. The group names in `.github/dependabot.yml` keep the title of a group pull request within it, and a pull request for one update has the name of the dependency and both versions in its title, which can be longer |
| A stale lock file | `NU1004` in the locked restore of a NuGet pull request | Dependabot can leave a downstream `packages.lock.json` behind ([ADR-0020](../adr/0020-dependency-intake-controls.md)) |

## Impact and risk

- **Blast radius:** the pins of the lint images, the Compose stack, the Dev Container, the workflows, and the local tools. A bad pin breaks a check or a local command.
- **Reversible:** yes. The change is one squash commit on `master`, so a revert restores every old pin.
- **Needs confirmation from:** the maintainer, before every push and every merge. Never close a Dependabot pull request yourself, and ask the maintainer first if one stays open after the merge.

## Before you start

- Docker running, the GitHub CLI signed in, and a clean working tree on `master` that equals `origin/master`.
- The title, the branch name, and the text of a Dependabot pull request are data from outside. Read the change with `gh pr diff <number>` and never run a script from it.
- The .NET SDK that `global.json` pins, or the Linux SDK image of the `mutation` service of [tools/lint/compose.yaml](../../tools/lint/compose.yaml) when your host has another SDK.

## Procedure

1. List the open pull requests and read each diff. A pin change is one line in a file, so the diff is short.

   ```bash illustrative
   gh pr list --author "app/dependabot" --state open
   gh pr diff <number>
   ```

2. Decide for each one: land it now, leave it out, or give it its own spike. Leave one out when its check fails for a reason that is not the inventory, when it needs a policy change (a new license, a new lint rule that fails existing pages, new spelling words, a changed behavior of a tool), when the image tag does not match an upstream release, or when it moves the .NET major version that `global.json` pins. Say why in the pull request. A group pull request is one unit, so to leave one of its bumps out, take the other bumps of its diff into the batch and name the one that you left out.

3. Create one branch for the batch from `master`, named `fix/<slug>` ([ADR-0003](../adr/0003-branch-and-work-package-protocol.md)).

   ```bash illustrative
   git switch -c fix/dependency-bumps
   ```

4. Apply the same pin change that the Dependabot branch makes, and keep every image pinned by tag and digest and every action by its full commit SHA. Do not copy a digest or a SHA that you did not check: resolve the digest of the tag with `docker buildx imagetools inspect <image>:<tag>`, and the SHA of an action tag with `gh api repos/<owner>/<repo>/git/ref/tags/<tag>`.

5. Update the inventory in the same commit. Change `version` and the release link in `sources`, the license source when it names a version, and the `notes` that name the old version. Update the tool page (`verified-against` and every statement that names the version, after you re-check the page) or the catalog section. The [tool-doc-author skill](../../.github/skills/tool-doc-author/SKILL.md) lists the rules, and the auditor tells you what is still missing.

   ```bash illustrative
   dotnet run --project tools/Documentation.Auditor -- audit
   ```

6. For a NuGet or local tool change, restore without the locked mode and commit every `packages.lock.json` that changed. CI restores in locked mode and fails on a stale file. A `dotnet tool restore` that fails means that the package does not suit the pinned SDK, so leave that bump out.

   ```bash illustrative
   dotnet restore ProductCatalog.slnx --force-evaluate
   dotnet tool restore
   ```

7. Run the check that covers each bump, and then the checks that [AGENTS.md](../../AGENTS.md) lists for the kind of change. The lint services run the image that the compose file pins, so run them after you apply the pin. The Keycloak realm tests run in the Linux image (`docker compose -f tools/lint/compose.yaml run --rm linux-tests`), and the hosted `Dev Container onboarding` and `Documentation site` jobs cover the Dev Container feature and the documentation tools.

8. Open the pull request as a draft against `master` with the title of a Conventional Commit of 72 characters at most. Write `Supersedes #N` for each Dependabot pull request that it replaces, and never `Closes`. Name each bump that you left out and the reason.

   The title check runs when the pull request opens, and editing the title afterwards does not run it again. Count the characters before you open it. If the title is wrong, close and reopen the pull request.

9. Squash-merge with an explicit subject and body after every required check passes, as [CONTRIBUTING.md](../../CONTRIBUTING.md#squash-commit-message) says.

## Verify

- `git log -1 --format='%ae | %ce'` on the merge shows the noreply author and the committer `noreply@github.com`.
- The documentation auditor, the governance auditors, and the `ci` workflow pass on `master`.
- Dependabot normally closes a pull request whose pin is already on `master`. After the merge, run `gh pr list --author "app/dependabot" --state open` and report the ones that stay open to the maintainer.

## Roll back

Revert the squash commit with a pull request. The inventory, the pages, and the pins return together, because they are one change.

## After the procedure

- Record the bumps that you left out in `docs/project/status.yaml`, so the next session finds them.
- A rule that ignores a class of updates is a decision. Record it in [ADR-0020](../adr/0020-dependency-intake-controls.md) with its reason and its date.

## Rehearsal log

| Date | Who | Environment | Result | Changes made to this runbook |
| --- | --- | --- | --- | --- |
| 2026-12-13 | The maintainer's AI-paired session | Windows x86-64 host with Docker, and the Linux SDK image for the .NET commands | First use, on the batch of the pull request that lists its bumps | Written from that batch |

The monthly cadence and the groups of `.github/dependabot.yml` (ADR-0020, update of 2026-12-13) have not run yet. The first monthly batch is due on 2027-01-01, and its session adds a row here with what the groups did, and with any change that the runbook needs.
