---
title: "ArchUnitNET"
description: "The architecture test library that turns the layer rules of Clean Architecture into executable tests, each proven by a fixture that breaks it."
audience: [learners, contributors]
tier: B
tools: [archunitnet, xunit-v3, microsoft-testing-platform]
introduced: "phase-1"
prerequisites: [".NET SDK 10.0.401, which global.json pins", "A clone of the repository"]
estimated-time: "20 minutes"
last-verified: 2026-12-01
verified-against: { archunitnet: "0.13.4" }
owner: "@RostomOhannessian"
---

# ArchUnitNET

## Overview

A layer boundary that lives only in a diagram drifts. ArchUnitNET reads compiled assemblies into a model of types, members, and dependencies, and checks rules that you write in C# against that model, so a boundary that someone crosses fails a test.
The repository references the package `TngTech.ArchUnitNET.xUnitV3`, which adds helpers for xUnit v3, and the rules use the core API.

| Concept | What it is | Where it lives here |
| --- | --- | --- |
| Architecture | The model that `ArchLoader` builds from assemblies. The tests read the production assemblies from disk and never load them | [ArchitectureRulesTests.cs](../../../tests/Catalog.Architecture.Tests/ArchitectureRulesTests.cs) |
| Layer set | A named set of types, such as "Domain" or "Api endpoints" | [LayerSet.cs](../../../tests/Catalog.Architecture.Tests/LayerSet.cs) |
| Rule | A sentence such as `Types().That().Are(layers.Domain).Should()...`, evaluated against the model | [ArchitectureRules.cs](../../../tests/Catalog.Architecture.Tests/ArchitectureRules.cs), which holds 20 rules (checked 2026-12-01) |
| Strict and lenient | A strict rule fails when it matches no type, and a lenient rule passes on an empty set | `Finish` in `ArchitectureRules.cs` |
| Fixture | Conforming and violating sample types that show that each rule can pass and can fail | [Clean.cs](../../../tests/Catalog.Architecture.Tests/Fixtures/Clean.cs) and [Violations.cs](../../../tests/Catalog.Architecture.Tests/Fixtures/Violations.cs) |

The rules come from plan section 8.1: the layer dependencies (the Domain depends on the base class library only, and so on), no service locator, small ports, internal and sealed handlers, decorators composed only by pipelines, no mutable static state,
and where the cache libraries may appear. The rules about project and package references read the project files and not the assemblies, so they live in [ReferencePolicy.cs](../../../tests/Catalog.Architecture.Tests/ReferencePolicy.cs).
CI runs both in the `Build and test` job of [ci.yml](../../../.github/workflows/ci.yml).

## Decision rationale

[ADR-0018](../../adr/0018-test-stack-and-quality-gates.md) chose this package for the architecture rules. Its verification record found it active and NetArchTest dormant (checked 2026-10-04).

| Criterion | What was found |
| --- | --- |
| License | Apache-2.0 (checked 2026-12-01 on the [repository](https://github.com/TNG/ArchUnitNET)) |
| Maintenance | A 0.x release, pinned at 0.13.4 in [Directory.Packages.props](../../../Directory.Packages.props). Dependabot updates the `TngTech.*` packages together with the rest of the test stack ([dependabot.yml](../../../.github/dependabot.yml)) |
| Cost | A package reference in one test project. The tests read assemblies from disk, so no production code runs |
| Trade-off | Four behaviors of 0.13.4 shape how the rules are written (WP1.1), and they are listed below |

- A condition that follows `Or()` starts a new rule instead of widening the predicate, so `AnyOf` in `ArchitectureRules.cs` builds the set of two layers as one set of types.
- Types outside the loaded assemblies, such as the base class library, are never in a set, so the "only depend on" rules match the namespace of the dependency (see `MayDependOn` in `LayerSet.cs`).
- Results are cached by rule description, and two negative controls passed in Release and failed in Debug until the tests switched the cache off with `WithoutRuleEvaluationCache()`.
- A rule that matches no type fails unless it uses `WithoutRequiringPositiveResults()`. Each rule therefore runs strictly against the clean fixtures and leniently against production layers that may be empty.

## Setup tutorial

**Prerequisites:** the .NET SDK that `global.json` pins. The restore fetches the package, so there is nothing to install. The commands run from the repository root.

1. Run the rules. Each rule runs three times: against production code, against the clean fixtures, and against the violating fixtures. `dev test architecture` runs the whole project instead of one class.

   ```bash illustrative
   dotnet test --project tests/Catalog.Architecture.Tests --configuration Release --filter-class "*ArchitectureRulesTests"
   ```

   Expected output, without the `duration` line (checked 2026-12-01 on Linux, with 20 rules):

   ```text
   Test run summary: Passed!
     total: 50
     failed: 0
     succeeded: 50
     skipped: 0
   ```

2. Read one rule and the type that breaks it. The rule `handlers-are-internal-and-sealed` is in `ArchitectureRules.cs`, and `CreateProductHandler` in `Violations.cs` is a public class that is not sealed. The test `A_rule_fails_and_names_the_type_that_breaks_it` passes only when the rule fails and names that type.

3. Make a production rule fail. In `ArchitectureRules.cs`, change `MaxPortMembers` from 5 to 1, and run the test of that rule.

   ```bash illustrative
   dotnet test --project tests/Catalog.Architecture.Tests --configuration Release --filter-method "*Production_ports_are_segregated"
   ```

   Expected output, with exit code 2. The message names the rule, the type, and what is wrong, and it lists every port that has more than one operation, in no fixed order:

   ```text
   failed Catalog.Architecture.Tests.ArchitectureRulesTests.Production_ports_are_segregated
     application-ports-are-segregated: Catalog.Application.Persistence.IUnitOfWork declares more than 1 members
     application-ports-are-segregated: Catalog.Application.Caching.ICatalogCache declares more than 1 members
   ```

**Cleanup:** undo the edit of step 3. Nothing else is left behind.

## Further research

- [ArchUnitNET user guide](https://archunitnet.readthedocs.io/en/stable/guide/): loading an architecture and writing rules (checked 2026-12-01)
- [The ArchUnitNET repository](https://github.com/TNG/ArchUnitNET): the source, the license, and the releases (checked 2026-12-01)
- [TngTech.ArchUnitNET.xUnitV3 on NuGet](https://www.nuget.org/packages/TngTech.ArchUnitNET.xUnitV3): the package that the repository references (checked 2026-12-01)
