---
title: "HTTP correctness"
description: "Why the catalog API uses ETags with If-Match and If-None-Match, answers 428 and 412, replays idempotent creates, returns RFC 9457 Problem Details, pages by keyset cursor with a Link header, and reports its versions, and which tests prove each rule."
type: explanation
audience: [learners, contributors]
tools: [openapi, spectral, asp-versioning]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# HTTP correctness

HTTP already has answers to three problems that every API meets: two clients that change the same resource, a client that sends the same request twice because it did not see the answer, and a client that must decide what to do with a failure. The answers are headers and status codes. They only help when the server uses them exactly as the specification says, because a client branches on them without reading the text. This page explains the headers that the catalog API uses and why. The rules are written in the authored contract before the code ([ADR-0017](../adr/0017-contract-first-api-design.md)), and the conventions are in [ADR-0028](../adr/0028-http-api-conventions-of-v1.md).

## The idea

| Problem | Tool | What the client sees |
| --- | --- | --- |
| The lost update: two clients read, both write, and the last write wins silently | A strong `ETag` on the answer, and `If-Match` on the change | 412 when the tag is stale, 428 when the client sent none |
| A read that repeats data that has not changed | `If-None-Match` on the read | 304 with no body |
| A retry that creates a second resource | An `Idempotency-Key` on the create | The first answer again, 409 while the first runs, or 422 for another body |
| A failure that a program must understand | A Problem Details body with a stable `type` | A document with `type`, `status`, `traceId`, and for a validation error the `errors` |
| A list that changes while a client reads it | A keyset cursor and a `Link` header with `rel="next"` | Pages that never repeat or skip a row |
| A change that breaks clients | A version in the path and a version header | `api-supported-versions` on every answer |

