---
title: ".NET SDK"
description: "The toolchain that restores, builds, tests, and formats the repository, pinned to 10.0.401 by global.json, with a pinned Linux image for a host whose SDK differs."
audience: [learners, contributors]
tier: A
tools: [dotnet-sdk, dotnet-sdk-image, dotnet-devcontainer-image, microsoft-testing-platform, nuget-license]
introduced: "phase-1"
prerequisites: ["A clone of the repository", "The .NET SDK 10.0.401 on the host, or Docker for the Dev Container and the pinned Linux image", "Docker and network access for step 4"]
estimated-time: "30 minutes"
last-verified: 2026-12-01
verified-against: { dotnet-sdk: "10.0.401" }
owner: "@RostomOhannessian"
---

# .NET SDK

## Overview

The .NET SDK is the set of tools that turns C# source into built, checked, and tested output: the `dotnet` command, the compiler, MSBuild, the NuGet client, the analyzers, `dotnet format`, and the test driver `dotnet test`. It is separate from the runtime that executes a built program, and the SDK version is chosen independently of the framework that a project targets (checked 2026-12-01 on [the global.json page](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)).
This repository pins one SDK for every machine, so a build means the same thing on a laptop, in the Dev Container, and in CI.

| Concept | What it is | Where it appears here |
| --- | --- | --- |
| Feature band | An SDK version reads `x.y.znn`: `z` is the feature band and `nn` is the patch | `10.0.401` is patch 01 of band 4 of .NET 10 |
| global.json | A file that selects the SDK for every `dotnet` command that starts in its folder or below | [global.json](../../../global.json) |
| Roll-forward policy | The rule for accepting another installed SDK. `latestPatch` takes the latest installed patch of the same band at or above the pinned version, and fails when none exists | `"rollForward": "latestPatch"` |
| Test runner | The `test.runner` key, new in the .NET 10 SDK, makes `dotnet test` use [Microsoft.Testing.Platform](microsoft-testing-platform.md) | `"runner": "Microsoft.Testing.Platform"` |
| Central Package Management | Every package version in one file, with transitive pinning | [Directory.Packages.props](../../../Directory.Packages.props) |
| Lock file | `packages.lock.json` records the resolved packages, and a locked restore fails when that set changes | One file next to each project |
| Local tool | A command-line tool that `dotnet tool restore` installs at an exact version | [.config/dotnet-tools.json](../../../.config/dotnet-tools.json) |

```json
{
  "sdk": { "version": "10.0.401", "rollForward": "latestPatch", "allowPrerelease": false },
  "test": { "runner": "Microsoft.Testing.Platform" }
}
```

```mermaid
flowchart LR
  accTitle: Where the SDK pin applies
  accDescr: The file global.json names SDK 10.0.401. The Dev Container image, the setup-dotnet step of the workflows, and the pinned Linux SDK image all provide that version. A host with only another SDK cannot run the dotnet commands of the repository.
  G["global.json: 10.0.401, latestPatch"] --> D["Dev Container image"]
  G --> A["actions/setup-dotnet in the ci, governance, and docs workflows"]
  G --> L["Pinned Linux image: linux-tests and mutation"]
  G --> H["Host SDK: must satisfy the pin"]
```

## Decision rationale

[Plan section 3](../../plans/implementation-plan.md) records .NET 10 LTS with SDK 10.0.401 and `rollForward: latestPatch`. [ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) chooses Microsoft.Testing.Platform, which `global.json` switches on, and the `test.runner` key exists in the .NET 10 SDK and later (checked 2026-12-01). [ADR-0020](../../adr/0020-dependency-intake-controls.md) builds the dependency controls from features of the SDK's own NuGet client.
The [ecosystem verification record](../../research/2026-10-04-dotnet-ecosystem-verification.md) reasons that `latestPatch` fixes the feature band, so the analyzers and the compiler behave the same everywhere, and still accepts a security patch (confidence medium, a reasoned recommendation).

