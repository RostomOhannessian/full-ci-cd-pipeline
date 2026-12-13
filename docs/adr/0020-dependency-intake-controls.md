---
title: "ADR-0020: Control dependency intake with central versions, lock files, signatures, and a license gate"
description: "Pin every NuGet package in one file, restore from committed lock files, require repository signatures, and gate licenses and forbidden packages in CI, because the project must be able to prove what it links."
status: accepted
date: 2026-10-08
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [dotnet-sdk, nuget-license, dependabot, archunitnet, xunit-v3, ms-code-coverage]
related-adrs: ["0004", "0013", "0018"]
evidence:
  - docs/research/spikes/1.c-mtp-coverage-stryker.md
---

# ADR-0020: Control dependency intake with central versions, lock files, signatures, and a license gate

## Context and problem statement

[ADR-0004](0004-licensing-and-dependency-license-policy.md) forbids several libraries and requires a license allow-list, and the
threat model names dependency intake as trust boundary TB2: a vulnerable or non-compliant package could enter the build. WP1.1 adds
the first .NET projects, so it is the first work package that can enforce those policies. Requirements `REQ-SUP-003` (dependency
intake is license- and vulnerability-aware), `REQ-CI-001` (CI runs on master and phase branches), and `REQ-QUA-004` (tests are
reproducible) depend on it.

Four facts shape the choice (all checked 2026-10-08):

- The nuget.org service publishes its repository-signing certificates at a documented endpoint, and NuGet can require a trusted
  signature on every package.
- NuGet lock files record every direct and transitive package, so a locked restore detects any change in the resolved set.
- `nuget-license` 4.0.18 supports an allow-list and exact-version overrides, and reads the restore output, but has no forbidden-package
  option.
- Dependabot has an open upstream issue, [dependabot-core#13950](https://github.com/dependabot/dependabot-core/issues/13950) (opened
  2026-01-15), where it can leave a downstream `packages.lock.json` stale when Central Package Management and project references
  are combined, which fails a locked restore.

## Decision drivers

- Every package that enters a build is one a person chose, from a source the project trusts, in a version the project can name.
- A dependency change shows up in review as a diff, and never as a surprise during a restore.
- The license policy and the forbidden list are enforced by code, not by memory ([ADR-0004](0004-licensing-and-dependency-license-policy.md)).
- A rule that cannot fail is not a rule, so each gate needs a negative control.
- The same controls run on a developer machine and in CI.

## Considered options

1. Central Package Management with transitive pinning, lock files with a locked restore in CI, required repository signatures,
   NuGet audit, a `nuget-license` allow-list, and a forbidden list checked from the lock files (chosen).
2. Per-project package versions with no lock files, and a license check in CI only.
3. A private package feed that mirrors approved packages.
4. Rely on Dependabot and GitHub dependency review alone.

## Decision outcome

Chosen option: **Central Package Management with lock files, required signatures, and CI gates**, because it makes every
dependency change visible and checkable at the earliest point, with tools the .NET SDK already provides.

The controls are:

- **Central versions.** `Directory.Packages.props` holds every package version, and `CentralPackageTransitivePinningEnabled`
  lets a vulnerable transitive version be pinned from one place.
- **Lock files.** `RestorePackagesWithLockFile` is on, the `packages.lock.json` of every project is committed, and CI restores with
  `--locked-mode`. `Directory.Build.props` also turns on locked mode whenever `CI` or `GITHUB_ACTIONS` is set.
- **Source mapping and signatures.** `NuGet.config` clears the default sources, maps every package to nuget.org, sets
  `signatureValidationMode` to `require`, and trusts the three nuget.org repository certificates read from the service's own
  endpoint. The newest certificate expires on 2027-05-18, so the file comment says to re-read the endpoint before then.
- **Audit.** NuGet audit runs in `all` mode at the `low` level, and warnings are errors, so a package with a known advisory fails the
  build. This can make a build fail the day an advisory is published, which is the intended behavior for a security-first project.
- **License gate.** CI runs `nuget-license` over the solution with transitive packages, against
  `governance/policies/license-policy.json`. One package needs an exception: `Microsoft.Testing.Extensions.CodeCoverage`, whose
  Microsoft license is not an OSI license. The exception is an override for the exact version in
  `governance/policies/license-overrides.json`, so a version bump fails the gate until someone reads the new terms. A test also fails
  if a package with an exception appears in any production project, because the exception covers test-time tools only
  ([ADR-0004](0004-licensing-and-dependency-license-policy.md) tool-only rule).
