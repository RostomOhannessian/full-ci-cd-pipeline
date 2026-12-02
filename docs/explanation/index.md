---
title: "Explanation"
description: "Which concept pages explain the architecture, the quality practice, and the governance of the repository today, and which concept pages are planned."
audience: [learners, contributors, maintainers]
type: reference
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Explanation

Explanation pages answer "why does this work this way?" They connect decisions, tradeoffs, and mental models, instead of giving a checklist or a command reference.

## Planned concept pages

| Concept page | Work package | Status |
| --- | --- | --- |
| Secure software supply chain and SLSA | WP2.7 | planned |
| CI threat model and workflow trust boundaries | WP2.7 | planned |
| Zero trust on Kubernetes | WP3.10 | planned |
| Network segmentation and trust boundaries | WP3.10 | planned |
| Workload identity and dynamic secrets | WP3.10 | planned |
| Service-level objectives and canary analysis | WP4.4, WP4.7 | planned |
| GitOps and promotion | WP4.7 | planned |
| Rollback engineering | WP4.6, WP4.7 | planned |

## Concepts you can read today

- [Clean Architecture boundaries](clean-architecture-boundaries.md): why the catalog has six projects whose references point inward, and how reference rules, type rules, and fixtures that must fail keep the boundaries true.
- [Aggregates and invariants](aggregates-and-invariants.md): why the model builds values that cannot be invalid, which rules one aggregate guarantees, and which rules are left to the database.
- [CQRS with decorators](cqrs-with-decorators.md): why commands and queries pass through a fixed chain of decorators that is written as plain code, and what the order protects.
- [Domain events and the outbox](domain-events-and-the-outbox.md): why each event is written in the same transaction as the change and delivered at least once, and what each failure leaves behind.
- [Caching consistency](caching-consistency.md): why a cache can hold old data, what removal, tags, a backplane, and an outbox each cost, and how to read the cache consistency model that follows it.
- [HTTP correctness](http-correctness.md): why the API uses ETags, preconditions, idempotency keys, Problem Details, keyset pages, and version headers, and which tests prove each.
- [OIDC and JWT validation](oidc-and-jwt-validation.md): why the API checks the issuer, audience, signature, algorithm, and lifetime of a token itself, and why it requires both a scope and a role.
- [Observability signals](observability-signals.md): how traces, metrics, and logs answer different questions, how one trace identifier ties them together, and why every signal is redacted before export.
- [Testing pyramid and determinism](testing-pyramid-and-determinism.md): how the suites are layered, why input and output are tested against real containers, and what makes a test deterministic.
- [Requirement traceability](requirement-traceability.md): how each requirement is linked to the tests and evidence that prove it, and what `governance trace` checks and does not check.
- [The cache consistency model](cache-consistency-model.md): what the catalog cache promises after a write, how a write removes the stale entries on every node, how long each failure keeps old data alive, and which test or metric shows each claim.
- [Session boundaries and AI-paired delivery](session-boundaries.md): why every task starts in a fresh session, how `governance session` decides it, and what the kickoff prompts carry.
- [AI usage statistics](ai-usage-statistics.md): how each session records what it cost in AI units, how the ledger, the attribution rules, the report, and the estimate work, and what the numbers say so far.
- [ADR-0001](../adr/0001-record-architecture-decisions.md): why this repository records major decisions in small, durable ADR files.
- [ADR-0002](../adr/0002-repository-visibility-and-capability-strategy.md): why the repository is public and how capability-aware automation follows from that choice.
- [ADR-0003](../adr/0003-branch-and-work-package-protocol.md): how phase branches and work-package branches keep delivery small and reviewable.
- [ADR-0004](../adr/0004-licensing-and-dependency-license-policy.md): how license policy and dependency review shape tool adoption.
- [ADR-0005](../adr/0005-documentation-system.md): why the docs use Diataxis, DocFX, and an audited tool inventory.
- [ADR-0006](../adr/0006-commit-identity-and-privacy.md): how the project limits privacy exposure in commits and history.
- [ADR-0007](../adr/0007-solo-maintainer-governance.md): how one maintainer still uses rulesets, CODEOWNERS, and documented bypasses responsibly.
- [Threat model](../security/threat-model.md): the planned trust boundaries, assets, actors, and controls across the whole system.
- [Testing strategy](../testing/strategy.md): the test suites, determinism rules, traceability model, and quality thresholds.
- [GitHub supply-chain verification](../research/2026-10-04-github-supply-chain-verification.md): current facts about GitHub capabilities, hosted runners, attestations, and signing.
- [Kubernetes platform verification](../research/2026-10-04-kubernetes-platform-verification.md): the local-cluster constraints, footprint, and platform viability checks behind Phase 3.
- [.NET ecosystem verification](../research/2026-10-04-dotnet-ecosystem-verification.md): the library, runtime, caching, testing, and tool facts that shape Phase 1.
- [Decision-critical addendum](../research/2026-10-04-decision-critical-addendum.md): follow-up research that settles edge cases around Vault, Kargo, Keycloak, and related choices.
- [External AI skill review](../research/2026-10-04-external-skill-review.md): why external skills are reviewed before installation and why none are installed in Phase 0.