| Criterion | What was found |
| --- | --- |
| License | MIT (checked 2026-12-01 in [the dotnet/sdk license file](https://raw.githubusercontent.com/dotnet/sdk/main/LICENSE.TXT)) |
| Maintenance | .NET 10 is an LTS release in its active phase, supported until 2028-11-14. Its newest SDK is 10.0.404, in runtime release 10.0.15 of 2026-11-10, which is a security release (checked 2026-12-01 in [releases.json](https://raw.githubusercontent.com/dotnet/core/main/release-notes/10.0/releases.json)). The repository still pins 10.0.401 |
| Cost | Free. A contributor installs one SDK or uses an image |
| Trade-off | A pin is only as portable as the machines that can satisfy it |

- **A strict pin can lock out a newer host.** On the maintainer's machine, only SDK 11.0.100 is installed (checked 2026-12-01). Every `dotnet` command inside the repository, and the `dev` shims that start with `dotnet tool restore`, stop with "A compatible .NET SDK was not found" and "Requested SDK version: 10.0.401", because `latestPatch` never moves to another major version or feature band.
  The repository's answer is the Dev Container or the pinned Linux image, which carry 10.0.401, and the fix on a host is to install 10.0.401 beside the newer SDK ([the native setup guide](../../tutorials/native-setup.md)).
- **Lock files and roll-forward pull in different directions.** Microsoft's page suggests `disable` when package lock files are used, so that the SDK and the dependency graph stay in lockstep (checked 2026-12-01). The repository accepts a patch change of the SDK and relies on the locked restore in CI to fail when the resolved packages differ.
- **The pin is in several places.** A move to a newer patch changes `global.json`, the two image digests of [tools/lint/compose.yaml](../../../tools/lint/compose.yaml), and the base image of the [Dev Container](../../../.devcontainer/Dockerfile).

## Setup tutorial

**Prerequisites:** the prerequisites in the front matter. On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run the `dev.cmd` shim.

1. List the SDKs of the machine.

   ```bash illustrative
   dotnet --list-sdks
   ```

   Expected output is one line for each installed SDK, with its version and folder.

2. Ask which SDK the repository accepts. Run it from the repository root.

   ```bash illustrative
   dotnet --version
   ```

   Expected output is `10.0.401`, or a later patch of band 4 such as `10.0.404`. With only SDK 11.0.100 installed, the command fails (checked 2026-12-01):

   ```text
   A compatible .NET SDK was not found.

   Requested SDK version: 10.0.401
   ```

   In that case, install 10.0.401, open the Dev Container, or use the Linux image of step 4, which runs the whole test suite without a host SDK.
3. Restore and build. The local tools come from the manifest, and the build treats every warning as an error.

   ```bash illustrative
   dotnet tool restore
   dotnet restore ProductCatalog.slnx
   dotnet build ProductCatalog.slnx --configuration Release --no-restore
   ```

   Expected output ends with `Build succeeded.`, `0 Warning(s)`, and `0 Error(s)`. The tool restore lists six tools, from `docfx` to `powershell` (checked 2026-12-01 in the pinned Linux image).

4. Run the gate in the pinned Linux image. The service copies the repository, restores in locked mode, builds, tests with coverage, and checks the thresholds. It needs Docker and the network, and it mounts the Docker socket, so run it only on your own machine ([ADR-0034](../../adr/0034-integration-test-database-strategy-and-linux-run.md)).

   ```bash illustrative
   docker compose -f tools/lint/compose.yaml run --rm linux-tests
   ```

   Expected output ends with the list of `.trx` and `.cobertura.xml` files, which the script has copied to `TestResults/linux` on the host.

**Cleanup:** delete `TestResults` when you finish. Git ignores it, and raw coverage files embed local paths.

## How this project uses it

| File | What it sets |
| --- | --- |
| [global.json](../../../global.json) | The pin, `latestPatch`, no prerelease SDK, and the MTP test runner |
| [Directory.Build.props](../../../Directory.Build.props) | `net10.0`, nullable types, warnings as errors, analyzers at `latest-recommended`, style enforced in the build, XML documentation, deterministic builds, lock files, and a locked restore whenever `CI` or `GITHUB_ACTIONS` is `true`, and NuGet audit of direct and transitive packages |
| [Directory.Packages.props](../../../Directory.Packages.props) | Central versions with transitive pinning, so a vulnerable transitive version cannot return unnoticed |
| [NuGet.config](../../../NuGet.config) | One source, nuget.org, a source mapping, and `signatureValidationMode` set to `require` with the three trusted nuget.org certificates |
| [.config/dotnet-tools.json](../../../.config/dotnet-tools.json) | Six local tools, each with `rollForward` off |
| [.editorconfig](../../../.editorconfig) | The style rules that `dotnet format` and the build enforce, with the test-only exceptions |

- **CI.** The jobs of [ci.yml](../../../.github/workflows/ci.yml) install the SDK with `actions/setup-dotnet` from `global.json`, restore with `--locked-mode`, build in Release, and run `dotnet test --solution` and `dotnet format --verify-no-changes` ([AGENTS.md](../../../AGENTS.md) lists the commands). The governance and docs workflows use the same step.
- **Linux image.** The `mutation` and `linux-tests` services run `mcr.microsoft.com/dotnet/sdk:10.0.401` at a digest. The mutation run needs Linux, because Stryker.NET cannot start on a Windows host that enforces Smart App Control (spike 1.c), and `linux-tests` is the Linux evidence of the container suites (ADR-0034).
- **Local tools.** `dotnet tool restore` installs DocFX, nuget-license, ReportGenerator, Stryker.NET, `dotnet-ef`, and PowerShell, which the `dev` shims start with `dotnet pwsh`.
- **Blast radius.** The [blast-radius map](../../../governance/policies/blast-radius-map.yaml) treats `global.json`, the props files, `NuGet.config`, and the lock files as build configuration, which needs the build, format, license, and docs-site jobs and a security review.

## Validation and troubleshooting

`./dev doctor` checks that the SDK satisfies `global.json`, and `dotnet --version` is the one-line test.

| Symptom | Cause | Fix |
| --- | --- | --- |
| "A compatible .NET SDK was not found" | No installed SDK satisfies the pin | Install 10.0.401, open the Dev Container, or use the Linux image |
| `NU1004` on a locked restore | A package change or a Dependabot pull request left a `packages.lock.json` stale | Run `dotnet restore ProductCatalog.slnx` without `CI` set and commit every changed lock file. For a Dependabot branch, add `--force-evaluate` ([ADR-0020](../../adr/0020-dependency-intake-controls.md)) |
| The build fails on an analyzer or style warning | `TreatWarningsAsErrors` and `EnforceCodeStyleInBuild` are on | Fix the code. Do not suppress the rule to pass |
| `dotnet format --verify-no-changes` fails | The files differ from the `.editorconfig` style | Run `dotnet format ProductCatalog.slnx` and commit the result |
| A locally built assembly will not load on Windows | Smart App Control blocks unsigned local builds (error 0x800711C7) | Run the tests in the Dev Container or the Linux image ([the 2026-11-03 run record](../../testing/evidence/2026-11-03-cache-adapter-run.md)) |
| A restore fails on a package signature | The package lacks a repository signature, or nuget.org changed its certificate | Compare the fingerprints in `NuGet.config` with the nuget.org endpoint that its comment names |

## Security and operations

- **Supply chain.** Packages come from one source through a mapping, and each needs a repository signature. Lock files make a dependency change a reviewable diff, NuGet audit reports known vulnerabilities, and [nuget-license](nuget-license.md) checks every license ([ADR-0020](../../adr/0020-dependency-intake-controls.md)).
- **Certificates expire.** The trusted nuget.org certificates in `NuGet.config` carry a note that the current one expires on 2027-05-18, so someone must re-read the endpoint before then.
- **Updates.** Dependabot proposes the image digests ([dependabot.yml](../../../.github/dependabot.yml), `docker` and `docker-compose`) and the packages, and a maintainer moves `global.json` by hand. The pin lags the newest patch, so reading each SDK security release stays a maintainer task.
- **Telemetry.** CI, the two Linux services, and the Dev Container set `DOTNET_CLI_TELEMETRY_OPTOUT=1`. A host does not, so set it yourself. It also opts out of the usage telemetry of Microsoft.Testing.Platform (checked 2026-12-01 on [the MTP telemetry page](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-telemetry)).
- **Docker socket.** `linux-tests` mounts the socket, which is root-equivalent on a Linux host. It is a reviewed exception for a developer machine and never belongs in CI.

## Lab

[Lab 2: Walk the boundaries](../../labs/walk-the-boundaries.md) uses the pinned SDK. Its setup restores the local tools and builds `tests/Catalog.Architecture.Tests`, and you run the architecture tests. You then add a project reference from `Catalog.Contracts` to `Catalog.Domain`. The build still succeeds, because the reference is legal C#, and the test run fails and names the rule and the reference. The cleanup restores the project file with Git.
[Lab 1](../../labs/quick-start-api-stack.md) starts the API stack through the `dev` shims, which also need the SDK.

## Further research

- [global.json overview](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json): the keys, the roll-forward values, and the test runner setting (checked 2026-12-01)
- [.NET and .NET Core support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core): which releases get patches and until when (checked 2026-12-01)
- [Central Package Management](https://learn.microsoft.com/en-us/nuget/consume-packages/central-package-management): one file for every package version, and transitive pinning (checked 2026-12-01)
- [NuGet PackageReference in project files](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files): lock files and the locked restore (checked 2026-12-01)
- [The dotnet/sdk repository](https://github.com/dotnet/sdk): the source and the MIT license (checked 2026-12-01)
