---
title: "Lab 5: Trigger 428 and 412 concurrency responses"
description: "Change a product without If-Match, with the right ETag, and with a stale ETag, read what the API answers, and use If-None-Match for a conditional read."
audience: [learners]
tools: [dev-command, docker-compose, sql-server, keycloak, dotnet-sdk]
introduced: "phase-1"
prerequisites: ["A Dev Container, or Git, Docker, and the .NET SDK 10.0.401 (see the native setup guide)", "About 4 GB of memory and 2 CPUs for Docker"]
estimated-time: "20 minutes"
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Lab 5: Trigger 428 and 412 concurrency responses

Two clients that read a product, change it, and write it back can overwrite each other. The API prevents the lost update with an `ETag` on every product and the `If-Match` header on every change
([HTTP correctness](../explanation/http-correctness.md)). This lab triggers each answer on purpose.

The commands start with `./dev`. On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run `dev.cmd`.

## Objectives

By the end you can:

- Say what `428 Precondition Required` and `412 Precondition Failed` mean, and which client mistake each one points at.
- Read the `ETag` of a resource and use it as `If-Match` and as `If-None-Match`.
- Explain why a retry of a change that succeeded gets a `412`.

## Prerequisites and setup

[!code-powershell[Set up the lab](scripts/lab-05.ps1#setup)]

```bash illustrative
./dev lab 5 setup
```

## Steps

```bash illustrative
./dev lab 5 run
```

### 1. Create a product

[!code-powershell[Create a product](scripts/lab-05.ps1#create)]

**You should see (checked 2026-12-01):** `201` and the `ETag` of version one, for example `"AAAAAAAAB9s"`. The tag changes with every change of the row, and a client treats it as an opaque string.

### 2. Change it without If-Match

Predict: does the API apply the change, or refuse it?

[!code-powershell[Change without If-Match](scripts/lab-05.ps1#missing)]

**You should see (checked 2026-12-01):** `428 An If-Match header is required.` with a `type` that ends in `error-catalog.html#precondition-required`. The API does not guess which version you meant, and the missing header is the client's mistake ([the error catalog](../reference/error-catalog.md#precondition-required)).

### 3. Change it with the ETag that you hold

[!code-powershell[Change with the current ETag](scripts/lab-05.ps1#fresh)]

**You should see:** `200` and a new `ETag`. The header named the version that you read, so the API knew that nobody had changed the product since.

### 4. A second client sends a stale ETag

[!code-powershell[Send a stale ETag](scripts/lab-05.ps1#stale)]

**You should see (checked 2026-12-01):** `412 The resource has changed.` with a `type` that ends in `error-catalog.html#precondition-failed`, and the product is still `Version two`. The stale write lost, and nothing was overwritten. The right reaction of a client is to read the resource again, merge, and retry with the new tag.

### 5. A conditional read

[!code-powershell[Read with If-None-Match](scripts/lab-05.ps1#conditional)]

**You should see (checked 2026-12-01):** `304` and a body length of 0. The client already holds the current version, so the API sends no body.

## Break it

[!code-powershell[Retry a change that succeeded](scripts/lab-05.ps1#break)]

**Diagnosis (checked 2026-12-01):** the retry answers `412`. A client that sent the change in step 3 and lost the answer would retry with the old tag. The first attempt took effect, so the tag moved on, and the retry is refused instead of applied twice. The client reads the resource, sees its own change, and stops.
A create has no tag to compare, so it uses an idempotency key instead ([Lab 6](replay-an-idempotent-request.md)).

## Cleanup

[!code-powershell[Clean up](scripts/lab-05.ps1#cleanup)]

```bash illustrative
./dev lab 5 cleanup
```

## Check your understanding

1. Which header makes a change conditional, and what does the API do when it is missing?
2. Why does the stale write get a 412 and not a silent overwrite?
3. Why is a 304 safe to send without a body?
4. Why must a client treat the `ETag` as opaque?

<details>
<summary>Answers</summary>

1. `If-Match`. A change without it is 428, so a client cannot lose an update by forgetting the header.
2. The tag in the header does not name the current version, so the write was based on data that is no longer current. Applying it would drop the other client's change.
3. The client sent `If-None-Match` with the tag that it holds, and the tag still matches, so the client already has the body.
4. The server may change how it computes the tag (a row version today). A client that parses it breaks, and a client that only compares it does not.

</details>

## Further reading

- [HTTP correctness](../explanation/http-correctness.md) for the whole set of rules
- [The HTTP API reference](../reference/http-api.md) and [the error catalog](../reference/error-catalog.md)
- [ADR-0041: Endpoints, versioning, and conditional requests](../adr/0041-http-endpoints-versioning-and-conditional-requests.md)