The `ETag` is a version of one resource, and `If-Match` says "change it only if it is still this version". A strong validator must change whenever the representation changes ([RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#name-conditional-requests)).

```mermaid
sequenceDiagram
    accTitle: A lost update that the ETag prevents
    accDescr: Two clients read a product and both get the ETag v1. The first changes it with If-Match v1 and gets 200 with the new ETag v2. The second changes it with the stale If-Match v1 and gets 412 precondition-failed. The second client reads again, gets v2, and can decide what to do.
    participant A as Client A
    participant B as Client B
    participant API as Catalog API
    A->>API: GET /api/v1/products/{id}
    API-->>A: 200, ETag v1
    B->>API: GET /api/v1/products/{id}
    API-->>B: 200, ETag v1
    A->>API: PUT with If-Match v1
    API-->>A: 200, ETag v2
    B->>API: PUT with If-Match v1
    API-->>B: 412 precondition-failed
    B->>API: GET /api/v1/products/{id}
    API-->>B: 200, ETag v2
```

## How this repository applies it

**The tag is the row version.** The persistence layer owns a `rowversion` column, and the `ETag` is its value as a quoted, URL-safe token ([persistence reference](../reference/persistence.md#the-mapping)). `If-Match` and `If-None-Match` take exactly one strong token. A weak tag, a list, `*`, and an unquoted value are a `validation-failed` error for the header (`An_entity_tag_is_one_strong_quoted_token`, [`HttpSemanticsTests`](../../tests/Catalog.Contract.Tests/HttpSemanticsTests.cs), REQ-API-003).

**A change must say which version it saw.** A `PUT` and a `discontinue` need `If-Match`, and the [Spectral](../reference/tools/spectral.md) rule `catalog-change-requires-if-match` holds that in the contract. [`ProductEndpointTests`](../../tests/Catalog.Api.Tests/ProductEndpointTests.cs) run the whole story against a real SQL Server and a real Valkey: a change with the current tag shows at once in the next read and the old tag is stale (412), and a change without the header is 428 (`A_change_with_the_current_etag_shows_at_once_in_the_next_read_and_the_old_etag_is_stale`, `A_change_without_if_match_is_428_and_with_an_unknown_product_is_404`). The check in the handler is the friendly answer. The database version is the one that cannot be raced, as [Aggregates and invariants](aggregates-and-invariants.md) shows.

**A read can be conditional.** A `GET` of one item with the current tag answers 304 with the `ETag` and no body (`A_cached_read_keeps_its_etag_and_a_304_needs_no_body`).

**A create carries a key.** Every `POST` that creates needs one `Idempotency-Key`, a quoted string of 1 to 128 printable ASCII characters. The first request reserves the key, the result is recorded in the same transaction as the effect, and a second request with the same key and body gets the first answer, including `Location` and `ETag`. Another body is 422 `idempotency-key-reused`, and the same key while the first request still runs is 409 `idempotency-request-in-progress` ([ADR-0036](../adr/0036-idempotency-store.md), REQ-API-004). `The_same_key_and_the_same_body_replay_the_first_product_and_another_body_is_422` proves it over HTTP, and the list afterward holds one product. A key is remembered for 24 hours and compared exactly, so `Abc` and `abc` are two keys. The IETF draft that defines the header expired on 2026-04-18 without becoming an RFC (checked 2026-10-11, [the style guide](../reference/api-style-guide.md#idempotent-creates)), so the contract and the style guide are the specification.

**An error is data.** One writer makes every error as `application/problem+json` ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457.html)). The `type` is the address of an entry of [the error catalog](../reference/error-catalog.md), and a client branches on it and on nothing else. Every error carries a `traceId` that finds the request in the traces and the logs ([Observability signals](observability-signals.md)). A validation error lists each invalid field by its JSON path, and `detail` is fixed text that never holds a stack trace, a query, or a secret. [`ErrorCatalogTests`](../../tests/Catalog.Contract.Tests/ErrorCatalogTests.cs) hold the contract and the catalog together, and [`ProblemDetailsTests`](../../tests/Catalog.Api.Tests/ProblemDetailsTests.cs) check the shape on every path, including `An_unhandled_exception_is_an_internal_error_that_never_shows_its_text_and_the_log_keeps_it_with_the_trace_identifier` (REQ-API-005). Nine entries come from the typed results of the application and eight are raised by the API itself ([the HTTP API reference](../reference/http-api.md#errors)).

**A list is paged by a keyset cursor.** A page has `items` and an opaque `nextCursor`, and the response carries `Link: <address>; rel="next"` with every parameter of the request in its order. The cursor is bound to its sort, so one made for another sort is refused (`A_cursor_of_one_sort_is_refused_for_another`). `Products_come_in_pages_and_the_link_keeps_every_filter_and_the_sort` follows the `Link` header to the last page. A cursor remembers the last row and not a position, so a row added between two requests cannot make another row appear twice or disappear ([`ReadStoreTests`](../../tests/Catalog.Infrastructure.Tests/ReadStoreTests.cs) add a row between two pages).

**Versions are reported on every answer.** The version is a path segment, `/api/v1`, routed with Asp.Versioning. Every response of a versioned route carries `api-supported-versions`, including a 401 that a middleware writes before any endpoint runs ([`VersioningTests`](../../tests/Catalog.Api.Tests/VersioningTests.cs), REQ-API-002). No version is deprecated, so `Deprecation` and `Sunset` are absent. When one is, the support window is at least 180 days ([ADR-0028](../adr/0028-http-api-conventions-of-v1.md)).

## Trade-offs and what would break

- **Strictness costs code.** The body reader and the header parsers are code that the framework would give for free, but the framework defaults accept a weak tag, a list, and `*`, and ignore an unknown member of a body. ADR-0041 chose thin endpoints over a transport layer that the API owns, with a test for every branch.
- **A request that is wrong in two ways reports the first.** The order is the policy, the identifier, the headers, the body, and then the use case ([ADR-0041](../adr/0041-http-endpoints-versioning-and-conditional-requests.md)).
- **No shared cache for an item.** Every response carries `Cache-Control: no-store`, so a shared cache cannot store a `GET` with an `ETag`. A client still sends `If-None-Match` and gets 304, so the cost is a round trip and not the body. ADR-0041 says to revisit this when a gateway cache is planned (WP3.8).
- **A replay is the first answer even when the resource changed since.** That is what makes a retry safe, and it is why a client sends a new key for each new request.
- **The key format depends on an expired draft.** A client that sends the key without quotes gets a 400 that says what to send (ADR-0028).
- **An identifier that is not a UUID version 7 is a 400 and not a 404**, because the model refuses it first (ADR-0041).

Each rule has a test that fails when it is dropped. Without `If-Match`, the stale-tag test would see a 200 and a lost update. Without the key check, the replay test would find two products in the list. The conformance check also compares the served document with the authored contract on every change ([ADR-0042](../adr/0042-served-contract-conformance-and-snapshots.md)).

## Where to go next

- [The HTTP API reference](../reference/http-api.md): the order of the middleware, the endpoints, and the settings.
- [The API style guide](../reference/api-style-guide.md) and [the error catalog](../reference/error-catalog.md): the rules and every error type.
- [ADR-0028](../adr/0028-http-api-conventions-of-v1.md), [ADR-0036](../adr/0036-idempotency-store.md), and [ADR-0041](../adr/0041-http-endpoints-versioning-and-conditional-requests.md): the decisions.
- [CQRS with decorators](cqrs-with-decorators.md): where an error result is made.
- [OIDC and JWT validation](oidc-and-jwt-validation.md): the 401 and 403 answers.
- [Observability signals](observability-signals.md): what the `traceId` leads to.
