---
title: "ReportGenerator"
description: "The local .NET tool that turns Cobertura coverage files into the Markdown summary of every CI run, while the thresholds are checked by a separate script."
audience: [learners, contributors]
tier: B
tools: [reportgenerator, ms-code-coverage, dotnet-sdk]
introduced: "phase-1"
prerequisites: [".NET SDK 10.0.401, which global.json pins", "A clone of the repository"]
estimated-time: "10 minutes"
last-verified: 2026-12-01
verified-against: { reportgenerator: "5.5.11" }
owner: "@RostomOhannessian"
---

# ReportGenerator

## Overview

A Cobertura file is a long XML document that nobody reads. ReportGenerator parses coverage files from many tools, including Cobertura, and writes human-readable reports in many formats, and it can merge several files into one report (checked 2026-12-01 in the [README](https://github.com/danielpalme/ReportGenerator)). It takes three arguments here:

| Argument | What it sets | Value in the `ci` workflow |
| --- | --- | --- |
| `-reports:` | The coverage files to read, with globbing | `TestResults/*.cobertura.xml`, which [Microsoft Code Coverage](ms-code-coverage.md) writes |
| `-targetdir:` | The folder for the report | `TestResults/report` |
| `-reporttypes:` | The output formats | `MarkdownSummaryGithub`, a Markdown summary for a job summary |

The `Summarize coverage` step of [ci.yml](../../../.github/workflows/ci.yml) restores the local tools, runs the tool, and appends `SummaryGithub.md` to the job summary of the run. It runs even when a test failed, and the `test-results` artifact keeps the Markdown for seven days.
ReportGenerator reports coverage and never gates on it. [Test-CoverageThresholds.ps1](../../../tools/ci/Test-CoverageThresholds.ps1) enforces the thresholds in a separate step.

## Decision rationale

[ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) records that ReportGenerator 5.5.11 parsed the Cobertura output of the MTP coverage extension in spike 1.c (2026-10-06).

| Criterion | What was found |
| --- | --- |
| License | Apache-2.0 (checked 2026-12-01 in the [README](https://github.com/danielpalme/ReportGenerator)) |
| Maintenance | A local tool, pinned at 5.5.11 in [.config/dotnet-tools.json](../../../.config/dotnet-tools.json), with the command `reportgenerator`. A new version is a reviewed change to that file |
| Cost | A tool restore and a fraction of a second in the job |
| Trade-off | The project sells a PRO license and gives sponsors extra features (checked 2026-12-01 in the README). The free tool leaves some fields out: the summary shows "Feature is only available for sponsors" for method coverage |

## Setup tutorial

**Prerequisites:** the .NET SDK that `global.json` pins. The commands run from the repository root.

1. Restore the local tools. The restore installs the pinned version of every tool in the manifest.

   ```bash illustrative
   dotnet tool restore
   ```

   Expected output includes this line (checked 2026-12-01):

   ```text
   Tool 'dotnet-reportgenerator-globaltool' (version '5.5.11') was restored. Available commands: reportgenerator
   ```

2. Produce a coverage file. Run the test command of [Microsoft Code Coverage](ms-code-coverage.md), so that `TestResults` holds a `*.cobertura.xml` file.

3. Write the summary, with the command of the `ci` workflow, and read it.

   ```bash illustrative
   dotnet reportgenerator "-reports:TestResults/*.cobertura.xml" "-targetdir:TestResults/report" "-reporttypes:MarkdownSummaryGithub"
   cat TestResults/report/SummaryGithub.md
   ```

   Expected output of the first command ends with these lines, and the time varies:

   ```text
   Writing report file 'TestResults/report/SummaryGithub.md'
   Report generation took 0.1 seconds
   ```

   The summary is a table with the line coverage, the `Covered lines` and `Coverable lines` rows, and the branch coverage, followed by one row for each class.

**Cleanup:** delete the `TestResults` folder. Git ignores it, and raw coverage files embed local paths and host names, so never commit it.

## Further research

- [The ReportGenerator repository](https://github.com/danielpalme/ReportGenerator): the parameters, the report types, and the license (checked 2026-12-01)
- [dotnet-reportgenerator-globaltool on NuGet](https://www.nuget.org/packages/dotnet-reportgenerator-globaltool): the package that the tool manifest pins (checked 2026-12-01)
- [ADR-0018](../../adr/0018-test-stack-and-quality-gates.md): the test stack, and the spike that showed the two tools work together
