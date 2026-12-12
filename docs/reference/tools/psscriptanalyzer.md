---
title: "PSScriptAnalyzer"
description: "The static checker for PowerShell that lints the dev command and the CI scripts in every script test run, with warnings and errors blocking."
audience: [learners, contributors]
tier: B
tools: [psscriptanalyzer, pester, powershell, dev-command]
introduced: "phase-1"
prerequisites: ["PowerShell 7.4 or newer, which the dev shims start from a local .NET tool", "A clone of the repository, with `dev bootstrap` run once"]
estimated-time: "15 minutes"
last-verified: 2026-12-01
verified-against: { psscriptanalyzer: "1.25.0" }
owner: "@RostomOhannessian"
---

# PSScriptAnalyzer

## Overview

PSScriptAnalyzer reads PowerShell source and checks its quality against a set of rules, without running it, and it reports the problems as errors and warnings (checked 2026-12-01 in [the module overview](https://learn.microsoft.com/en-us/powershell/utility-modules/psscriptanalyzer/overview)). Each finding names the rule, the severity, the file, and the line. The repository uses the default rules, with no settings file, and the severities `Warning` and `Error`.

| Concept | What it is | Where it lives here |
| --- | --- | --- |
| Rule | A named check, such as `PSAvoidUsingWriteHost` | The default rule set of version 1.25.0 |
| Severity | How serious a finding is. Warnings and errors block | `-Severity Warning, Error` in [Invoke-ScriptTests.ps1](../../../scripts/Invoke-ScriptTests.ps1) |
| Suppression | An attribute that silences one rule for one function, with a stated reason | `SuppressMessageAttribute` in [Dev.Common.psm1](../../../scripts/modules/Dev.Common.psm1) |

`scripts/Invoke-ScriptTests.ps1` analyzes `scripts` and `tools/ci`, one folder at a time because `-Path` takes one string, then runs [Pester](pester.md). Any finding fails the run with exit code 1. `dev test scripts` and the `Script tests` job of CI run that script. Both tools are pinned in [tools/versions.yaml](../../../tools/versions.yaml) and installed by the verified installer ([ADR-0024](../../adr/0024-verified-tool-installer.md)).

## Decision rationale

[ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) names PSScriptAnalyzer for the script path, and [ADR-0024](../../adr/0024-verified-tool-installer.md) pins it.

| Criterion | What was found |
| --- | --- |
| License | MIT (checked 2026-12-01 on the [repository](https://github.com/PowerShell/PSScriptAnalyzer)) |
| Maintenance | A Microsoft project. Version 1.25.0 is pinned and was the latest release on 2026-12-01 ([release page](https://github.com/PowerShell/PSScriptAnalyzer/releases/tag/1.25.0)) |
| Cost | A download from the PowerShell Gallery, checked against a SHA-256 in the repository |
| Trade-off | It finds style and safety problems and not wrong behavior, which Pester tests. A rule can be wrong for a tool: the dev command writes to the host on purpose, so its functions suppress `PSAvoidUsingWriteHost` and say why |

## Setup tutorial

**Prerequisites:** the pinned modules, which `dev bootstrap` or `dev test scripts` installs into the git-ignored `.dev/modules` folder.

1. Analyze the scripts with the pinned module. No output means no finding.

   ```powershell illustrative
   $env:PSModulePath = "$PWD/.dev/modules" + [IO.Path]::PathSeparator + $env:PSModulePath
   Import-Module PSScriptAnalyzer -RequiredVersion 1.25.0
   Invoke-ScriptAnalyzer -Path scripts -Recurse -Severity Warning, Error
   ```

2. Make a rule fire on a snippet.

   ```powershell illustrative
   Invoke-ScriptAnalyzer -ScriptDefinition 'function Get-Thing { Write-Host "hi" }' -Severity Warning, Error | Format-Table RuleName, Severity -AutoSize
   ```

   Expected output (checked 2026-12-01):

   ```text
   RuleName              Severity
   --------              --------
   PSAvoidUsingWriteHost  Warning
   ```

3. Read how the repository answers such a finding. Line 85 of `Dev.Common.psm1` puts this attribute on one function, so the reason is next to the code that needs it:

   ```powershell illustrative
   [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingWriteHost', '', Justification = 'The dev command is an interactive tool, and coloured status lines are its output.')]
   ```

4. Update the pin with the steps of [Pester](pester.md), using the package `PSScriptAnalyzer` and the address `https://www.powershellgallery.com/api/v2/package/PSScriptAnalyzer/<version>`. A maintainer does it, and Dependabot cannot.

**Cleanup:** none. Steps 1 and 2 read only.

## Further research

- [PSScriptAnalyzer module overview](https://learn.microsoft.com/en-us/powershell/utility-modules/psscriptanalyzer/overview): what the module does and how to run it (checked 2026-12-01)
- [List of PSScriptAnalyzer rules](https://learn.microsoft.com/en-us/powershell/utility-modules/psscriptanalyzer/rules/readme): every rule with its severity (checked 2026-12-01)
- [Using PSScriptAnalyzer](https://learn.microsoft.com/en-us/powershell/utility-modules/psscriptanalyzer/using-scriptanalyzer): settings files and suppression (checked 2026-12-01)
- [The PSScriptAnalyzer repository](https://github.com/PowerShell/PSScriptAnalyzer): the source and the license (checked 2026-12-01)
