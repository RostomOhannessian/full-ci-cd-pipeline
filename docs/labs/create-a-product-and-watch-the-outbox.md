---
title: "Lab 3: Create a product through CQRS and watch the outbox deliver"
description: "Create a category and a product through the command path, read the outbox rows that the commit wrote, watch them reach Done, and stop Valkey to see the outbox keep a message until the cache can be told."
audience: [learners]
tools: [dev-command, docker-compose, efcore, sql-server, valkey, keycloak, dotnet-sdk]
introduced: "phase-1"
prerequisites: ["A Dev Container, or Git, Docker, and the .NET SDK 10.0.401 (see the native setup guide)", "About 4 GB of memory and 2 CPUs for Docker", "Lab 1 done once, so the images are pulled"]
estimated-time: "30 minutes"
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Lab 3: Create a product through CQRS and watch the outbox deliver

A write to the catalog goes through a command handler wrapped in decorators, commits the product and its domain events in one transaction, and leaves the delivery of the events to the outbox
([CQRS with decorators](../explanation/cqrs-with-decorators.md), [Domain events and the outbox](../explanation/domain-events-and-the-outbox.md)). This lab sends the requests that a client sends and reads the outbox table that the commit wrote.

The commands start with `./dev`. On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run `dev.cmd`.

## Objectives

By the end you can:

- Create a category and a product with the HTTP requests of the contract, with an `Idempotency-Key`.
- Find the outbox rows that one commit wrote, and read their status and attempts.
- Explain why the rows are already `Done` when you look, and what the outbox does when a handler cannot finish.
- Show that a rejected command writes no event.

## Prerequisites and setup

The setup starts the stack, applies the migrations that ship with the EF Core tool (the application never migrates, [ADR-0033](../adr/0033-ef-core-mapping-read-model-and-migrations.md)), and starts the API in the background. It builds the API, so the first run takes a few minutes.

[!code-powershell[Set up the lab](scripts/lab-03.ps1#setup)]

```bash illustrative
./dev lab 3 setup
```

**You should see:** `The stack is healthy`, `Done.` from the migrations, and `The API answers on 127.0.0.1:8080, and its probes on 127.0.0.1:8081.`

## Steps

```bash illustrative
./dev lab 3 run
```

### 1. Get a token and create the product

[!code-powershell[Get a token](scripts/lab-03.ps1#token)]

[!code-powershell[Create a category and a product](scripts/lab-03.ps1#create)]

**You should see (checked 2026-12-01):** `201` for both requests, the `Location` of the product, and an `ETag` such as `"AAAAAAAAB9I"`. The create needs the `catalog.write` scope and the role `catalog-editor` or above
([OIDC and JWT validation](../explanation/oidc-and-jwt-validation.md)), and the client `smoke-tests` has the admin role.

### 2. Read the outbox

[!code-powershell[Read the outbox](scripts/lab-03.ps1#outbox)]

**You should see (checked 2026-12-01):** two rows, `ProductCreated` and `CategoryCreated`, both with `Status` `Done`, `Attempts` 1, and `Delivered` `done`. Predict first: should the rows be `Pending`? They are not, because the API hands the messages of a commit to the handlers in the same process
right after the commit, and the outbox processor marks them done. The outbox is the safety net and not the fast path ([ADR-0035](../adr/0035-outbox-processor-design.md), [ADR-0039](../adr/0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md)).

### 3. Wait for delivery and count the receipts

[!code-powershell[Wait for delivery](scripts/lab-03.ps1#deliver)]

**You should see (checked 2026-12-01):** `rows not yet delivered: 0` and a count of receipts that is the number of messages so far. A receipt records that a handler finished a message, so a delivery that runs twice does the work once.

### 4. Read the product back

[!code-powershell[Read the product](scripts/lab-03.ps1#read)]

**You should see:** `200` with the same `ETag` as the create. The query path returns the same representation, and it may come from the cache ([Caching consistency](../explanation/caching-consistency.md)).

## Break it

### A command that is refused writes nothing

[!code-powershell[Create a product in a category that does not exist](scripts/lab-03.ps1#break)]

**You should see (checked 2026-12-01):** `400 One or more validation errors occurred.` and the same outbox count before and after. The validation decorator stops the command before the unit of work opens, so no row exists for an event that never happened.

### Valkey is down

Predict: the cache invalidation is a handler of the outbox. What does a create do while Valkey is down?

[!code-powershell[Stop Valkey and create a product](scripts/lab-03.ps1#outage)]

**You should see (checked 2026-12-01):** the create answers `201`, because the commit does not depend on the cache. The newest outbox row is `Pending` with `Attempts` 2 and `LastError` `CacheInvalidationIncompleteException`: the handler could not confirm the removal, so the outbox keeps the message
and tries again with a backoff. After Valkey returns, the row reaches `Done`. This is the guarantee that [the cache consistency model](../explanation/cache-consistency-model.md) measures.

## Cleanup

This stops the API, then stops the stack and deletes its data volume.

[!code-powershell[Clean up](scripts/lab-03.ps1#cleanup)]

```bash illustrative
./dev lab 3 cleanup
```

## Check your understanding

1. Why does the commit write the domain events to a table, and not publish them to a broker?
2. The rows were `Done` before you read them. Which two mechanisms made that happen?
3. What does a `Pending` row with `Attempts` 2 and a `LastError` tell an operator?
4. Why does a refused command leave the outbox unchanged?

<details>
<summary>Answers</summary>

1. The product and its events must commit together or not at all. A table in the same database gives that in one transaction, and a broker would need a second commit that can fail alone.
2. The in-process dispatch right after the commit, and the outbox processor, which marks a message done once the handlers finish.
3. A handler failed and the message waits for its next attempt, so nothing is lost. The exception name says which handler failed, and no secret appears in it.
4. The validation decorator runs before the unit of work opens, so no transaction and no event exist.

</details>

## Further reading

- [Persistence reference](../reference/persistence.md) for the outbox tables and the processor
- [ADR-0035: The outbox processor design](../adr/0035-outbox-processor-design.md)
- [Entity Framework Core](../reference/tools/efcore.md) for the migrations that the setup applied
- [Lab 4](prove-two-level-caching.md), which follows the cache invalidation to a second node
