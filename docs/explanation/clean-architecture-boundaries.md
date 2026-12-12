---
title: "Clean Architecture boundaries"
description: "Why the catalog is split into six projects whose references point inward, what each layer may know, and how reference rules, type rules, and fixtures that must fail keep the boundaries true."
type: explanation
audience: [learners, contributors]
tools: [archunitnet]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Clean Architecture boundaries

A rule that lives only in a code review erodes. Someone adds a database call to a domain class because it is the quickest fix, the next person copies it, and a year later no business rule can be tested without a database. Clean Architecture answers with one rule about direction: source code dependencies point inward, toward the business rules, and the business rules know nothing about the outside. This repository goes one step further and turns the rule into tests, so a change that crosses a boundary fails the build instead of a review. The layout is section 8.1 of [the implementation plan](../plans/implementation-plan.md).

## The idea

Picture rings. The business rules sit in the middle. Each ring around them may use the ring inside it and never the one outside.

| Term | Meaning here |
| --- | --- |
| Layer | One project in `src`. Its project file says which other projects it may reference |
| Dependency rule | A project references only the projects that are the same or more inner |
| Port | An interface that an inner layer defines because it needs something from the outside, such as a repository or a cache |
| Adapter | A class in an outer layer that implements a port with a real technology, such as EF Core or FusionCache |
| Composition root | The one place that builds the object graph and chooses the adapters. Here it is `Catalog.Api` |

