---
title: "nuget-license"
description: "The local .NET tool that checks the license of every direct and transitive NuGet package against the repository's allow-list, with exact-version overrides for the two recorded exceptions."
audience: [learners, contributors]
tier: B
tools: [nuget-license, dotnet-sdk, dependabot]
introduced: "phase-1"
prerequisites: [".NET SDK 10.0.401, which global.json pins", "Access to nuget.org for the restore"]
estimated-time: "15 minutes"
last-verified: 2026-12-13
verified-against: { nuget-license: "4.0.19" }
owner: "@RostomOhannessian"
---

# nuget-license

## Overview

A package can pull in more packages, and any of them can carry a license that the project may not link. nuget-license reads the restore output of a project or solution, `project.assets.json`, and checks each package against a list of allowed licenses (checked 2026-12-01 in the [README](https://github.com/sensslen/nuget-license)). It does not restore anything itself, so it must run after the restore.

| Option | What it does | Value in this repository |
| --- | --- | --- |
| `-t` | Follows transitive packages | Always set |
| `-a` | The allowed license types, as a JSON file or a list | [license-policy.json](../../../governance/policies/license-policy.json): MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, ISC, MS-PL, MPL-2.0, 0BSD, Zlib, and two `LicenseRef` names for the exceptions |
| `-override` | Replaces the recorded license of one exact package and version | [license-overrides.json](../../../governance/policies/license-overrides.json), with two entries |
| `-err` | Prints only the packages that fail | Always set, so a clean run prints an empty table |

The two overrides are exceptions that [ADR-0004](../../adr/0004-licensing-and-dependency-license-policy.md) records. `Microsoft.Testing.Extensions.CodeCoverage` 18.11.2 is a tool-only exception, and `Microsoft.Data.SqlClient.SNI.runtime` 7.1.0, which holds only native Windows libraries, is a second kind, `windows-native-runtime`. Each override states its `Kind`. The tool ignores `Kind`, `Scope`, and `Reason`, and the architecture tests and the security auditor read them (checked 2026-12-13 with 4.0.19).
The `license` job of [ci.yml](../../../.github/workflows/ci.yml) restores in locked mode and then runs the check.

## Decision rationale

[ADR-0020](../../adr/0020-dependency-intake-controls.md) chose it because version 4.0.18 supports an allow-list and exact-version overrides and reads the restore output (checked 2026-10-08). It has no forbidden-package option, so the forbidden list in [forbidden-packages.json](../../../governance/policies/forbidden-packages.json) is checked by the architecture tests from the lock files, and by the `license-policy` rule of [Governance.Auditor](governance-auditor.md).

| Criterion | What was found |
| --- | --- |
| License | Apache-2.0 (checked 2026-12-13 on the [repository](https://github.com/sensslen/nuget-license) and in the package metadata of 4.0.19) |
| Maintenance | A local tool pinned at 4.0.19 in [.config/dotnet-tools.json](../../../.config/dotnet-tools.json). The repository belongs to a personal account and not to an organization, so a replacement may be needed if it goes quiet |
| Cost | A tool restore and a few seconds in one CI job |
| Trade-off | The gate sees only what the last restore resolved, so conditional references that were not restored are not checked. Dependency review on pull requests is a second layer that WP2.3 plans to add |

## Setup tutorial

**Prerequisites:** the .NET SDK that `global.json` pins, and network access to nuget.org. The commands run from the repository root.

1. Restore the local tools and the packages. CI uses the locked mode, which fails when a lock file is out of date.

   ```bash illustrative
   dotnet tool restore
   dotnet restore ProductCatalog.slnx --locked-mode
   ```

2. Run the check, with the command of the `license` job.

   ```bash illustrative
   dotnet nuget-license -i ProductCatalog.slnx -t -a governance/policies/license-policy.json -override governance/policies/license-overrides.json -err -o Markdown
   ```

   Expected output, with exit code 0: a table that has only its two header rows (checked 2026-12-01).

3. Make it fail on purpose. Allow only MIT, and run the check again.

   ```bash illustrative
   dotnet nuget-license -i ProductCatalog.slnx -t -a MIT -override governance/policies/license-overrides.json -err -o Markdown
   ```

   Expected output, with a nonzero exit code: one row for each package and project that fails, with an error such as the one below (checked 2026-12-01):

   ```text
   License "Apache-2.0" not found in list of supported licenses
   ```

4. Add a package the normal way: change `Directory.Packages.props`, run `dotnet restore ProductCatalog.slnx` without the locked mode, commit every changed `packages.lock.json`, and run step 2. A license that is not on the list is an exception, and an exception needs an ADR-backed note ([AGENTS.md](../../../AGENTS.md)).

**Cleanup:** none. Step 3 changes no file.

## Further research

- [The nuget-license repository](https://github.com/sensslen/nuget-license): the options, the override format, and the license (checked 2026-12-01)
- [nuget-license on NuGet](https://www.nuget.org/packages/nuget-license): the tool package and its versions (checked 2026-12-01)
- [ADR-0004](../../adr/0004-licensing-and-dependency-license-policy.md): the license policy and its two kinds of exception
- [ADR-0020](../../adr/0020-dependency-intake-controls.md): central versions, lock files, signatures, and the license gate
