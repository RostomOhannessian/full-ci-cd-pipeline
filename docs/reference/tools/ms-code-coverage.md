---
title: "Microsoft Code Coverage"
description: "The coverage extension of Microsoft.Testing.Platform that measures which lines and branches the tests run, accepted as a tool-only dependency under the license policy."
audience: [learners, contributors]
tier: B
tools: [ms-code-coverage, microsoft-testing-platform, xunit-v3, reportgenerator]
introduced: "phase-1"
prerequisites: [".NET SDK 10.0.401, which global.json pins", "A clone of the repository", "PowerShell 7 for step 2"]
estimated-time: "15 minutes"
last-verified: 2026-12-01
verified-against: { ms-code-coverage: "18.11.2" }
owner: "@RostomOhannessian"
---

# Microsoft Code Coverage

## Overview

Coverage says which lines and branches of the production code ran while the tests ran. In this repository every test project is an xUnit v3 executable on Microsoft.Testing.Platform (MTP), and [tests/Directory.Build.props](../../../tests/Directory.Build.props) gives each one the package `Microsoft.Testing.Extensions.CodeCoverage`.
The extension registers itself with MTP and adds the options `--coverage`, `--coverage-output-format`, and `--coverage-settings` (checked 2026-12-01 in [the .NET documentation](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-code-coverage)).

| Concept | What it is | Where it lives here |
| --- | --- | --- |
| Instrumentation | The extension changes the assemblies that a test loads, so that it can count executed lines and branches. An assembly that no test loads is not measured | The extension is referenced in `tests/Directory.Build.props` |
| Cobertura | The XML coverage format. One file for each test assembly, named `<guid>.cobertura.xml` | `--coverage-output-format cobertura` in the [ci workflow](../../../.github/workflows/ci.yml) |
| Settings file | XML that includes or excludes modules | [coverage.settings.xml](../../../tests/Catalog.Architecture.Tests/coverage.settings.xml) keeps the production assemblies out of the architecture tests |
| Gate | The thresholds that fail the build | [Test-CoverageThresholds.ps1](../../../tools/ci/Test-CoverageThresholds.ps1) reads [coverage-thresholds.json](../../../governance/policies/coverage-thresholds.json) |

The thresholds are 90% of lines and 80% of branches for the Domain, 85% and 80% for the Application, and 80% of lines for the solution. The gate also fails an assembly that has code and no coverage data, so "not measured" cannot read as "covered". [ReportGenerator](reportgenerator.md) turns the same files into a readable summary.
The architecture tests read the production assemblies from disk. On Linux the extension adds a tracker type to each assembly that it instruments, and the rules would report that type, so the settings file excludes the production assemblies from that project.

## Decision rationale

[ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) chose MTP with this extension, because `coverlet.collector` is incompatible with MTP version 2 (verification record, checked 2026-10-04).

| Criterion | What was found |
| --- | --- |
| License | The Microsoft .NET Library License. It is not an OSI license, so [ADR-0004](../../adr/0004-licensing-and-dependency-license-policy.md) accepts it as a tool-only exception. Microsoft describes the package as free to use and closed source (checked 2026-12-01 in [the .NET documentation](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-code-coverage)) |
| Terms | You may use the software to design, develop, and test applications. Distribution needs protective terms and an indemnity (checked 2026-12-01 on the [NuGet license page](https://www.nuget.org/packages/Microsoft.Testing.Extensions.CodeCoverage/18.11.2/license)), so no shipped artifact may contain it |
| Maintenance | Pinned at 18.11.2, which spike 1.c exercised. Version 18.12.0 exists, and WP1.1 left it to a Dependabot pull request |
| Trade-off | [license-overrides.json](../../../governance/policies/license-overrides.json) names the exact version, so a bump fails the license gate until someone reads the new terms. A test also fails when the package reaches a production project ([ADR-0020](../../adr/0020-dependency-intake-controls.md)) |

## Setup tutorial

**Prerequisites:** the .NET SDK that `global.json` pins, and PowerShell 7 for step 2. The restore fetches the package.

1. Run one test project with coverage. CI runs the same options over the whole solution.

   ```bash illustrative
   dotnet test --project tests/Catalog.Domain.Tests --configuration Release --coverage --coverage-output-format cobertura --report-trx --results-directory TestResults
   ```

   Expected output ends with the summary `Test run summary: Passed!` and the artifacts that the run produced (checked 2026-12-01):

   ```text
   In process file artifacts produced:
     - TestResults/<guid>.cobertura.xml
     - TestResults/Catalog.Domain.Tests_net10.0_x64.trx
   ```

2. Check the thresholds, as CI does. This run covers one project, so the gate fails for each assembly that no test loaded, and it says why.

   ```bash illustrative
   pwsh -NoProfile -File tools/ci/Test-CoverageThresholds.ps1 -CoverageFile 'TestResults/*.cobertura.xml'
   ```

   Expected output is a table with one row for each check, then a verdict with exit code 1 (checked 2026-12-01):

   ```text
   | Catalog.Application | lines |  |  | Fail | The assembly has code but no coverage data. No test loaded it, so it is not measured. |
   | Catalog.Domain | lines | 90% | 99.63% | Pass | 271 of 272. |
   Coverage gate failed: 4 check(s) below the policy.
   ```

   CI runs every test project before it runs the gate, so the gate sees the data of the whole solution.

**Cleanup:** delete the `TestResults` folder. Git ignores it, and you must never commit it: raw coverage files embed local paths and host names.

## Further research

- [Microsoft.Testing.Platform code coverage](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-code-coverage): the options, the output files, and the settings (checked 2026-12-01)
- [The Microsoft Code Coverage repository](https://github.com/microsoft/codecoverage): the documentation and samples of the tool (checked 2026-12-01)
- [Microsoft.Testing.Extensions.CodeCoverage on NuGet](https://www.nuget.org/packages/Microsoft.Testing.Extensions.CodeCoverage): the package and its versions (checked 2026-12-01)
- [ADR-0018](../../adr/0018-test-stack-and-quality-gates.md): the test stack and the quality gates
