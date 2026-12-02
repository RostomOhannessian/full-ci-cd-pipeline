---
title: "Caching consistency"
description: "Why a cache can hold old data, how removal, tags, a backplane, and an outbox each close one gap, what each choice costs, and how the ideas prepare you for the exact promises of the cache consistency model."
type: explanation
audience: [learners, contributors]
tools: [fusioncache, valkey]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Caching consistency

A cache is a copy, and a copy can be older than the original. A catalog that answers `GetProduct` from memory is faster than one that asks the database every time, and for a short moment after a write it can answer with the old price. The useful question is not whether a cache is ever stale. It is for how long, who sees it, and what happens when a part fails. This page explains the ideas behind the answers of the catalog. [The cache consistency model](cache-consistency-model.md) states the exact promises, the limits, and the measurements, so read this page first and that one second.

## The idea

A copy goes stale for three different reasons, and each needs a different remedy.

| Source of staleness | Example | Remedy |
| --- | --- | --- |
| Time | The row changed after the copy was made | Remove or replace the copy when the row changes, and let every copy expire |
| Distribution | Node A removed its copy, and node B still holds one in memory | Tell the other nodes, and bound how long a node can miss the message |
| A race | A reader loaded the old row before the commit and stored it after the removal | Remove a second time, after the reader had its chance |

The vocabulary comes from the stack ([ADR-0016](../adr/0016-cache-implementation-fusioncache.md)).

| Term | Meaning |
| --- | --- |
| L1 and L2 | The memory of one API node, and Valkey, which every node shares |
| Backplane | A publish and subscribe channel in Valkey that tells the other nodes to drop an entry |
| Time to live | How long an entry may live before it is dropped whatever happens |
| Tag | A label on an entry, so one removal can reach many entries, such as every list |
| Logical removal | A marker with the current time for a tag. An entry that is older than the marker is dropped when it is read |

Each way to keep a cache fresh trades something away.

| Strategy | What it gives | What it costs | Place in the catalog |
| --- | --- | --- | --- |
| Expire only | The simplest design | Staleness up to the time to live, for every write | The last line of defense |
| Update on write | No miss after a write | The write path must know every cached shape and every list that the data belongs to, and a mistake puts wrong data in the cache | Rejected ([ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md)) |
| Remove on write | A mistake leaves an empty slot, never wrong data | The next read is a miss | Used, with tags |
| Tell the other nodes | Fast convergence | A message can be lost | Used, through the backplane |
| Repeat from a durable record | A lost message is finished | A handler runs more than once | Used, through the outbox |

```mermaid
flowchart LR
  accTitle: The layers that bound the staleness of the catalog cache
  accDescr: After a commit, the writing node removes the tags through CacheInvalidationSubscriber and reads its own writes. The backplane tells the other nodes. If a message is lost, the OutboxProcessor repeats the removal. The memory time to live is the last bound.
  Commit[Commit with an outbox row] --> Writer[Writing node<br/>CacheInvalidationSubscriber removes the tags]
  Writer --> Backplane[Backplane<br/>other nodes drop their entry]
  Writer --> Outbox[OutboxProcessor<br/>repeats the removal]
  Backplane -.->|message lost| TTL[Memory time to live<br/>last bound]
  Outbox -.->|node never got the message| TTL
```

## How this repository applies it

**The application sees a port.** The Application layer knows `ICatalogCache` and nothing else. The FusionCache adapter is in CrossCutting, and the connection to Valkey is in Infrastructure, and three architecture rules keep it so ([ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md), [Clean Architecture boundaries](clean-architecture-boundaries.md)). The choice of FusionCache rests on a gap that the research record found in HybridCache: it has no built-in invalidation of the memory of other nodes in .NET 10 (checked 2026-10-04, [ADR-0016](../adr/0016-cache-implementation-fusioncache.md)).

**A query marks itself cacheable.** `GetProduct` and `ListProducts` implement `ICachedQuery`, and `QueryCacheDecorator` serves them from the cache after authorization ([CQRS with decorators](cqrs-with-decorators.md)). Only a success is kept, so a `not-found` never outlives the change that fixes it (`A_refusal_is_not_cached_so_the_next_query_asks_again`).

