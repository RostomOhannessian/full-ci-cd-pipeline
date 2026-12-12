---
title: "CQRS with decorators"
description: "Why the catalog separates commands from queries, wraps every handler in a fixed chain of decorators written as plain code, and refuses a request with a value instead of an exception, and what the tests prove about the order."
type: explanation
audience: [learners, contributors]
tools: [fluentvalidation]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# CQRS with decorators

Every request to the catalog needs the same chores around the real work: trace it, check its fields, check that the caller may do it, run a write in a transaction, and cache a read. If each handler does these chores itself, they are repeated and no two copies stay alike. If a framework discovers them by scanning, nobody can say in which order they run, and the order decides what the system leaks. This page explains how the catalog keeps the chores out of the handlers and keeps their order in one file that a reader can see.

## The idea

CQRS means command query responsibility segregation. A **command** asks for a change. A **query** asks for data and changes nothing. They get different handler interfaces, and so different dependencies: a query never needs a transaction, and a command never needs a read model.

A **decorator** implements the same interface as the handler, holds the next handler, and does one chore before or after it calls the next one. Because the interface is the same, the caller cannot tell how many decorators sit behind it.

| Term | Meaning here |
| --- | --- |
| Handler | The one class that runs a use case, behind `ICommandHandler<TCommand, TResult>` or `IQueryHandler<TQuery, TResult>` |
| Decorator | A wrapper for one chore: telemetry, validation, authorization, idempotency, transaction, or the query cache |
| Pipeline | The code that builds the chain in a fixed order, outermost first |
| Short circuit | A decorator that returns a result and never calls the next one |
| Result | `Result<T>`, which holds a value or a typed error. A refusal that a caller can cause is a value |

```mermaid
flowchart LR
  accTitle: The decorator chain of a catalog command
  accDescr: A command passes through the telemetry, validation, authorization, idempotency, and transaction decorators before the handler. Validation, authorization, and idempotency can stop the chain and return an error result.
  Endpoint[Endpoint] --> Telemetry[Telemetry]
  Telemetry --> Validation[Validation]
  Validation --> Authorization[Authorization]
  Authorization --> Idempotency[Idempotency<br/>only with a key]
  Idempotency --> Transaction[Transaction]
  Transaction --> Handler[Command handler]
  Validation -.->|ValidationFailed| Refusal[Error result]
  Authorization -.->|Forbidden| Refusal
  Idempotency -.->|replay, reuse, in progress| Refusal
```