- **Forbidden packages.** `governance/policies/forbidden-packages.json` lists the packages and versions that
  [ADR-0004](0004-licensing-and-dependency-license-policy.md) forbids. The architecture tests check it against every lock file, which
  includes transitive packages. Tests with synthetic lock files prove that each forbidden package is rejected and that the first
  allowed version is accepted.
- **Dependabot.** The `nuget` ecosystem is configured with a cooldown, with the test stack updated together.

### Consequences

- Good: a dependency change is a reviewable diff in a lock file, and CI fails on an unreviewed change.
- Good: the signature requirement, the license gate, and the forbidden list were each shown to fail on purpose, not only to pass.
  Wrong trusted-signer fingerprints made a restore fail on Windows and on Linux (the Linux error was `NU3034`, "signed but not by a trusted
  signer"), removing the exception made the license gate exit with 1, and the forbidden-list tests reject each forbidden version.
- Bad: Dependabot can leave a downstream lock file stale (upstream issue above), which fails a locked restore with `NU1004` on its
  pull request. Mitigation: run `dotnet restore --force-evaluate` on that branch and commit the lock files. The Dependabot comment in
  `.github/dependabot.yml` says so, and the cost is small while only a few packages exist.
- Bad: the repository-signature requirement depends on certificates that expire. Mitigation: the expiry date is in `NuGet.config`,
  and a failed restore after rotation names the signer.
- Bad: lock files add noise to dependency pull requests. Mitigation: they are marked as generated in `.gitattributes`.
- Neutral: the forbidden list lives in the architecture tests because `nuget-license` cannot express it. WP1.2's security auditor and
  WP2.3's dependency review can read the same policy files later.

### Confirmation

- **WP1.1** delivers the files above and the `ci` workflow that runs the locked restore, the license gate, and the architecture
  tests that include the dependency tests.
- **WP2.3** adds dependency review on pull requests, which covers vulnerabilities and licenses at review time.
- **WP1.2** adds the `governance security` rule for license policy and reads the same policy files.
- The first Dependabot NuGet pull request shows whether the lock-file caveat appears in practice.

Execution record (WP1.2, 2026-10-08): the `license-policy` rule of `governance security` reads `license-policy.json`,
`license-overrides.json`, and `forbidden-packages.json`, and the `governance` workflow runs it on every pull request. It fails when the
allow-list admits a license that starts with GPL, AGPL, SSPL, BUSL, Elastic, OSMFEULA, or another denied prefix, or a license reference
that the security policy does not allow. It also fails when a package with a tool-only exception reaches a production project, and when
any lock file resolves a forbidden package, in a transitive position or as a pre-release of a forbidden line. The architecture tests
keep their own copy of the last two checks, and both read the same files. They now cover `tools/` as well as `src/` and `tests/`, so
the auditor's own lock file is checked. WP1.2 added two packages, `System.CommandLine` 2.0.12 and `YamlDotNet` 18.1.0. Both are MIT,
both resolve through the nuget.org source mapping with the required signature, and the license gate passed with the one existing
override. [ADR-0021](0021-governance-auditor-cli.md) records why the JSON Schema library with the largest following was not chosen: its
current license is not an OSI license.

Execution record (license exception, 2026-11-03): WP1.8 added the first package that the gate could not map to an allowed license,
`Microsoft.Data.SqlClient.SNI.runtime` 7.1.0, a transitive dependency of SqlClient that holds only native Windows libraries. The
[amendment of ADR-0004](0004-licensing-and-dependency-license-policy.md#amendment-of-2026-11-03-a-native-windows-runtime-that-no-shipped-artifact-contains)
adds a second kind of override, `windows-native-runtime`, for that exact package and version. Every override in
`license-overrides.json` now states its kind. A tool-only package still fails when a production project resolves it. The native package
may be a transitive package of any project, but only at the approved version, and a native override needs its scope and its reason.
The architecture tests and the `license-policy` rule read the same files, and each rule has a violating fixture. The decision of this
ADR does not change.

Execution record (Dependabot batch and the .NET 11 ignore rule, 2026-12-13): after the tag `v0.1.0`, Dependabot opened 13 pull requests, and none could merge as it was (checked 2026-12-13). The documentation auditor requires the
inventory entry of a tool to change in the same change as its pin (`tool-version-drift`), and Dependabot cannot edit the inventory, so every pin of an image, a feature, or a tool failed that job and the
tests that run the same check. The titles of six pull requests were longer than the 72 characters that the `Conventional Commit title` job allows. The group of NuGet updates also tried to move the local tool PowerShell to 7.7.0,
whose package uses a layout of its own for tools, and `dotnet tool restore` with SDK 10.0.401 fails on it with "Settings file 'DotnetToolSettings.xml' was not found in the package", which fails every job that restores the tools. The maintainer chose to land the safe
bumps in one pull request on a `fix/` branch, with the inventory, the tool pages, and the catalog updated beside each pin, and to document the way in [the runbook](../runbooks/dependabot-updates.md). The decision of this ADR does not change, and the gates are not relaxed.

The same change adds an `ignore` rule to `.github/dependabot.yml` for the major updates of three .NET 11 dependencies: the image `dotnet/sdk` of `tools/lint`, the image `devcontainers/dotnet` of the Dev Container, and the local tool `dotnet-ef`.
`global.json` pins SDK 10.0.401, and every one of the three must stay on the SDK that it pins. A move to .NET 11 is a decision of the maintainer for later and gets its own change. The rule ignores major updates only, so minor and patch updates still arrive.
Dependabot proposed `dotnet/sdk` 11.0.101, `devcontainers/dotnet` 11.0, and `dotnet-ef` 11.0.0 (checked 2026-12-13), and these pull requests should close after the merge.

Execution record (Dependabot cadence and groups, 2026-12-13): the batch above cost a session, and a weekly cadence would bring the same cost back every Monday, because the cause stays. The documentation auditor fails the bump of an image, a Dev Container
feature, or a tool of the manifest until the inventory entry changes in the same change (`tool-version-drift`), and Dependabot cannot make that change. The maintainer chose one batch a month and not one a week. `.github/dependabot.yml` changes in four ways:

- **Monthly.** The `docker-compose` entries (`/tools/lint` and `/`), the `nuget` entry (which also reads the tool manifest `.config/dotnet-tools.json`), the `docker` entries (`/.devcontainer` and `/`), and the `devcontainers` entry run `monthly`, on the
  first day of the month at 06:00 in `America/New_York`. The `day` key applies to the weekly interval only, so these entries have none (checked 2026-12-13 in the [Dependabot options reference](https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference)).
  The cooldown of seven days and the limit of five open pull requests stay.
- **Actions stay weekly.** A bump of a GitHub-owned action changes a SHA and a version comment, and the inventory records no version for those actions, so no drift check reads it. The one third-party action, `devcontainers/ci`, is the exception, because its version is
  in the inventory. The `actions` group leaves it out, so its bump opens its own pull request and cannot hold the other actions back.
- **Groups.** Every entry that holds several pins has a group of its minor and patch updates: `actions`, `lint` (`/tools/lint`), `stack` (the Compose stack), `features` (the Dev Container features), `api-image` (the Dockerfile that WP2.1 adds), and the three NuGet
  groups that already existed. A major update keeps its own pull request, so a move that needs a decision never waits inside a batch, and the ignore rules for the .NET 11 majors stay as they are. The entry of the Dev Container base image has one image and no group, because a group of one update gets a longer title and not a shorter one.
  The group `actions-minor-and-patch` is now `actions`, because its name made a title of 85 characters for several updates (pull request 77 shows 114 for one).
- **Short names.** Dependabot titles a group pull request `chore(deps): bump the <group> group in <directory> with <N> updates` (checked 2026-12-13 in `message_builder.rb` of dependabot-core, and pull request 81 is an example), and the job `Conventional Commit title` allows 72 characters at most.
  Editing a title does not run that check again, so the group names carry the limit. The table gives the longest title of each group for up to 99 updates.

| Group | Entry | Longest title (characters) |
| --- | --- | --- |
| `actions` | `github-actions` in `/` | 70, with `across 1 directory` in place of the directory, as in pull request 77 (51 without it) |
| `lint` | `docker-compose` in `/tools/lint` | 63 |
| `stack` | `docker-compose` in `/` | 49 |
| `features` | `devcontainers` in `/` | 52 |
| `api-image` | `docker` in `/` | 53 |
| `test-stack`, `opentelemetry`, `nuget-minor-and-patch` | `nuget` in `/` | 54, 57, and 65 |

A group that holds a single update is titled with the name of the dependency and both versions (`bump <dependency> from <old> to <new> in the <group> group`), which can exceed 72 characters whatever the group is called. That costs nothing,
because the maintainer lands every bump of an image or a tool by hand, and the batch pull request supersedes the Dependabot one ([the runbook](../runbooks/dependabot-updates.md)).

Security updates are separate from the schedule. The interval sets how often Dependabot checks for version updates, a security update opens when an advisory is published, and it ignores the cooldown (checked 2026-12-13 in
[About the dependabot.yml file](https://docs.github.com/en/code-security/concepts/supply-chain-security/about-the-dependabot-yml-file)). The NuGet audit also fails the restore of every build on the day an advisory for a linked package is published, which is how
the advisory of 2026-12-10 surfaced, so the monthly cadence delays no security fix. A security pull request fails the drift check like any other bump of a pin, so the maintainer lands it by hand at once, as the runbook says.

The pull requests that were open when this change was written (74, 75, 79, 81, 85, 86, and 87) stay as they are and wait for the first monthly batch, which is the first of January 2027 (the first day of the next month, counted from 2026-12-13). Dependabot reads the new file from `master`,
and it may check again and regroup or close some of them after the merge. Nobody closes a Dependabot pull request without asking the maintainer, and the first batch shows how the groups behave. The decision of this ADR does not change, and no gate is relaxed.

Dependabot checked the repository again right after the merge of pull request 88 (checked 2026-12-13). It closed pull requests 79 (mermaid-cli) and 86 (spectral), which it replaced with the group pull request 89, `chore(deps): bump the lint group in /tools/lint with 3 updates`. The title has 59 characters and has the format that the table counts, so the title check accepts it, and the group holds mermaid-cli 12.0.1, spectral 6.17.1, and `dotnet/sdk` 10.0.401 to 10.0.405. It left 74, 75, 81, 85, and 87 as they were. The group did not make the pull request mergeable (the inventory still has to change with each pin), and it carries two bumps that the maintainer can leave out: the image tag of mermaid-cli 12.0.1 still reports 12.0.0, and `dotnet/sdk` 10.0.405 moves the pinned SDK image of `tools/lint`. The batch of the runbook takes the diff of a group apart in that case. Whether a digest-only update joins a minor and patch group stays unobserved, because the one open digest update (pull request 85) is in the entry of the Dev Container base image, which has no group.

## Pros and cons of the options

### Central Package Management with lock files, required signatures, and CI gates

- Good: every control is built into the SDK or a small tool, and each one runs locally.
- Good: lock files catch transitive changes, which license checks and review would miss.
- Bad: lock-file churn, and the Dependabot caveat above.

### Per-project package versions with no lock files, and a license check in CI only

- Good: the least configuration.
- Bad: versions are scattered across projects, transitive versions float, and a restore can resolve a different set tomorrow.

### A private package feed that mirrors approved packages

- Good: the strongest control over what can be restored.
- Bad: it needs a service to run and secure, which is out of proportion for a single-maintainer teaching repository, and nuget.org
  repository signatures already give a verifiable origin.

### Rely on Dependabot and GitHub dependency review alone

- Good: no local configuration.
- Bad: both act on pull requests, so a local build, a Dev Container, and a Linux container would not enforce the same rules, and
  neither can express the forbidden list or the tool-only exception.

## Revisit when

- Dependabot closes dependabot-core#13950, or its behavior makes lock-file regeneration routine to automate.
- The documentation auditor stops failing the bump of a pin, or Dependabot can edit the inventory and the tool pages, which would let the weekly cadence return (update of 2026-12-13).
- `nuget-license` gains a forbidden-package option, which would let the forbidden list move out of the tests.
- nuget.org publishes a new repository certificate, or NuGet changes how trusted signers are configured.
- A second package source is needed, which turns the single `*` mapping into explicit patterns.
- The coverage extension changes license terms, or a replacement under an OSI license supports Microsoft.Testing.Platform.

## Further reading

- [NuGet.org repository signatures](https://api.nuget.org/v3-index/repository-signatures/5.0.0/index.json) (checked 2026-10-08)
- [nuget-license README](https://github.com/sensslen/nuget-license) (checked 2026-10-08)
- [dependabot-core#13950](https://github.com/dependabot/dependabot-core/issues/13950) (checked 2026-10-08)
- [Spike 1.c: Microsoft.Testing.Platform, Code Coverage, and the Stryker.NET preview runner](../research/spikes/1.c-mtp-coverage-stryker.md) (checked 2026-10-06)