**One table decides what a write makes stale.** [`CacheInvalidationPolicy`](../../src/Catalog.Application/Caching/CacheInvalidationPolicy.cs) maps each event to its tags, and [`CacheTags`](../../src/Catalog.Application/Caching/CacheTags.cs) builds the tags for the policy and for the queries, so a reader and a writer cannot disagree about a name. A test fails when the Domain gets an event that the policy does not know, and a message with an unknown event goes to the dead-letter state instead of leaving a stale entry unnoticed (`An_event_that_the_policy_does_not_know_and_a_payload_that_is_not_in_its_shape_dead_letter_instead_of_leaving_a_stale_entry_unnoticed`).

**Two paths call the same code.** Right after the commit, the dispatcher gives each message to the subscriber in process, and the request waits, so the writing node reads its own writes. The outbox processor then delivers the same message again, which closes the race of the reader that stored an old row after the first removal ([Domain events and the outbox](domain-events-and-the-outbox.md)). Because both paths call one subscriber, a test of the fallback tests the fast path too (ADR-0039).

**The outbox is the answer to a lost message.** If the writing node dies after the commit, or Valkey is down when the removal runs, the message is still in the table. [`CacheInvalidationConvergenceTests`](../../tests/Catalog.Infrastructure.Tests/CacheInvalidationConvergenceTests.cs) run two replicas over one SQL Server and one Valkey and show three cases: the immediate removal never happens and another host finishes it, a removal that Valkey could not confirm is retried until the server returns, and a message that was already handled is not handled twice because the receipt says so (REQ-CACHE-002).

**A failing cache does not fail a read.** When Valkey stops, a circuit breaker skips the shared cache, reads run on memory and the loader, and a gauge says so. [`CacheOutageTests`](../../tests/Catalog.Infrastructure.Tests/CacheOutageTests.cs) prove that no read throws and that the node recovers by itself (REQ-CACHE-003). Readiness stays green, because a degraded cache is slower and not broken ([ADR-0040](../adr/0040-http-api-composition-and-token-validation.md)).

## Trade-offs and what would break

- **Staleness is bounded, not zero.** [`CacheAcrossNodesTests`](../../tests/Catalog.Infrastructure.Tests/CacheAcrossNodesTests.cs) show both sides: a removal on one node drops the entry in memory on the other through the backplane, and a node that the backplane does not reach keeps serving its memory after a removal. A design that cannot accept the second case must not read the cache.
- **Waiting for the removal costs request time.** The response waits for the call to Valkey. That is the price of reading your own writes, and a timeout and a breaker bound it.
- **A removal that cannot be confirmed must say so.** The adapter throws `CacheInvalidationIncompleteException` when the shared cache or the backplane did not confirm, so the outbox retries. A removal that never reported failure would leave the retry to luck ([ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md)).
- **The repeat has a blind spot.** The outbox cannot reach a node that was disconnected from the backplane when the message was published and still holds the entry in memory. Only the time to live ends it, and that is why the time to live is the last bound and not an afterthought.
- **The clocks matter.** FusionCache compares the time of an entry with the time of the marker, and each is the wall clock of the node that wrote it, so nodes with different clocks reload sooner or later by the difference (ADR-0039, checked 2026-11-03).
- **Every handler runs at least twice.** That is what makes the second removal possible, and it forces handlers to be idempotent ([ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md)).
- **No distributed lock.** A stampede across nodes is bounded and documented, because a lock across nodes would add a failure mode (plan section 8.5).

## Where to go next

- [The cache consistency model](cache-consistency-model.md): the promises, the table of failures with their bounds, and the metrics that show each one.
- [Caching](../reference/caching.md): the settings, the keys, the tags, and the metrics.
- [Domain events and the outbox](domain-events-and-the-outbox.md): the mechanism behind the fallback.
- [Observability signals](observability-signals.md): how the gauges and counters of the cache reach a dashboard and an alert.
- [ADR-0016](../adr/0016-cache-implementation-fusioncache.md), [ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md), and [ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md): the decisions.
