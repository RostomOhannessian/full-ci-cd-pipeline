---
title: "Domain events and the outbox"
description: "Why the catalog writes each domain event to a table in the same transaction as the change, delivers it afterward at least once with idempotent handlers, and what each failure leaves behind, with the tests that prove it."
type: explanation
audience: [learners, contributors]
tools: [efcore, sql-server]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Domain events and the outbox

When a product's price changes, other things must follow: a cache entry must go, and later a client may need a notification. The database and those other systems cannot share one transaction. If the code commits first and then calls the other system, a crash between the two loses the follow-up. If it calls first and then commits, a failed commit leaves a follow-up for a change that never happened. This is the dual-write problem. The transactional outbox solves it with one rule: write the fact that something happened in the same transaction as the change, and let a separate process deliver it from the table.

## The idea

A **domain event** is a fact that the model recorded about itself, such as `ProductPriceChanged`. The aggregate keeps events in memory while it handles a command. The **outbox** is a table. When the changes are saved, each event becomes a row in that table inside the same transaction, so the change and its events commit together or not at all. A **processor** then reads the rows and gives them to **handlers**.

| Term | Meaning here |
| --- | --- |
| Domain event | A sealed record such as `ProductCreated`, with `EventType`, `SchemaVersion`, and `OccurredAt` ([the domain model](../reference/domain-model.md#events)) |
| Outbox row | One row of `catalog.OutboxMessages`, with a JSON payload, a status, a lease, and an attempt count |
| Lease | The right to deliver a row for a limited time. When it ends, the row is due again |
| Receipt | A row `(MessageId, Handler)` that proves a handler took a message |
| Dead letter | The state of a message that failed too often. It needs a person |
| At least once | A message is delivered one or more times, so a handler must give the same result when it runs twice |

```mermaid
sequenceDiagram
    accTitle: A domain event travels through the outbox
    accDescr: The use case changes the Product aggregate, which records an event. The unit of work saves, and the OutboxInterceptor writes one outbox row in the same SQL Server transaction. After the commit, the OutboxDispatcher gives the message to the cache subscriber in process. The OutboxProcessor later leases the same row, delivers it again, and writes a receipt.
    participant U as Use case
    participant P as Product
    participant I as OutboxInterceptor
    participant D as SQL Server
    participant S as OutboxDispatcher
    participant H as Handler
    participant R as OutboxProcessor
    U->>P: Update
    P-->>P: Record ProductPriceChanged
    U->>I: SaveChanges
    I->>D: Write the product and the outbox row in one transaction
    S->>H: Deliver in process, best effort
    R->>D: Lease the due row
    R->>H: Deliver again
    R->>D: Write the receipt, mark the row done
```

## How this repository applies it

**The model records, and knows nothing else.** `AggregateRoot<TId>` keeps the events in a list, and the persistence layer clears them after it saves ([`AggregateRoot.cs`](../../src/Catalog.Domain/Common/AggregateRoot.cs)). An update that changes several parts records one event for each part. A test holds a golden list of the properties of each of the eight events, because a stored event is a contract with rows that already exist ([`DomainEventTests`](../../tests/Catalog.Domain.Tests/DomainEventTests.cs), REQ-DOM-004).

**The interceptor writes the rows in the same transaction.** [`OutboxInterceptor`](../../src/Catalog.Infrastructure/Outbox/OutboxInterceptor.cs) is an EF Core `SaveChangesInterceptor`. [`OutboxInterceptorTests`](../../tests/Catalog.Infrastructure.Tests/OutboxInterceptorTests.cs) prove that a commit writes the aggregate and one pending row for each event together, and that a rollback leaves no row and no aggregate (REQ-DATA-002). The payload is JSON that a function writes by hand, so renaming a property of the Domain never changes a stored message, and [`OutboxPayloadTests`](../../tests/Catalog.Infrastructure.Tests/OutboxPayloadTests.cs) hold the text of each of the eight shapes ([ADR-0035](../adr/0035-outbox-processor-design.md)).

**The processor delivers at least once.** [`OutboxProcessor`](../../src/Catalog.Infrastructure/Outbox/OutboxProcessor.cs) leases a batch with one statement that takes due rows with `UPDLOCK, READPAST, ROWLOCK`, so two processors take different rows and neither waits. Four decisions keep a crash from losing or duplicating work.

- **An attempt is counted at the lease, not at the failure.** A host that dies inside a handler never writes a failure, so counting at the lease is the only way for a message that kills its host to reach the dead-letter state.
- **A fence protects the host that took over.** Finishing a row requires the lease identifier, so a slow host whose lease ended changes nothing (`A_processor_whose_lease_ended_cannot_finish_the_message_that_another_processor_now_holds`).
- **A receipt follows each handler**, and a retry runs only the handlers that have none (`A_retry_skips_the_handlers_that_already_took_the_message`).
- **Retries back off, and then stop.** A failure schedules the next attempt with an exponential backoff and jitter, and after 8 attempts the message becomes `DeadLetter`, with a metric and an error log ([persistence reference](../reference/persistence.md#the-outbox)).

**The immediate delivery is a speed-up, not the guarantee.** After a commit, [`OutboxDispatcher`](../../src/Catalog.Infrastructure/Outbox/OutboxDispatcher.cs) gives each message to every handler in process and then wakes the processor. A handler that fails never fails the use case. It writes no receipt, so the processor delivers the same message again, and under normal operation a handler runs at least twice ([`OutboxImmediateDispatchTests`](../../tests/Catalog.Infrastructure.Tests/OutboxImmediateDispatchTests.cs), [ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md)). The one handler that exists today removes cache entries, which is idempotent by nature ([Caching consistency](caching-consistency.md)).

## Trade-offs and what would break

- **At-least-once delivery moves the work into the handlers.** A receipt is not exactly-once. `A_stop_after_delivery_and_before_the_done_mark_delivers_the_message_again_after_the_lease_ends` shows a handler that ran, and ran again after the lease ended, which is why every `IOutboxMessageHandler` must be idempotent.
- **Order is guaranteed only within one message.** Across a retry or a batch boundary, two messages can arrive in either order, so a handler that needs an order must carry the information in the message (ADR-0035).
- **A dead host delays its messages.** The row waits until the lease ends, 2 minutes by default (ADR-0035), and the lease must stay longer than the slowest handler.
- **The table needs care.** Finished messages older than 7 days are deleted, and a dead-letter message is never deleted ([persistence reference](../reference/persistence.md#the-outbox)).
- **The shape of an event is a contract.** If a property is added, renamed, or removed, the golden list and the payload snapshots fail, and the fix is to raise `SchemaVersion` and write the upgrade for the old rows.
- **Failures are states, so they are testable without sleeping.** A fake clock ends each lease and each backoff in [`OutboxProcessorTests`](../../tests/Catalog.Infrastructure.Tests/OutboxProcessorTests.cs) (REQ-DATA-003), as [Testing pyramid and determinism](testing-pyramid-and-determinism.md) explains.

The alternatives were weaker for these failures ([ADR-0012](../adr/0012-domain-events-outbox-vs-direct-orchestration.md)). Direct orchestration inside the handler loses the follow-up on a crash after the commit. A mediator that dispatches before the commit runs work for a transaction that may roll back, and it would lean toward a package with commercial terms. Events dispatched after the commit without an outbox are lost when the process dies before dispatch and leave no record to inspect. A broker would add an operational footprint that Phase 1 does not need.

## Where to go next

- [Persistence](../reference/persistence.md): the tables, the lease, the receipts, and the settings of the processor.
- [ADR-0012](../adr/0012-domain-events-outbox-vs-direct-orchestration.md), [ADR-0035](../adr/0035-outbox-processor-design.md), and [ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md): the decisions and the rejected options.
- [Caching consistency](caching-consistency.md): the first handler of the outbox and why the repeat matters.
- [Aggregates and invariants](aggregates-and-invariants.md): where the events are recorded.
- [CQRS with decorators](cqrs-with-decorators.md): the transaction decorator that calls the dispatcher.
