---
title: "Lab 2: Walk the boundaries: break an architecture rule and watch the tests fail"
description: "Run the architecture tests, give the contracts project a reference that it must never have, and read how the test names the rule and the reference."
audience: [learners]
tools: [dotnet-sdk, archunitnet, xunit-v3, dev-command]
introduced: "phase-1"
prerequisites: ["A Dev Container, or Git and the .NET SDK 10.0.401 (see the native setup guide)", "A clean working tree: the lab edits one project file and restores it"]
estimated-time: "20 minutes"
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Lab 2: Walk the boundaries: break an architecture rule and watch the tests fail

[Clean Architecture boundaries](../explanation/clean-architecture-boundaries.md) are only a promise until something fails when a boundary is crossed. In this lab you cross one on purpose and read the failure. The lab needs no stack: it uses
the .NET SDK and the tests in `tests/Catalog.Architecture.Tests`.

On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run `dev.cmd`.

## Objectives

By the end you can:

- Run the architecture tests and say which kinds of rule they hold (project references, type rules, package and license rules).
- Explain why the compiler accepts a reference that the architecture forbids.
- Read a failing architecture test and find the project and the reference that it names.
- Restore the working tree.

## Prerequisites and setup

Run the commands from the repository root, with no change to a tracked file. The setup restores the local tools and builds the architecture test project:

[!code-powershell[Set up the lab](scripts/lab-02.ps1#setup)]

```bash illustrative
./dev lab 2 setup
```

## Steps

### 1. Run the tests on the code as it is

[!code-powershell[Run the tests](scripts/lab-02.ps1#green)]

```bash illustrative
./dev lab 2 run
```

**You should see (checked 2026-12-01):** `exit code 0` and `Test run summary: Passed! | total: 151 | failed: 0 | succeeded: 151`. The count grows as rules arrive, so a larger number is fine. Open
`tests/Catalog.Architecture.Tests` and skim the file names: `ArchitectureRules.cs` holds the type rules, `ReferenceRulesTests.cs` the project references, `AssemblyReferenceTests.cs` the assemblies that a layer may name, and
`DependencyPolicyTests.cs` the packages and licenses.

### 2. Predict, then break a rule

`Catalog.Contracts` holds the shapes that cross the HTTP boundary, and the rule says that it depends on nothing and never exposes domain types. Predict: if you add a project reference from the contracts to the domain, does the build fail?

[!code-powershell[Break the rule](scripts/lab-02.ps1#break)]

**What happens:** nothing yet. A reference from one project to another is legal C#, and no type of the domain is used, so the compiler has no complaint. This is why the rule is a test and not a habit.

### 3. Run the tests again

[!code-powershell[Read the failure](scripts/lab-02.ps1#red)]

**You should see (checked 2026-12-01):** a nonzero exit code and one failed test, `ReferenceRulesTests.Every_production_project_follows_the_layer_reference_policy`, whose message holds `Catalog.Contracts must not reference Catalog.Domain`.
The test reads the project files, so it names the project and the reference and not a line of code. Every other test still passes, which shows how narrow each rule is.

## Break it

The lab above is the break. Try one more with the same pattern and no script: in `src/Catalog.Domain/Catalog.Domain.csproj`, add a `PackageReference` to any package, run `dotnet restore` without the `CI` variable, and run the tests. Predict which test fails
before you look: the domain may reference the base class library only (`AssemblyReferenceTests`, and `DependencyPolicyTests` for the license side). Undo the change with `git checkout -- src/Catalog.Domain`.

## Cleanup

The cleanup restores the project file and its lock file from Git:

[!code-powershell[Clean up](scripts/lab-02.ps1#cleanup)]

```bash illustrative
./dev lab 2 cleanup
```

Run `git status` to confirm that no tracked file has a change.

## Check your understanding

1. Why did the build succeed when the contracts referenced the domain?
2. Which test failed, and what does its message name?
3. The type rules need built assemblies, and the reference rules read project files. What does each approach catch that the other would miss?
4. Why does the repository keep fixtures that must fail, next to the rules that must pass?

<details>
<summary>Answers</summary>

1. A project reference is valid C#. The rule is about design, so only a test can enforce it.
2. `Every_production_project_follows_the_layer_reference_policy`, and its message names the project (`Catalog.Contracts`) and the reference that it must not have (`Catalog.Domain`).
3. A project-file rule sees a reference that no code uses yet, so it fails before the first misuse. A type rule sees a dependency that arrives through a package or a type that no project file shows.
4. A rule that never fails proves nothing. The fixtures in `tests/Catalog.Architecture.Tests/Fixtures` break each rule once, so a rule that stops matching is noticed ([ADR-0018](../adr/0018-test-stack-and-quality-gates.md) names the approach, and `ArchitectureRulesTests` holds the check).

</details>

## Further reading

- [Clean Architecture boundaries](../explanation/clean-architecture-boundaries.md) for why the layers point inward
- [TngTech.ArchUnitNET](../reference/tools/archunitnet.md), the library behind the type rules
- [The application layer reference](../reference/application-layer.md) for what each layer may name
- [Lab 8](flag-a-destructive-migration.md), which applies the same idea to a change that a pull request makes
