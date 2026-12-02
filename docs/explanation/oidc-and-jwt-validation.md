---
title: "OIDC and JWT validation"
description: "Why an API must check the issuer, the audience, the signature, the algorithm, and the lifetime of a bearer token itself, how key rotation reaches the API, and why the catalog requires both a scope and a role."
type: explanation
audience: [learners, contributors]
tools: [keycloak, microsoft-aspnetcore-authentication-jwtbearer]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# OIDC and JWT validation

A bearer token is a statement that someone else made, and the API cannot call that someone on every request. So the API checks the token itself, and each check closes one way that a token that looks valid could be forged, borrowed, replayed, or stretched. A valid token also says what the identity provider granted, and that is not the same as what the API permits. This page explains both halves: how the catalog decides that a token is real, and how it decides what the token may do.

## The idea

OpenID Connect (OIDC) is a layer over OAuth 2.0. The identity provider, here Keycloak, signs a JSON Web Token (JWT) with a private key and publishes the matching public keys at an address that its discovery document names. The API, called the resource server, reads those keys and verifies each token without asking the provider again.

| Claim or term | What it says | The question the API asks |
| --- | --- | --- |
| Issuer, `iss` | Who made the token | Is this exactly the provider that I trust? |
| Audience, `aud` | Which API the token is for | Is this token for me, and not for another API of the same provider? |
| Signature and `kid` | Proof that the provider signed it, and which key | Does a key that the provider publishes verify it? |
| Algorithm, `alg` | How it was signed | Is it one that I allow? |
| Lifetime, `exp` and `nbf` | When it is valid | Is it valid now, within a small allowance for clock skew? |
| Scope | What the client asked for and the provider granted | Did the token carry the scope of this operation? |
| Role | What the user is | Does the user hold a role that grants this operation? |

A check on the token proves that it is genuine. The scope and the role then decide what it may do, and the next sections keep the two apart.

```mermaid
flowchart TD
  accTitle: How the catalog API judges a bearer token
  accDescr: The API checks the algorithm against an allow-list, finds the key by its identifier in the published key set, verifies the signature, then checks the exact issuer, the exact audience, and the lifetime. Any failure answers 401. A valid token then needs the scope and one of the roles of the operation, and a missing one answers 403.
  Token[Bearer token] --> Alg{alg is RS256 or ES256?}
  Alg -->|no| Refused[401 unauthorized]
  Alg -->|yes| Key{key published for the kid?}
  Key -->|no| Refresh[Read the metadata again, at most once per refresh interval]
  Refresh --> Key
  Key -->|still no| Refused
  Key -->|yes| Sig{signature, iss, aud, lifetime valid?}
  Sig -->|no| Refused
  Sig -->|yes| Scope{scope and one role of the operation?}
  Scope -->|no| Forbidden[403 forbidden]
  Scope -->|yes| Handler[Endpoint and use case]
```

## How this repository applies it

