---
title: "ADR-0048: Seed demonstration data through the API with dev seed, and run each lab from a script that its page includes"
description: "Create the demonstration catalog with HTTP requests of the contract from a data file and a dev command that refuses any address but this machine, never with a migration, and write each lab as a script of regions that the page includes and the learner runs with dev lab."
status: accepted
date: 2026-12-01
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [dev-command, powershell, pester, xunit-v3, docker-compose]
related-adrs: ["0012", "0017", "0025", "0033", "0036"]
evidence:
  - scripts/seed/demo-catalog.json
  - scripts/modules/Dev.Seed.psm1
  - scripts/tests/Dev.Seed.Tests.ps1
  - tests/Catalog.Api.Tests/SeedDataTests.cs
  - tests/Catalog.Infrastructure.Tests/MigrationTests.cs
  - tests/Catalog.Api.Tests/RepresentativeFlowTests.cs
  - docs/testing/evidence/2026-12-01-labs-and-seed-run.md
---

# ADR-0048: Seed demonstration data through the API with dev seed, and run each lab from a script that its page includes

## Context and problem statement

[Plan section 8.4](../plans/implementation-plan.md) says that seed data is delivered through the API (`dev seed`) for demos, never by migrations, and that the production overlay is never seeded. `REQ-DATA-007` asks for a seed command transcript and an integration proof.
The plan names `dev seed` without a work package, and WP1.13 delivers the requirement. The same work package writes seven labs that call the API ([the labs](../labs/index.md)), and [REQ-DOC-006](../requirements/requirements.yaml) asks each lab for observations, a break-it exercise, and cleanup.
Two questions follow: where does demonstration data come from, and how does a lab stay true as the code changes?

## Decision drivers

- Demonstration data must pass through the same validation, authorization, idempotency, and outbox that real data passes, so a demo cannot show a state that the product cannot reach.
- A migration runs in every environment, so data in a migration reaches production.
- A lab that no command runs drifts, and a lab page that copies output by hand drifts faster.
- No new package, and no change to the contract.

## Considered options

1. A data file and a dev command that sends the requests of the contract to the API of this machine (chosen).
2. Seed rows in an EF Core migration (`HasData` or `InsertData`).
3. A SQL script that inserts the rows through `sqlcmd`.
4. A hidden seeding endpoint in the API, available in Development only.

## Decision outcome

Chosen option: **a data file and `dev seed`**, because only the command path of the API creates data that the product could have created.

- `scripts/seed/demo-catalog.json` holds synthetic categories and products. `dev seed` sends one create per item with an `Idempotency-Key` that the item names (`"seed-category-keyboards"`, `"seed-product-demo-kb-001"`), so a second run replays the first and creates nothing. A `409` for a name or a SKU that exists counts as present.
- The command refuses an address that is not `localhost`, `127.0.0.1`, or `::1`. The production overlay is never seeded, and the guard makes the safe path the only path of the tool. The overlay itself is planned for WP3.8, and its rule is checked there.
- The token comes from the Keycloak of the stack for the client `smoke-tests`, whose service account has the role `catalog-admin`. The secret stays in `.env`.
- Two tests carry `REQ-DATA-007`: `SeedDataTests` sends the same file to the real API and shows that a second run replays the first, with one outbox row for each created item, and `MigrationTests` shows that the migrations leave every table empty and that no migration file holds an `InsertData`, `UpdateData`, or `INSERT INTO`. Pester tests prove the guard and the keys.
- Each lab is a script `docs/labs/scripts/lab-NN.ps1` with the actions `setup`, `run`, and `cleanup`, run by `dev lab NN <action>`. The lab page includes the regions of the script, so the commands on the page are the commands that ran. The labs that need the API share `LabApi.psm1`, which starts the stack, applies the migrations with the EF Core tool, and starts one or two nodes of the API.
  The lab prints observations, and the page records what the run showed with the date.
- `REQ-API-008` has one end-to-end test, `RepresentativeFlowTests`: a clean database, a commit on one host, the delivery of the outbox, a cache fill on a second host, a change on the first, and the removal on the second. It ties together what `OutboxProcessorTests`, `CacheAcrossNodesTests`, and `CacheInvalidationConvergenceTests` prove in depth.

### Consequences

- Good: demo data follows every rule of the product, and a change to a rule changes the demo with it.
- Good: a lab is code that CI can run. Lab 1 already runs in the Dev Container job, and the other labs run by hand until a job exists for them.
- Bad: `dev seed` needs a running API and stack, so it cannot prepare a database offline. Mitigation: that is the point of the rule.
- Bad: the idempotency record of a seed item expires, and after that a second run meets a `409` and not a replay. The command treats both as present, and a category that exists is found by its name.
- Bad: a lab script that starts the API with `dotnet` needs the SDK that `global.json` pins. A machine without it runs the API in the Linux SDK image and runs the lab's `run` action from the host (the evidence record says what ran where).
- Neutral: the labs are not yet a job of CI. A job that runs them is a candidate for Phase 2 or later.

### Confirmation

- **WP1.13** delivers the file, the command, the tests, the seven lab scripts and pages, and `docs/testing/evidence/2026-12-01-labs-and-seed-run.md`, which holds the transcripts.

## Pros and cons of the options

### A data file and a dev command

- Good: the same file feeds the command and the test, and the request is the one a client sends.
- Bad: it depends on the API being up.

### Seed rows in a migration

- Good: the rows exist after every migrate.
- Bad: they reach production, they skip validation and the outbox, and a later change to a rule leaves old rows that break it.

### A SQL script

- Good: simple and offline.
- Bad: it skips the application layer, so no event reaches the outbox and no cache entry is invalidated.

### A Development-only seeding endpoint

- Good: no token handling in the command.
- Bad: it adds an endpoint to the contract and the code that production must never expose, and a flag decides what is safe.

## Revisit when

- The production overlay arrives (WP3.8), and the guard needs a rule that is not about the address.
- A job of CI runs the labs, and the setup needs a form that works without a terminal.

## Further reading

- [ADR-0012: Domain events and the outbox](0012-domain-events-outbox-vs-direct-orchestration.md) for why the command path writes events
- [ADR-0036: The idempotency store](0036-idempotency-store.md) for the keys that make a second run a replay
- [The dev command](../reference/tools/dev-command.md)
