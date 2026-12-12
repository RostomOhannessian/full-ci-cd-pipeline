---
title: "Microsoft.Testing.Platform"
description: "The test runner that every test project of the repository carries inside its executable, which dotnet test starts in the mode that global.json selects, with TRX and coverage as extensions."
audience: [learners, contributors]
tier: A
tools: [microsoft-testing-platform, xunit-v3, ms-code-coverage, dotnet-sdk, reportgenerator]
introduced: "phase-1"
prerequisites: ["The .NET SDK 10.0.401, or the Linux image of the .NET SDK page", "A clone of the repository", "Some knowledge of xUnit tests, from the xUnit v3 page"]
estimated-time: "25 minutes"
last-verified: 2026-12-01
verified-against: { microsoft-testing-platform: "2.4.1" }
owner: "@RostomOhannessian"
---

# Microsoft.Testing.Platform

## Overview

Microsoft.Testing.Platform (MTP) is a test runner that lives inside the test project. A test project is an executable, MTP is a library in it, and nothing else, such as `vstest.console`, is needed to run the tests. It is an alternative to VSTest, the runner that `dotnet test` used before the .NET 10 SDK (checked 2026-12-01 on [the MTP overview](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-intro)).
In this repository a test framework, xUnit v3, supplies the tests, and MTP starts them, filters them, and reports the result as an exit code and files.

| Concept | What it is | Where it appears here |
| --- | --- | --- |
| Test application | A test project built as an executable with its own runner | Every project under `tests`, with `OutputType` Exe in [tests/Directory.Build.props](../../../tests/Directory.Build.props) |
| MTP mode of `dotnet test` | The mode of the .NET 10 SDK in which `dotnet test` starts the executables and passes options to them. The `test.runner` key of `global.json` selects it | [global.json](../../../global.json) |
| Extension | A package that adds options and outputs, registered when the project compiles. An option exists only when its package is referenced | `--report-trx` and `--coverage` |
| Exit code | The result of a run: 0 passed, 2 a test failed, 5 the options were invalid, 8 no test ran | Read by CI, `dev`, and the labs |

| Package | Resolved version | What it adds |
| --- | --- | --- |
| `xunit.v3` | 4.0.1 | The framework, and through `xunit.v3.mtp-v2` the MTP adapter and the platform |
| `Microsoft.Testing.Platform` | 2.4.1, transitive | The runner |
| `Microsoft.Testing.Extensions.TrxReport` | 2.4.1 | `--report-trx` |
| `Microsoft.Testing.Extensions.CodeCoverage` | 18.11.2 | `--coverage` ([Microsoft Code Coverage](ms-code-coverage.md)) |
| `Microsoft.Testing.Extensions.Telemetry` | 2.4.0, transitive | Usage telemetry, which can be switched off |

The versions are the ones that `tests/Catalog.Architecture.Tests/packages.lock.json` resolves (checked 2026-12-01). One executable has two command lines. `dotnet test` passes `--server`, and the executable that xUnit v3 4.0.1 generates then runs MTP. Started any other way, it runs xUnit's own console runner, which has other options (read in the generated entry point and run in the Linux image, checked 2026-12-01).

```mermaid
flowchart LR
  accTitle: Two ways to start the same test executable
  accDescr: The command dotnet test starts the test executable with the server option, so the executable runs Microsoft.Testing.Platform with the filters, the TRX extension, the coverage extension, and the exit codes. Running the executable directly starts the xUnit console runner, which has other options and no coverage option.
  DT["dotnet test --project ..."] -->|"adds --server"| EXE["Test executable"]
  RUN["dotnet Catalog.X.Tests.dll"] --> EXE
  EXE -->|"with --server"| MTP["MTP: --filter-class, --report-trx, --coverage, exit codes"]
  EXE -->|"without it"| NATIVE["xUnit runner: -class, -trait, -list"]
```

## Decision rationale

[ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) chose MTP with Microsoft Code Coverage over VSTest with coverlet, because `coverlet.collector` is incompatible with MTP version 2 (verification record, checked 2026-10-04). [Spike 1.c](../../research/spikes/1.c-mtp-coverage-stryker.md) proved the combination on 2026-10-06: with the `global.json` switch, xUnit v3 4.0.1 ran 7 tests through `dotnet test --project`, and TRX and Cobertura files came out.

