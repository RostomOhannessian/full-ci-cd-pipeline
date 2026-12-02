---
title: "Lab 4: Prove L1/L2 caching and cross-node invalidation"
description: "Run two nodes of the API over one database and one Valkey server, fill the cache from the second node, read from its memory while Valkey is stopped, and watch a change on the first node reach the second."
audience: [learners]
tools: [dev-command, docker-compose, fusioncache, valkey, sql-server, dotnet-sdk]
introduced: "phase-1"
prerequisites: ["A Dev Container, or Git, Docker, and the .NET SDK 10.0.401 (see the native setup guide)", "About 4 GB of memory and 2 CPUs for Docker", "Lab 3 done once, so you know the requests"]
estimated-time: "30 minutes"
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Lab 4: Prove L1/L2 caching and cross-node invalidation

The catalog cache has two levels: a memory cache in each node (L1) and a Valkey server that the nodes share (L2), with a backplane that tells the other nodes to drop an entry ([Caching consistency](../explanation/caching-consistency.md),
[the cache consistency model](../explanation/cache-consistency-model.md)). This lab starts two nodes of the API and proves each claim with a request or a command.

The commands start with `./dev`. On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run `dev.cmd`.

## Objectives

By the end you can:

- Run two nodes of the API over one SQL Server database and one Valkey server.
- Show that a read fills the shared cache, by counting the keys of Valkey.
- Show that a node serves a fresh entry from its memory when Valkey is stopped.
- Show that a change on one node reaches the other node, and say which mechanism carried it.

## Prerequisites and setup

Node A listens on 8080 and node B on 8090, with their probes on 8081 and 8091. Both read the same settings, so they share the cache environment `dev` and nothing else.

[!code-powershell[Set up the lab](scripts/lab-04.ps1#setup)]

```bash illustrative
./dev lab 4 setup
```

## Steps

```bash illustrative
./dev lab 4 run
```

### 1. Write on node A

[!code-powershell[Write on node A](scripts/lab-04.ps1#write)]

**You should see (checked 2026-12-01):** `201` and an `ETag`, and a line such as `# Keyspace db0:keys=4,expires=4,avg_ttl=595524`. The count is not zero, because the writes of earlier steps leave tag markers in the shared cache. Note the number: it is your baseline.

### 2. Read on node B

Predict: how many keys will the keyspace show after one read on node B?

[!code-powershell[Read on node B](scripts/lab-04.ps1#fill)]

**You should see (checked 2026-12-01):** `200` with the name `Before` and the same `ETag` as node A, and the key count one higher (`keys=5`). The read missed on node B, loaded the product from the database, and stored it in the memory of node B and in Valkey.
The lab counts keys with `INFO` as the application user, whose command list is short and has no command that scans or flushes keys ([the Valkey page](../reference/tools/valkey.md)).

### 3. Stop Valkey and read again

[!code-powershell[Read with Valkey stopped](scripts/lab-04.ps1#memory)]

**You should see (checked 2026-12-01):** `200` and the name `Before`. The entry is fresh in the memory of node B, so the read never needs Valkey. A read that needs the shared level while it is down degrades to the database, which `CacheOutageTests` prove.

### 4. Change the product on node A

[!code-powershell[Change on node A and watch node B](scripts/lab-04.ps1#invalidate)]

**You should see (checked 2026-12-01):** `200` with a new `ETag` from node A, and node B showing `After` with the same new `ETag` after a few milliseconds (17 ms in the recorded run). The commit on node A removed the entry by its tag, the removal went through the shared cache and the backplane, and node B dropped its memory entry.
If the message had been lost, the outbox would have repeated the removal ([ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md)), and node B would have been stale for at most the time to live of its memory entry.

## Break it

Predict first: you stop Valkey, then change the product on node A, then read on node B. Which name does node B show, and for how long?

1. Run `docker compose stop valkey` from the repository root.
2. Change the product on node A as in step 4. The commit succeeds, the removal is incomplete, and the outbox keeps the message.
3. Read on node B repeatedly, then run `docker compose start valkey` and read again.

**Diagnosis:** node B keeps serving its memory entry (`Before`) until the backplane or the outbox delivers the removal, or the entry expires. That bounded staleness is the price of a cache that survives an outage, and the metric `catalog.cache.invalidations` with the outcome `incomplete` counts it ([the observability reference](../reference/observability.md)).

## Cleanup

This stops both nodes, then stops the stack and deletes its data volume.

[!code-powershell[Clean up](scripts/lab-04.ps1#cleanup)]

```bash illustrative
./dev lab 4 cleanup
```

## Check your understanding

1. Which level answered the read in step 3, and why did it not need Valkey?
2. What carried the change from node A to node B in step 4?
3. Why can node B be stale in the break-it exercise, and what bounds the staleness?
4. Why does the lab count keys with `INFO` and not read them?

<details>
<summary>Answers</summary>

1. L1, the memory of node B. The entry was fresh, so the cache answered without a call to the shared level.
2. A removal by tag on node A, sent through Valkey (the marker of L2) and the backplane (a publish on the channel), which made node B drop its memory entry. The outbox is the fallback.
3. The removal could not be confirmed while Valkey was down, so node B never heard about it. The time to live of the memory entry and the repeat from the outbox bound it.
4. The application user has a short list of commands with `INFO` among them, and no command that scans or flushes keys, so the lab can count keys and cannot list or flush them ([ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md)).

</details>

## Further reading

- [The cache consistency model](../explanation/cache-consistency-model.md) for the promises and the measurements
- [FusionCache](../reference/tools/fusioncache.md) and [Valkey](../reference/tools/valkey.md)
- [ADR-0038](../adr/0038-catalog-cache-adapter-and-valkey-connection.md) and [ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md)
- `tests/Catalog.Api.Tests/RepresentativeFlowTests.cs`, which runs the same flow as one test over two hosts