The inner layer owns the interface and the outer layer owns the technology, so the direction of the source dependency is the opposite of the direction of the call at run time. A command handler calls `IUnitOfWork`, which the Application defines, and `EfUnitOfWork` in Infrastructure runs the transaction ([the application layer reference](../reference/application-layer.md#ports)).

```mermaid
flowchart LR
  accTitle: Project references of the catalog layers
  accDescr: Catalog.Api references Application, Infrastructure, CrossCutting, and Contracts. Infrastructure and CrossCutting reference Application. Application references Domain. Domain and Contracts reference nothing.
  Api[Catalog.Api<br/>composition root] --> Application[Catalog.Application]
  Api --> Infrastructure[Catalog.Infrastructure]
  Api --> CrossCutting[Catalog.CrossCutting]
  Api --> Contracts[Catalog.Contracts]
  Infrastructure --> Application
  CrossCutting --> Application
  Application --> Domain[Catalog.Domain]
```

## How this repository applies it

The six projects are in `src` and listed in [`ProductCatalog.slnx`](../../ProductCatalog.slnx), and each project file states its own rule in a comment.

| Project | References | Holds |
| --- | --- | --- |
| [`Catalog.Domain`](../../src/Catalog.Domain/Catalog.Domain.csproj) | Nothing, and no package | The aggregates, the value objects, and the events ([the domain model](../reference/domain-model.md)) |
| [`Catalog.Application`](../../src/Catalog.Application/Catalog.Application.csproj) | `Domain` | The use cases, the results, and the ports |
| [`Catalog.Contracts`](../../src/Catalog.Contracts/Catalog.Contracts.csproj) | Nothing | The transport records of the API, never a domain type |
| [`Catalog.Infrastructure`](../../src/Catalog.Infrastructure/Catalog.Infrastructure.csproj) | `Application` | EF Core on SQL Server, the outbox, the idempotency store, and the connection to Valkey |
| [`Catalog.CrossCutting`](../../src/Catalog.CrossCutting/Catalog.CrossCutting.csproj) | `Application` | The decorators, the validators, the telemetry adapter, and the FusionCache adapter |
| [`Catalog.Api`](../../src/Catalog.Api/Catalog.Api.csproj) | The four projects above | The endpoints, the security, the middleware, and the registration of every adapter |

Infrastructure and CrossCutting do not reference each other. `Catalog.Client` and `Catalog.SyntheticShopper` are planned for Phase 4 (WP4.1 and WP4.2), and `ReferencePolicy` already says that the client references no server project. The cache is the example of the split: Infrastructure builds the connection to Valkey, CrossCutting builds the FusionCache adapter over the abstract `IDistributedCache` that Infrastructure registers, and the composition root joins them ([ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md)).

Three kinds of test enforce this, all in `tests/Catalog.Architecture.Tests` ([`ArchitectureRules.cs`](../../tests/Catalog.Architecture.Tests/ArchitectureRules.cs) holds the type rules).

- **Project and package references.** [`ReferencePolicy`](../../tests/Catalog.Architecture.Tests/ReferencePolicy.cs) is the table above as data, with one more rule for packages: the Application may not use an infrastructure package, and only the composition root may use the SDK of OpenTelemetry. The test reads the project files, because the compiler drops a project reference that no code uses, so an empty layer would otherwise pass without proof ([`ReferenceRulesTests`](../../tests/Catalog.Architecture.Tests/ReferenceRulesTests.cs), REQ-ARC-001).
- **Type rules.** [`ArchitectureRules`](../../tests/Catalog.Architecture.Tests/ArchitectureRules.cs) uses [ArchUnitNET](../reference/tools/archunitnet.md) to read the built assemblies and check what types depend on. They keep the Domain on the base class library, keep Infrastructure and CrossCutting from naming each other or the Api, and keep an `IServiceProvider` out of every project but the composition root (REQ-ARC-002). They also keep the application ports small (REQ-ARC-003), keep endpoints dependent on contracts and handler interfaces only (REQ-ARC-004), and keep handlers `internal sealed` and static state immutable (REQ-ARC-005).
- **Assembly metadata.** [`AssemblyReferenceTests`](../../tests/Catalog.Architecture.Tests/AssemblyReferenceTests.cs) reads the references of the built Domain and Contracts assemblies and accepts only assemblies that ship in the .NET runtime directory. A type rule that matches the namespace `System` cannot tell the base class library from a package that declares types in that namespace.

The Api has a rule of its own. Outside its `Composition` namespace it may not name an Infrastructure or CrossCutting type, so the middleware, the security, and the endpoints work through ports and contracts, and the registration stays in one place (`api-names-infrastructure-and-cross-cutting-only-in-its-composition-namespace`, [ADR-0040](../adr/0040-http-api-composition-and-token-validation.md)). The manual review of the composition root found no business rule in the Api ([the review](../testing/evidence/2026-11-04-composition-root-review.md)).

## Trade-offs and what would break

Every rule is proved from both sides. [`ArchitectureRulesTests`](../../tests/Catalog.Architecture.Tests/ArchitectureRulesTests.cs) runs each rule against conforming fixtures, where it must match at least one type, and against violating fixtures, where it must fail and name the type: `LeakyProduct` for a Domain type that reaches into Infrastructure, `ApiAwareStore` for an Infrastructure type that names the Api, and `ReflectiveDispatcher` for a pipeline that finds handlers by reflection. A rule that has never failed is not known to work, which is why the violating fixtures are tests and not examples.

The reference table has the same proof. `The_policy_rejects_a_project_that_breaks_a_layer_rule` feeds `ReferencePolicy` sixteen cases, such as a Domain that references the Application, an Application that uses `Microsoft.EntityFrameworkCore.SqlServer`, and Contracts that reference the Domain.

The costs are real.

- **More types and more mapping.** A request, a view, a contract record, and a stored row are different types, and code maps between them. The gain is that a contract record never holds a domain type (`contracts-depend-on-the-bcl-only`) and the Domain carries no persistence attribute.
- **One more abstraction at the seams.** The Application cannot see the container, so it defines `IFeatureRegistry` and the composition root implements it ([ADR-0032](../adr/0032-decorator-pipeline-and-application-results.md)).
- **Tools disagree with intent.** ArchUnitNET reports a `const` field as writable, so the static-state rule skips literal fields, and the tests must exclude the production assemblies from instrumentation because a coverage tool adds a tracker type that every layer rule would judge ([ADR-0029](../adr/0029-domain-model-and-mutation-baseline.md)). `AssemblyReferenceTests` fails when an assembly holds a type outside its own namespace.
- **A change to the table is a design decision.** `ReferencePolicy` says so, and ADR-0032 keeps the table as it is.

## Where to go next

- [Aggregates and invariants](aggregates-and-invariants.md): what the innermost layer protects.
- [CQRS with decorators](cqrs-with-decorators.md): how the Application and CrossCutting layers share one request.
- [Domain events and the outbox](domain-events-and-the-outbox.md): how a domain event crosses to the outer layers through a port.
- [The application layer](../reference/application-layer.md) and [the domain model](../reference/domain-model.md): the reference pages.
- [ADR-0029](../adr/0029-domain-model-and-mutation-baseline.md), [ADR-0032](../adr/0032-decorator-pipeline-and-application-results.md), [ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md), and [ADR-0040](../adr/0040-http-api-composition-and-token-validation.md): the decisions behind the layout.