| Criterion | What was found |
| --- | --- |
| License | MIT (checked 2026-12-01 in [the testfx license file](https://raw.githubusercontent.com/microsoft/testfx/main/LICENSE)) |
| Maintenance | Microsoft supports only the latest released version of MTP (checked 2026-12-01 on the overview page). The repository resolves 2.4.1, and NuGet lists 2.5.3 as the newest (checked 2026-12-01) |
| Cost | No installation. The platform arrives as a package of xUnit v3 |
| Trade-off | The options belong to extensions, and the command line differs from the xUnit one |

- **A missing extension is an error.** An option that no referenced package registers fails the run with exit code 5 (checked 2026-12-01 on [the dotnet test reference](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-mtp)), so `tests/Directory.Build.props` gives every project the TRX and coverage packages.
- **All or nothing.** When `global.json` selects MTP, `dotnet test` expects every test project to use it, and a VSTest project is an error (same page).
- **Two filter syntaxes.** The documentation and the scripts use the MTP form, such as `--filter-class "*CurrencyTests"`.
- **Telemetry.** MTP collects usage data unless a person opts out, which the section on security explains.
- **The platform moves.** A new xUnit v3 release can bring a new platform version, and Stryker.NET's MTP runner is still a preview, so its mutation score is a report and not a gate (ADR-0018).

## Setup tutorial

**Prerequisites:** the prerequisites in the front matter. The commands run from the repository root, and the first run restores packages.

1. List the tests of one class without running them.

   ```bash illustrative
   dotnet test --project tests/Catalog.Architecture.Tests --configuration Release --list-tests --filter-class "*TestProjectConventionTests"
   ```

   Expected output lists the two tests by their full names and ends with `Discovered 2 tests.` (checked 2026-12-01).

2. Run them.

   ```bash illustrative
   dotnet test --project tests/Catalog.Architecture.Tests --configuration Release --filter-class "*TestProjectConventionTests"
   ```

   Expected output ends with the summary below, followed by a `duration` line (checked 2026-12-01):

   ```text
   Test run summary: Passed!
     total: 2
     failed: 0
     succeeded: 2
     skipped: 0
   ```

3. Select tests by a trait instead of a class. The tests carry `[Trait("Requirement", "REQ-QUA-004")]`, and the filter finds the two of this project that prove it.

   ```bash illustrative
   dotnet test --project tests/Catalog.Architecture.Tests --configuration Release --filter-trait "Requirement=REQ-QUA-004"
   ```

4. Match nothing on purpose. A run that finds no test is a failure, and it says so.

   ```bash illustrative
   dotnet test --project tests/Catalog.Architecture.Tests --configuration Release --filter-class "*NoSuchClass"
   ```

   Expected output includes `Zero tests ran` and `Test run completed with non-success exit code: 8`, and the exit code is 8.

5. Write a TRX file to a folder of your own.

   ```bash illustrative
   dotnet test --project tests/Catalog.Architecture.Tests --configuration Release --filter-trait "Requirement=REQ-QUA-004" --report-trx --results-directory TestResults/probe
   ```

   Expected output lists `Catalog.Architecture.Tests_net10.0_x64.trx` under `In process file artifacts produced`. The name is `<project>_<framework>_<architecture>.trx`.

6. Start the executable without `dotnet test`. It runs xUnit's own runner, which has its own options, such as `-class`, `-trait`, and `-result-trx`, and no coverage option.

   ```bash illustrative
   dotnet tests/Catalog.Architecture.Tests/bin/Release/net10.0/Catalog.Architecture.Tests.dll -class "Catalog.Architecture.Tests.TestProjectConventionTests"
   ```

   Expected output ends with `Total: 2, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0`. Adding `--filter-class` here fails with `unknown option`, because that option belongs to MTP.

**Cleanup:** delete `TestResults/probe`. Git ignores `TestResults`.

## How this project uses it

- **The switch.** `global.json` sets `test.runner` to `Microsoft.Testing.Platform`, so `dotnet test` in the repository always runs in MTP mode ([.NET SDK](dotnet-sdk.md)).
- **The references.** `tests/Directory.Build.props` makes each test project an executable, turns on the invariant culture, and references `xunit.v3`, the coverage extension, and the TRX extension. Versions are central in [Directory.Packages.props](../../../Directory.Packages.props).
- **One option in a project file.** `Catalog.Architecture.Tests` passes `--coverage-settings` through the MSBuild property `TestingPlatformCommandLineArguments`, so the coverage tool leaves the production assemblies alone.
- **CI.** The `Build and test` job of [ci.yml](../../../.github/workflows/ci.yml) runs `dotnet test --solution ProductCatalog.slnx --configuration Release --no-build --coverage --coverage-output-format cobertura --report-trx --results-directory TestResults`. The thresholds script reads the Cobertura files, [ReportGenerator](reportgenerator.md) writes the summary, and the TRX files are kept for seven days.
- **The `dev` command.** `dev test unit` and `dev test architecture` run `dotnet test --project` for each project of the suite ([the dev command](dev-command.md)).
- **The Linux run.** [run-linux-tests.sh](../../../tools/lint/run-linux-tests.sh) runs the same solution command with coverage in the pinned image.
- **TRX to Markdown.** `governance test-summary --results TestResults` renders the TRX files as Markdown. No workflow runs it yet (checked 2026-12-01).

## Validation and troubleshooting

The exit code is the verdict. 0 means every selected test ran and passed (checked 2026-12-01 on [the MTP troubleshooting page](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-troubleshooting)).

| Symptom | Cause | Fix |
| --- | --- | --- |
| Exit code 8 and `Zero tests ran` | A filter matched no test | Check the pattern with `--list-tests`. A class filter takes a full name, and `*` is a wildcard |
| Exit code 5 and an unknown option | The option belongs to an extension that the project does not reference | Reference the package of the extension, as `tests/Directory.Build.props` does |
| Exit code 2 | At least one test failed | Read the failed lines above the summary. The reproduction commands of the labs show one |
| `unknown option: --filter-class` | You started the executable directly, which runs the xUnit runner | Use `dotnet test --project`, or the xUnit option `-class` |
| An error that a project does not use MTP | A VSTest project is in a solution while `global.json` selects MTP | Move the project to xUnit v3 on MTP, or out of the solution |
| No TRX or Cobertura file | The options were left out | Add `--report-trx` or `--coverage` and a `--results-directory` |

## Security and operations

- **Telemetry.** The telemetry extension comes with xUnit v3. It collects usage data, not personal data, and you switch it off with the environment variable `TESTINGPLATFORM_TELEMETRY_OPTOUT` or `DOTNET_CLI_TELEMETRY_OPTOUT` set to `1` (checked 2026-12-01 on [the MTP telemetry page](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-telemetry)). The `ci`, `docs`, and `governance` workflows set the second variable, and so does the Dev Container. A host shell does not.
- **Local details in results.** TRX files record the computer and user names, and Cobertura files hold absolute paths (spike 1.c). Never commit or paste them. CI uploads only the TRX files and the summary.
- **Supply chain.** The platform and the TRX extension are MIT-licensed packages (spike 1.c) that come through the locked, signed restore. The coverage extension is the exception, because its license is not an OSI license, and its page explains the terms.
- **Updates.** Dependabot proposes the test packages in a group ([Dependabot](dependabot.md)). A new MTP version arrives through xUnit v3, and the lock file shows it.
- **Blast radius.** A change to `global.json` or `tests/**` runs the build, format, and license jobs ([blast-radius-map.yaml](../../../governance/policies/blast-radius-map.yaml)).

## Lab

[Lab 2: Walk the boundaries](../../labs/walk-the-boundaries.md) runs MTP for you. Its run step starts `dotnet test --project tests/Catalog.Architecture.Tests`, and you read the exit code and the summary line, `Passed!` with the total. You then add a forbidden project reference, run the tests again, and read a failed test with a nonzero exit code that names the rule and the reference. The lab restores the project file at the end.

## Further research

- [Microsoft.Testing.Platform overview](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-intro): the model, the support policy, and the supported frameworks (checked 2026-12-01)
- [dotnet test with MTP](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-mtp): the options of the MTP mode of the .NET 10 SDK (checked 2026-12-01)
- [Testing with dotnet test](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-with-dotnet-test): the VSTest mode and the MTP mode (checked 2026-12-01)
- [MTP troubleshooting and exit codes](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-troubleshooting): what each exit code means (checked 2026-12-01)
- [Microsoft Testing Platform in xUnit.net v3](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform): the two command lines and the package choices (checked 2026-12-01)
