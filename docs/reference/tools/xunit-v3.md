---
title: "xUnit v3"
description: "The test framework of every .NET test project in the repository, run on Microsoft.Testing.Platform, with requirement traits, shared fixtures, and parallelism declared for each project."
audience: [learners, contributors]
tier: A
tools: [xunit-v3, microsoft-testing-platform, archunitnet, awesomeassertions, testcontainers-dotnet]
introduced: "phase-1"
prerequisites: ["The .NET SDK 10.0.401, or the Linux image of the .NET SDK page", "A clone of the repository", "Docker only for the container-based suites that the page mentions"]
estimated-time: "35 minutes"
last-verified: 2026-12-01
verified-against: { xunit-v3: "4.0.1" }
owner: "@RostomOhannessian"
---

# xUnit v3

## Overview

xUnit.net is a free, open-source unit testing tool for .NET. Version 3 builds a test project as a stand-alone executable, and [Microsoft.Testing.Platform](microsoft-testing-platform.md) runs it from `dotnet test` (checked 2026-12-01 on [the getting started guide](https://xunit.net/docs/getting-started/v3/getting-started)).
All eight .NET test projects under `tests` use it, including the tests of the two auditors.

| Concept | What it is | Where it appears here |
| --- | --- | --- |
| Fact and Theory | A `[Fact]` is one test. A `[Theory]` runs one method for each data row | `[Fact]` in [TestProjectConventionTests.cs](../../../tests/Catalog.Architecture.Tests/TestProjectConventionTests.cs) |
| Instance per test | xUnit creates a new instance of the test class for each test, so the constructor is the setup | Every test class |
| Trait | A name and value on a test, which filters and tools read | `[Trait("Requirement", "REQ-QUA-004")]` |
| Fixture | Shared setup that is created once. A class fixture serves one class, a collection fixture several classes, and an assembly fixture, new in v3, the whole assembly | `SqlServerFixture` and `CatalogDatabaseFixture` |
| Test collection | Tests of one collection run one after another, and different collections run in parallel. By default each class is a collection | `ExportedMetricsAlone` |
| Test context | `TestContext.Current` holds the cancellation token of the running test | `TestContext.Current.CancellationToken` |
| Runner configuration | A JSON file that sets parallelism and other options for one assembly | `xunit.runner.json` in each test project |

[Requirement traceability](../../explanation/requirement-traceability.md) explains why each test names a requirement, and [Testing pyramid and determinism](../../explanation/testing-pyramid-and-determinism.md) explains the layers of the suites.

## Decision rationale

[ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) chose xUnit v3 on Microsoft.Testing.Platform. It rejected TUnit, which is newer and less proven, and MSTest and NUnit, whose fit with the evidence for xUnit v3, ArchUnitNET's xUnit v3 package, and the teaching material was weaker. [Spike 1.d](../../research/spikes/1.d-testcontainers-mssql.md) started a SQL Server container in about six seconds from a shared xUnit v3 assembly fixture.

| Criterion | What was found |
| --- | --- |
| License | Apache-2.0 (checked 2026-12-01 in [the xunit license file](https://raw.githubusercontent.com/xunit/xunit/main/LICENSE)) |
| Maintenance | `xunit.v3` 4.0.1 is pinned in [Directory.Packages.props](../../../Directory.Packages.props). NuGet lists 4.0.3 as the newest release (checked 2026-12-01), and Dependabot proposes the test stack as a group ([Dependabot](dependabot.md)) |
| Cost | One package reference for each test project. It brings the MTP adapter and the xUnit analyzers |
| Trade-off | Test projects are executables, and tests run in parallel by default |

- **Public classes in an executable.** The test projects are executables and need public test classes, so `.editorconfig` switches off the analyzer rule CA1515 for `tests/**`. Test names are sentences with underscores, so it switches off CA1707 there too.
- **Parallel by default.** Classes run in parallel, so an assembly fixture is used by many tests at once and must tolerate that (checked 2026-12-01 on [the shared context page](https://xunit.net/docs/shared-context)). The container suites give each class a database of its own for that reason.
- **Parallelism lives in a file.** Each project declares it in `xunit.runner.json`, and a test fails when a project lacks the file ([ADR-0018](../../adr/0018-test-stack-and-quality-gates.md)). The `CollectionBehavior` properties for parallelism are compile errors in 4.0.1, and the attribute that replaces them is `Xunit.v3.ParallelizationAttribute` (compiled in the Linux image, checked 2026-12-01), so the file is a choice of the repository and not a limit of the package.
- **Two command lines.** The test executable has xUnit's own options and MTP's options ([Microsoft.Testing.Platform](microsoft-testing-platform.md)).

## Setup tutorial

**Prerequisites:** the prerequisites in the front matter. The commands run from the repository root. This tutorial adds one scratch file and deletes it at the end.

1. Read the convention tests. Each is a `[Fact]` with a requirement trait, and one asserts the culture:

   [!code-csharp[The convention tests](../../../tests/Catalog.Architecture.Tests/TestProjectConventionTests.cs)]

2. Read the runner configuration that the first test requires in every test project:

   [!code-json[The runner configuration](../../../tests/Catalog.Architecture.Tests/xunit.runner.json)]

   It lets classes run in parallel, with at most four threads and the conservative algorithm, which starts only as many tests as there are threads (checked 2026-12-01 on [the parallel page](https://xunit.net/docs/running-tests-in-parallel)). For a version 4 project, `parallelizeTestCollections` maps to the parallel mode `collections` (checked 2026-12-01 on [the configuration page](https://xunit.net/docs/config-xunit-runner-json)).

3. Create `tests/Catalog.Domain.Tests/ScratchTests.cs` with one fact and one theory. The second row is wrong on purpose.

   ```csharp
   using Xunit;

   namespace Catalog.Domain.Tests;

   public sealed class ScratchTests
   {
       [Fact]
       [Trait("Requirement", "REQ-QUA-004")]
       public void Two_plus_two_is_four()
       {
           Assert.Equal(4, 2 + 2);
       }

       [Theory]
       [InlineData(1, 2)]
       [InlineData(2, 5)]
       public void Doubling_a_number_gives_its_double(int input, int expected)
       {
           Assert.Equal(expected, input * 2);
       }
   }
   ```

4. Run the class.

   ```bash illustrative
   dotnet test --project tests/Catalog.Domain.Tests --configuration Release --filter-class "*ScratchTests"
   ```

   Expected output includes these lines, with exit code 2 (checked 2026-12-01 in the Linux image). The failed row names its values:

   ```text
   failed Catalog.Domain.Tests.ScratchTests.Doubling_a_number_gives_its_double(input: 2, expected: 5)
     Assert.Equal() Failure: Values differ
     Expected: 5
     Actual:   4
   Test run summary: Failed!
     total: 3
     failed: 1
     succeeded: 2
   ```

5. Change the `5` to a `4` and run the command again. Expected output ends with `Test run summary: Passed!` and `total: 3`.
6. List the requirement IDs that the architecture tests claim. This uses xUnit's own runner on the built assembly, and it reads the traits without running a test.

   ```bash illustrative
   dotnet build tests/Catalog.Architecture.Tests --configuration Release
   dotnet tests/Catalog.Architecture.Tests/bin/Release/net10.0/Catalog.Architecture.Tests.dll -list traits
   ```

   Expected output ends with one line that starts `"Requirement": ["REQ-APP-001", "REQ-APP-002",` and lists the IDs of the project (checked 2026-12-01).

**Cleanup:** delete `tests/Catalog.Domain.Tests/ScratchTests.cs`. The trait of the scratch test names a real requirement, so leaving the file would change the traceability report.

## How this project uses it

- **One setup for all projects.** [tests/Directory.Build.props](../../../tests/Directory.Build.props) references `xunit.v3`, makes each project an executable, and turns on the invariant culture. `Catalog.Infrastructure.Tests` turns the invariant globalization mode off, because SqlClient does not support it, and sets the culture in code with a `[ModuleInitializer]` in `Support/InvariantCulture.cs`.
- **A requirement on every test.** A test names the requirement that it proves, and `governance trace` reads the attribute ([Requirement traceability](../../explanation/requirement-traceability.md)).
- **Determinism rules as tests.** [TestProjectConventionTests.cs](../../../tests/Catalog.Architecture.Tests/TestProjectConventionTests.cs) fails when a test project lacks `xunit.runner.json` and when the tests do not run under the invariant culture (REQ-QUA-004).
- **Fixtures in two layers.** [SqlServerFixture.cs](../../../tests/Catalog.Infrastructure.Tests/Support/SqlServerFixture.cs) is an assembly fixture, registered with `[assembly: AssemblyFixture(...)]`, that starts one container for the whole assembly. [CatalogDatabaseFixture.cs](../../../tests/Catalog.Infrastructure.Tests/Support/CatalogDatabaseFixture.cs) is a class fixture that takes it as a constructor argument and creates and migrates a database for one class ([Testcontainers for .NET](testcontainers-dotnet.md)). `Catalog.Api.Tests` links the same source files, so its assembly gets the same fixtures.
- **Async setup.** Fixtures and some test classes implement `IAsyncLifetime`, whose `InitializeAsync` and `DisposeAsync` return `ValueTask` in version 3.
- **Cancellation.** Tests pass `TestContext.Current.CancellationToken`. The analyzer rule xUnit1051 reports a call that omits a token as a warning (checked 2026-12-01 on [the rule page](https://xunit.net/xunit.analyzers/rules/xUnit1051)), and the repository turns warnings into errors.
- **One collection that runs alone.** [ExportedMetricsAlone.cs](../../../tests/Catalog.Api.Tests/Support/ExportedMetricsAlone.cs) disables parallelization for the classes that read process-wide metric streams.
- **Other libraries.** Assertions come from `Assert` and [AwesomeAssertions](awesomeassertions.md), the architecture rules from [ArchUnitNET](archunitnet.md), and the code coverage from the MTP extension ([Microsoft Code Coverage](ms-code-coverage.md)).

## Validation and troubleshooting

CI runs every project in `Build and test`, and a failure there prints the failed test names above the summary.

| Symptom | Cause | Fix |
| --- | --- | --- |
| A build error from xUnit1051 | A call that accepts a `CancellationToken` omits it, and warnings are errors | Pass `TestContext.Current.CancellationToken` |
| `Every_test_project_declares_its_parallelism_in_xunit_runner_json` fails | A new test project has no `xunit.runner.json` | Add the file and the `<Content Include="xunit.runner.json" CopyToOutputDirectory="PreserveNewest" />` item |
| A compile error that says "Please set ParallelizationAttribute.Mode instead" | A `CollectionBehavior` property for parallelism, which is an error in 4.0.1 | Use `xunit.runner.json`, or `[assembly: Xunit.v3.Parallelization(...)]` |
| xUnit cannot satisfy a constructor argument | The test class lacks `IClassFixture<T>`, and the fixture is not an assembly fixture | Add the interface, or register the fixture with `[assembly: AssemblyFixture(typeof(T))]` |
| A test passes alone and fails with the others | Classes share process-wide state and run in parallel | Give each class its own state, or put the classes in a collection that disables parallelization |
| `dotnet test` reports `Zero tests ran` | A filter matched nothing | See the troubleshooting table of the MTP page |
| A container suite fails at startup | Docker is not running, or the host cannot run the SQL Server image | Start Docker. On Apple Silicon use a Codespace or an x86-64 host ([ADR-0034](../../adr/0034-integration-test-database-strategy-and-linux-run.md)) |

## Security and operations

- **Test data.** Tests use synthetic data from builders. The SQL Server fixture generates its password for each run, so no credential is in a test file.
- **Containers.** The fixtures start containers through the Docker daemon, which is root-equivalent on a Linux host. The `linux-tests` service that mounts the socket is a reviewed exception for a developer machine ([ADR-0034](../../adr/0034-integration-test-database-strategy-and-linux-run.md)).
- **Supply chain.** `xunit.v3` and its packages come through the locked, signed restore and the license gate. Its analyzers run in every build.
- **No tolerance for flakiness.** ADR-0018 allows no blanket retries, and a quarantined test expires after seven days. A random failure is a defect of the test or of the code.
- **Blast radius.** A change under `tests/**` runs the build, format, and license jobs ([blast-radius-map.yaml](../../../governance/policies/blast-radius-map.yaml)), and a new package needs the lock files committed.

## Lab

[Lab 2: Walk the boundaries](../../labs/walk-the-boundaries.md) runs xUnit tests and reads a failure. You run the tests of `tests/Catalog.Architecture.Tests` and see them pass, then you give `Catalog.Contracts` a reference to `Catalog.Domain` and run them again. One test, `Every_production_project_follows_the_layer_reference_policy`, fails, and its message names the project and the reference. The lab then restores the project file, and its break-it section lets you predict which test fails for a package reference in the domain.

## Further research

- [Getting started with xUnit.net v3](https://xunit.net/docs/getting-started/v3/getting-started): the project shape, the test attributes, and running with `dotnet run` (checked 2026-12-01)
- [Sharing context between tests](https://xunit.net/docs/shared-context): constructor setup, class, collection, and assembly fixtures (checked 2026-12-01)
- [Running tests in parallel](https://xunit.net/docs/running-tests-in-parallel): test collections, the parallel modes, and the opt-outs (checked 2026-12-01)
- [Config with xunit.runner.json](https://xunit.net/docs/config-xunit-runner-json): every key of the runner configuration file (checked 2026-12-01)
- [The xunit repository](https://github.com/xunit/xunit): the source, the license, and the releases (checked 2026-12-01)
