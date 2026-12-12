---
title: "Pester"
description: "The test and mocking framework for PowerShell that tests the dev command and the CI scripts, pinned at 5.9.0 and installed by a verified installer."
audience: [learners, contributors]
tier: B
tools: [pester, psscriptanalyzer, powershell, dev-command]
introduced: "phase-1"
prerequisites: ["PowerShell 7.4 or newer, which the dev shims start from a local .NET tool", "A clone of the repository"]
estimated-time: "20 minutes"
last-verified: 2026-12-01
verified-against: { pester: "5.9.0" }
owner: "@RostomOhannessian"
---

# Pester

## Overview

Pester tests PowerShell code with PowerShell. A test file is named `*.Tests.ps1`, and a small set of commands describes the behavior: `Describe` and `Context` group tests, `It` is one test, `Should` checks a result, `BeforeAll` prepares the file, and `Mock` replaces a command (checked 2026-12-01 in the [Quick Start](https://pester.dev/docs/v5/quick-start)).

| Concept | What it is | Example in this repository |
| --- | --- | --- |
| Test file | A `*.Tests.ps1` file next to the code it tests | [Dev.Yaml.Tests.ps1](../../../scripts/tests/Dev.Yaml.Tests.ps1) tests [Dev.Yaml.psm1](../../../scripts/modules/Dev.Yaml.psm1) |
| Data-driven test | `It 'rejects <Name>' -ForEach @(...)` runs one test for each row | The same file lists the YAML features that the reader refuses |
| Requirement tag | A `# requirements: REQ-...` comment, which `governance trace` reads | Line 2 of `Dev.Yaml.Tests.ps1` |

Pester tests the scripts under `scripts/tests` and `tools/ci`: the modules of [the dev command](dev-command.md), the Dev Container and the realm file, the coverage gate, the DocFX wrapper, the contract conformance script, and the check for native Windows libraries. [PSScriptAnalyzer](psscriptanalyzer.md) lints the same folders in the same run.
Both are pinned in [tools/versions.yaml](../../../tools/versions.yaml), with the SHA-256 of the package, and the verified installer puts them in the git-ignored `.dev/modules` folder ([ADR-0024](../../adr/0024-verified-tool-installer.md)). CI runs one script for both:

[!code-bash[Script tests in CI](../../../.github/workflows/ci.yml#script-tests)]

## Decision rationale

[ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) names Pester for the script tests, and [ADR-0024](../../adr/0024-verified-tool-installer.md) records the pin and why the repository installs it itself.

| Criterion | What was found |
| --- | --- |
| License | Apache-2.0 (checked 2026-12-01 in the [LICENSE file](https://raw.githubusercontent.com/pester/Pester/master/LICENSE)) |
| Maintenance | Version 5.9.0 is the one that the ubuntu-24.04 runner image ships. The inventory records 6.2.0 as the current release on 2026-10-10, and the Pester documentation now says that version 5 is no longer actively maintained (checked 2026-12-01) |
| Cost | A download from the PowerShell Gallery, checked against a SHA-256 in the repository, and no other native prerequisite |
| Trade-off | The tests use the Pester 5 syntax, such as `Should -Be`. Version 6 is a new major version, so moving to it is a reviewed change of its own, and the default pages of pester.dev describe version 6, so use the v5 pages |

## Setup tutorial

**Prerequisites:** a clone of the repository. The first run downloads the pinned modules and needs the network.

1. Analyze and test the scripts, as CI does.

   ```bash illustrative
   ./dev test scripts
   ```

   Expected output includes these lines (checked 2026-12-01). It ends with the Pester counts, and `Failed` must be 0:

   ```text
   Pester 5.9.0, PSScriptAnalyzer 1.25.0
   PSScriptAnalyzer found no problems.
   ```

2. Run one file with the pinned module. This puts the pinned folder first on the module path.

   ```powershell illustrative
   $env:PSModulePath = "$PWD/.dev/modules" + [IO.Path]::PathSeparator + $env:PSModulePath
   Import-Module Pester -RequiredVersion 5.9.0
   Invoke-Pester -Path scripts/tests/Dev.Yaml.Tests.ps1 -Output Minimal
   ```

   Expected output ends with `Tests Passed: 20, Failed: 0, Skipped: 0, Inconclusive: 0, NotRun: 0`.

3. Read a test from that file. It passes a script block, because `Should -Throw` has to run the code to see the exception.

   ```powershell illustrative
   It 'names the file and the line of the problem' {
       { ConvertFrom-DevYaml -Text "a: 1`nb: &x 2" -Source 'sample.yaml' } | Should -Throw 'sample.yaml:2:*'
   }
   ```

4. Update the pin, which only a maintainer does, and never Dependabot ([ADR-0024](../../adr/0024-verified-tool-installer.md)). Download the new package, compare its SHA-512 with the `PackageHash` that the Gallery publishes for that version, and compute the SHA-256.

   ```powershell illustrative
   $version = '5.9.0'
   Invoke-WebRequest -Uri "https://www.powershellgallery.com/api/v2/package/Pester/$version" -OutFile Pester.nupkg
   [Convert]::ToBase64String([Convert]::FromHexString((Get-FileHash Pester.nupkg -Algorithm SHA512).Hash))
   (Get-FileHash Pester.nupkg -Algorithm SHA256).Hash.ToLowerInvariant()
   ```

   The first value must equal the `PackageHash` at `https://www.powershellgallery.com/api/v2/Packages(Id='Pester',Version='5.9.0')`, with the version of your choice. Then edit `version`, `url`, and `sha256` together in `tools/versions.yaml`, update the inventory entry, and run step 1.

**Cleanup:** delete `Pester.nupkg` after step 4. The `.dev` folder is ignored by Git.

## Further research

- [Pester v5 Quick Start](https://pester.dev/docs/v5/quick-start): the commands and the file layout of the version that this repository pins (checked 2026-12-01)
- [The Pester repository](https://github.com/pester/Pester): the source, the license, and the releases (checked 2026-12-01)
- [Pester 5.9.0 release](https://github.com/pester/Pester/releases/tag/5.9.0): the release that the repository pins (checked 2026-12-01)
- [ADR-0024](../../adr/0024-verified-tool-installer.md): the verified installer and the pin policy
