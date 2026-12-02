---
title: "Lab 6: Replay an idempotent request"
description: "Send the same create twice with one Idempotency-Key and get one product, reuse the key for a different request, and see what the API does with a missing key and with a token that may only read."
audience: [learners]
tools: [dev-command, docker-compose, sql-server, keycloak, dotnet-sdk]
introduced: "phase-1"
prerequisites: ["A Dev Container, or Git, Docker, and the .NET SDK 10.0.401 (see the native setup guide)", "About 4 GB of memory and 2 CPUs for Docker"]
estimated-time: "20 minutes"
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Lab 6: Replay an idempotent request

A client that sends a create and never sees the answer cannot know whether the product exists. If it sends again, it may create the product twice. An `Idempotency-Key` makes the retry safe: the API stores the first answer under the key and replays it
([HTTP correctness](../explanation/http-correctness.md), [ADR-0036](../adr/0036-idempotency-store.md)). This lab sends the requests and counts the rows.

The commands start with `./dev`. On Windows, `./dev` in PowerShell and `.\dev` in cmd.exe both run `dev.cmd`.

## Objectives

By the end you can:

- Send a create with a quoted `Idempotency-Key`, and replay it.
- Show with a count in the database that a replay creates nothing.
- Explain the answers for a reused key, a missing key, and a key with a token that lacks the role.

## Prerequisites and setup

[!code-powershell[Set up the lab](scripts/lab-06.ps1#setup)]

```bash illustrative
./dev lab 6 setup
```

## Steps

```bash illustrative
./dev lab 6 run
```

### 1. Send a create with a key

[!code-powershell[Send the first request](scripts/lab-06.ps1#first)]

**You should see (checked 2026-12-01):** `201`, the identifier of the new product, and its `ETag`.

### 2. Send the same request again

Predict: does the second request create a second product, answer `409` for the SKU that is in use, or do something else?

[!code-powershell[Replay the request](scripts/lab-06.ps1#replay)]

**You should see (checked 2026-12-01):** `201` again, the same identifier and the same `ETag`, `same product: True`, and exactly one product with the SKU in the database. The API found the key, saw the same body, and replayed the stored answer without running the command.

### 3. Reuse the key for a different request

[!code-powershell[Reuse the key](scripts/lab-06.ps1#reused)]

**You should see (checked 2026-12-01):** `422 The Idempotency-Key was used with a different request.` with a `type` that ends in `idempotency-key-reused`. A key names one request. The API compares a fingerprint of the body, and a different body is a client bug that it will not hide.

### 4. Leave the key out

[!code-powershell[Send without a key and with an unquoted key](scripts/lab-06.ps1#missing)]

**You should see (checked 2026-12-01):** `400 An Idempotency-Key header is required.` for both. The contract writes the key as a quoted string, so a bare value is as invalid as no value, and the check runs before the body is read.

## Break it

[!code-powershell[Replay with a token that may only read](scripts/lab-06.ps1#break)]

**Diagnosis (checked 2026-12-01):** `403`. The authorization runs before the key is looked up, so a key never gives a caller rights that its token lacks, and a stored answer is never revealed to a caller who may not make the request.

## Cleanup

[!code-powershell[Clean up](scripts/lab-06.ps1#cleanup)]

```bash illustrative
./dev lab 6 cleanup
```

## Check your understanding

1. Why does the replay return the same `ETag` and not a new one?
2. What would happen without the key if the client retried after a timeout?
3. Why is a `422` for a reused key better than silently replaying the first answer?
4. Where is the stored answer written, and why does that matter for a crash?

<details>
<summary>Answers</summary>

1. The API returns the stored first answer, and the product did not change.
2. The command would run twice. The SKU is unique, so the second would be a `409` here, but a create without a unique natural key would make a duplicate.
3. A different body under the same key means that the client mixed up two requests. Replaying the first answer would tell it that its second request succeeded when it did not.
4. In the same transaction as the command, through a hook of the unit of work ([ADR-0036](../adr/0036-idempotency-store.md)), so the product and its record commit together or not at all.

</details>

## Further reading

- [HTTP correctness](../explanation/http-correctness.md) and [the HTTP API reference](../reference/http-api.md#idempotent-creates)
- [ADR-0036: The idempotency store](../adr/0036-idempotency-store.md) and [ADR-0028: HTTP API conventions](../adr/0028-http-api-conventions-of-v1.md)
- [Lab 5](trigger-428-and-412.md) for the conditional change that a create has no tag for