The validation is configured in one class, [`ConfigureJwtBearer`](../../src/Catalog.Api/Security/ConfigureJwtBearer.cs), and the settings are in [the HTTP API reference](../reference/http-api.md#token-validation). Each check has a test that sends a token built to break it, against an in-process issuer that signs with keys made at run time ([`JwtValidationTests`](../../tests/Catalog.Api.Tests/JwtValidationTests.cs), REQ-IDN-003).

| Check | How the catalog sets it | What the test sends |
| --- | --- | --- |
| Issuer | The exact string of `Catalog:Auth:Issuer`, whatever issuer the metadata advertises | A token of another realm (`A_token_with_the_wrong_issuer_is_refused`), and a provider whose metadata advertises another issuer (`The_issuer_is_the_one_of_the_settings_even_when_the_metadata_advertises_another`) |
| Audience | The exact string `catalog-api` | A token for the audience `account` |
| Signature | A key of the published set, found by `kid` | A key that the provider does not publish, and a published `kid` with another key |
| Algorithm | RS256 and ES256, written in code and not in a setting, so no configuration can widen them | A valid RS512 and RS384 signature, the public key used as an HMAC secret, and an unsigned token |
| Lifetime | An expiry is required, and the skew is at most 30 seconds | A token that expired just inside and just beyond the skew, one that is not valid yet, and one without an expiry |

The allow-list matters because a token chooses its own algorithm in its header. A verifier that accepts what the header says can be tricked into treating the public key as a shared secret, which `A_token_that_uses_the_public_key_as_an_hmac_secret_is_refused` tests. [RFC 8725](https://www.rfc-editor.org/rfc/rfc8725.html) recommends the allow-list and the exact issuer and audience (checked 2026-11-03 in ADR-0040).

**Key rotation needs no restart.** When a token names a key that the API does not hold, the handler reads the metadata again, at most once for each refresh interval (5 minutes by default). [`JwksRotationTests`](../../tests/Catalog.Api.Tests/JwksRotationTests.cs) show a token with a new key accepted after the provider publishes it, and a token with a withdrawn key refused after the next refresh. The library's default keeps the previous key set for an hour as a fallback, which would keep a withdrawn key alive, so the API turns it off ([ADR-0040](../adr/0040-http-api-composition-and-token-validation.md)).

**A refusal tells the caller little.** A request without a token gets 401 with `WWW-Authenticate: Bearer realm="catalog"`, and a refused token gets the same challenge with `error="invalid_token"` and no description, because a description tells an attacker what to fix. A token in the query string is not read. No token reaches a log line or an error body (`No_token_reaches_a_log_line_or_an_error_body`).

## Why a scope and a role are both required

A scope is what a client asked for, and a role is what a user is. One would expect the provider to withhold a scope from a user who lacks the matching role. Keycloak 26.8.0 does not: on the Compose stack a user who held only `catalog-reader` asked for all three catalog scopes and received them, while `realm_access.roles` held only `catalog-reader` (checked 2026-10-10, [ADR-0026](../adr/0026-api-only-compose-stack-and-catalog-realm.md), risk R21 in [the risk register](../project/risk-register.md)). An API that trusts the `scope` claim alone would let that user run an admin action. [The quick start lab](../labs/quick-start-api-stack.md) shows the finding with real tokens.

So `PermissionPolicy` holds one table, and each access level needs its scope and one of its roles. The endpoint policy checks it at the HTTP edge, and the authorization decorator checks it again inside the pipeline, so a use case does not trust that the edge did it ([CQRS with decorators](cqrs-with-decorators.md), [ADR-0032](../adr/0032-decorator-pipeline-and-application-results.md)). The tests prove it from three sides.

- [`AccessPolicyTests`](../../tests/Catalog.Api.Tests/AccessPolicyTests.cs) send every combination of the 3 scopes and the 3 roles to each of the 3 levels, which is 192 requests, against an oracle that is written apart from the table (REQ-IDN-002).
- [`AuthorizationMatrixTests`](../../tests/Catalog.Api.Tests/AuthorizationMatrixTests.cs) do the same for each of the ten operations of the contract, with the scope read from the authored contract.
- [`KeycloakRealmContractTests`](../../tests/Catalog.Api.Tests/KeycloakRealmContractTests.cs) import the realm file into a real Keycloak container and send its real tokens to the real API, so the claims that the API reads are the claims that Keycloak writes.

## Trade-offs and what would break

- **The token handler reads the system clock.** It has no `TimeProvider`, so the lifetime tests cannot use a fake clock. Each boundary keeps a margin of 10 seconds on the side that a slow request could break, and one second on the other (ADR-0040).
- **Turning off the old key set has a cost.** A rotation that withdraws the old key at once rejects a token that is still inside its lifetime. Keycloak keeps the old key published while it rotates, and a deployment that does not can raise the refresh interval (ADR-0040).
- **The role claim is the shape that Keycloak writes.** Roles come from `realm_access.roles`, scopes from the space-delimited `scope` claim, and the caller from `sub` or `azp`. A token in another shape grants nothing, so a second provider needs a decision of its own.
- **Short lives limit a stolen token.** The realm sets the lifespan of an access token to 300 seconds and the signature algorithm to RS256 ([the realm file](../../identity/keycloak/realms/catalog-realm.json)).
- **The plan and the code differ on purpose.** Plan section 8.7 says that scopes are read from the `scope` claim, and the role requirement refines it. ADR-0026 and ADR-0032 flag this for the maintainer, who decides whether to amend the plan.
- **A test that passes on the scope alone is the warning sign.** R21 lists it, together with a Keycloak release that changes how scopes are granted, as the trigger to revisit the decision.

## Where to go next

- [The HTTP API reference](../reference/http-api.md): the settings, the endpoint policies, and the answers.
- [The Keycloak tool page](../reference/tools/keycloak.md): the realm, the clients, and the discovery document.
- [ADR-0026](../adr/0026-api-only-compose-stack-and-catalog-realm.md), [ADR-0032](../adr/0032-decorator-pipeline-and-application-results.md), and [ADR-0040](../adr/0040-http-api-composition-and-token-validation.md): the decisions.
- [HTTP correctness](http-correctness.md): the 401 and 403 answers as Problem Details.
- [CQRS with decorators](cqrs-with-decorators.md): the second check of the scope and the role.
- [Observability signals](observability-signals.md): how a refused token shows up without leaking the token.