A query has four decorators: telemetry, validation, authorization, and the query cache for a query that is marked as cacheable ([the application layer reference](../reference/application-layer.md#decorator-order) lists all six kinds).

## How this repository applies it

**One handler, one interface, no lookup.** An endpoint injects the handler interface for its own request, such as `ICommandHandler<UpdateProduct, ProductView>` ([`ProductEndpoints`](../../src/Catalog.Api/Endpoints/ProductEndpoints.cs)). There is no mediator and no dispatch by type lookup. The handlers are `internal sealed`, so the chain is the only way in ([`Handlers.cs`](../../src/Catalog.Application/Messaging/Handlers.cs), REQ-APP-001).

**The order is written once.** [`CommandPipeline.Compose` and `QueryPipeline.Compose`](../../src/Catalog.CrossCutting/Decorators/Pipelines.cs) are the only code that names the decorators. The composition root calls them once for each handler that a feature registers ([`ServiceCollectionFeatureRegistry`](../../src/Catalog.Api/Composition/ServiceCollectionFeatureRegistry.cs)). An architecture rule fails when one decorator names another, and its violating fixture is `ChainingDecorator` (`decorators-are-composed-only-by-pipelines`, REQ-APP-002).

**The order has a reason at every position** ([ADR-0032](../adr/0032-decorator-pipeline-and-application-results.md)).

- Telemetry is outermost, so a refusal, a replay, and a fault are all traced and counted.
- Validation needs no I/O, so a malformed request is refused before the pipeline spends a lookup on it.
- Authorization runs before any state is touched.
- Idempotency and the query cache come after authorization, so a caller cannot read a stored result that it may not see.
- The transaction is innermost, so the handler and the hooks of the decorators outside it share one transaction.

[`PipelineOrderTests`](../../tests/Catalog.Application.Tests/PipelineOrderTests.cs) run requests through the production chains over fakes that share one journal, and assert the order and every short circuit (REQ-APP-002 and REQ-APP-003).

**Decorators cooperate without knowing each other.** The idempotency record must be written in the same transaction as the effect, although the idempotency step sits outside the transaction step. The idempotency decorator registers a hook with the unit of work, and the transaction decorator runs the unit of work, which calls the hook inside the transaction just before the commit. The transaction decorator knows nothing about idempotency ([`IdempotencyCommandDecorator`](../../src/Catalog.CrossCutting/Decorators/IdempotencyCommandDecorator.cs), [`TransactionCommandDecorator`](../../src/Catalog.CrossCutting/Decorators/TransactionAndCacheDecorators.cs)). After a successful commit, the transaction decorator wakes the outbox on a best-effort basis ([Domain events and the outbox](domain-events-and-the-outbox.md)).

**A refusal is a value.** `Result<T>` holds a value or an `ApplicationError`, and one table, `ProblemMapping`, maps each error to an entry of [the error catalog](../reference/error-catalog.md). A test compares every row of the table with the catalog page, so a status code cannot change in one place only.

**The scope is checked twice.** The endpoint policy checks the token at the HTTP edge, and the authorization decorator checks the scope again together with the role, because the identity provider can grant a scope to a user who lacks the role ([OIDC and JWT validation](oidc-and-jwt-validation.md)).

## Why there is no mediator

Plan section 8.2 says it plainly: endpoints inject the specific handler interface, and there is no mediator and no runtime dispatch by type lookup. Three decisions back it.

- **Licensing.** MediatR 13 and later has commercial terms, and the repository bans it ([ADR-0004](../adr/0004-licensing-and-dependency-license-policy.md)).
- **Visible order.** ADR-0032 rejected Scrutor, which decorates by scanning, because the order would depend on registration side effects and its decoration needs `IServiceProvider` factories in CrossCutting, which the service-locator rule forbids.
- **No reflection in the pipeline.** The rule `pipeline-code-uses-no-reflection-or-activator` fails when pipeline code looks a method up by name, and its fixture is `ReflectiveDispatcher`.

## Trade-offs and what would break

- **Each new request needs a line in its feature extension method**, and the registry interface is one more abstraction between a feature and the container. ADR-0032 accepts both, because the Application must never see the container.
- **A handler that needs a value that the database makes**, such as the new row version, must call `IUnitOfWork.SaveChangesAsync` inside the transaction. The use-case tests cover it.
- **A decorator moved to the wrong place leaks.** If the cache sat before authorization, a cache hit would serve a caller that may not read it. `A_cache_hit_skips_the_handler_but_not_authorization` fails in that case, because it reads the journal and expects `authorization` before `cache:get`. If idempotency sat before authorization, a stored result could be replayed to a caller that may not run the command, and `A_command_that_the_caller_may_not_run_is_refused_before_idempotency_and_the_transaction` fails.
- **A failed wake-up must not fail a committed command.** `A_failing_wake_up_does_not_fail_a_command_that_committed` proves it, because the outbox processor delivers the messages anyway.
- **A refusal must not be kept.** `A_refusal_is_not_cached_so_the_next_query_asks_again` and `A_command_that_is_refused_releases_the_key_so_the_caller_can_try_again` prove that a refused query or command leaves nothing behind.

## Where to go next

- [The application layer](../reference/application-layer.md): the handler interfaces, the results, the permission table, and the ports.
- [ADR-0032](../adr/0032-decorator-pipeline-and-application-results.md): the decision, the order table, and the rejected options.
- [Clean Architecture boundaries](clean-architecture-boundaries.md): why the decorators live in CrossCutting and the ports in the Application.
- [Domain events and the outbox](domain-events-and-the-outbox.md): what the transaction decorator wakes.
- [Caching consistency](caching-consistency.md): what the query cache decorator relies on.
- [HTTP correctness](http-correctness.md): how an error result becomes a Problem Details answer.
