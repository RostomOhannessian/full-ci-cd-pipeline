---
title: "Architecture decision records"
description: "Index of every architecture, tool, and process decision, with its status and the work package that accepts it."
audience: [learners, contributors, maintainers]
last-verified: 2026-12-12
owner: "@RostomOhannessian"
---

# Architecture decision records

An architecture decision record (ADR) captures one significant decision: the problem, the options that were weighed, the choice, its consequences,
and the evidence. Reading the ADRs in order is the fastest way to understand why this repository looks the way it does.

The rules for writing them are in [ADR-0001](0001-record-architecture-decisions.md). The short version:

- **When to write one.** Any decision that changes the architecture, a trust boundary, a dependency policy, a tool, or a process.
- **Statuses.** `proposed`, `accepted`, `rejected`, `deprecated`, or `superseded`.
- **Process ADRs are accepted.** They record how the project is run and were decided with the plan on 2026-10-04.
- **Technology ADRs start as proposed.** Each carries its evidence and names the work package that validates it. That work package accepts the ADR,
  changes it, or replaces it, so a proposal is a hypothesis with a test, not a promise.
- **Accepted ADRs are not rewritten.** They can change status or gain links. A new direction is a new ADR that supersedes the old one.
- **Format.** Copy [the template](../templates/adr-template.md). The `adr-assistant` skill can scaffold one.

## Decisions

| ADR | Decision | Status | Accepted in |
| --- | --- | --- | --- |
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions in repository ADR files | accepted | Accepted 2026-10-04 |
| [0002](0002-repository-visibility-and-capability-strategy.md) | Make the repository public after Phase 0 and design for public-repo capabilities | accepted | Accepted 2026-10-04 |
| [0003](0003-branch-and-work-package-protocol.md) | Use phase branches and work-package branches with master as the default | accepted | Accepted 2026-10-04 |
| [0004](0004-licensing-and-dependency-license-policy.md) | Adopt Apache-2.0 and enforce an open-source dependency license policy | accepted | Accepted 2026-10-04, amended 2026-11-03 for a native Windows runtime exception |
| [0005](0005-documentation-system.md) | Treat documentation as code with DocFX, Diataxis, and audited tool inventory | accepted | Accepted 2026-10-04 |
| [0006](0006-commit-identity-and-privacy.md) | Use the GitHub noreply commit identity and limit privacy exposure | accepted | Accepted 2026-10-04 |
| [0007](0007-solo-maintainer-governance.md) | Govern the repository with rulesets, CODEOWNERS, and documented bypass | accepted | Accepted 2026-10-04 |
| [0008](0008-secrets-broker-vault-over-openbao.md) | Use Vault instead of OpenBao for the secrets broker | proposed | WP3.3 |
| [0009](0009-workload-identity-oidc-federation.md) | Use Vault-backed OIDC federation for workloads and automation | proposed | WP3.3 |
| [0010](0010-promotion-engine-kargo.md) | Use Kargo for promotion pull requests | proposed | WP4.5 |
| [0011](0011-gitops-vs-traditional-cicd.md) | Adopt pull-based GitOps with Argo CD | proposed | WP4.3 |
| [0012](0012-domain-events-outbox-vs-direct-orchestration.md) | Use a transactional outbox for domain events | accepted | Accepted 2026-11-02 in WP1.8 |
| [0013](0013-shift-left-security-toolchain.md) | Adopt a layered shift-left security toolchain | proposed | WP2.5 |
| [0014](0014-iac-scanning-trivy-as-tfsec-successor.md) | Use Trivy for infrastructure-as-code scanning | proposed | WP3.1 |
| [0015](0015-gateway-api-with-envoy-gateway.md) | Use Gateway API with Envoy Gateway as the only entry point | proposed | WP3.2 |
| [0016](0016-cache-implementation-fusioncache.md) | Implement caching with FusionCache behind ICatalogCache | accepted | Accepted 2026-11-03 in WP1.9 |
| [0017](0017-contract-first-api-design.md) | Design the API contract first and enforce conformance | accepted | Accepted 2026-10-11 in WP1.5 |
| [0018](0018-test-stack-and-quality-gates.md) | Standardize on the Phase 1 test stack and quality gates | accepted | Accepted 2026-10-08 in WP1.1 |
| [0019](0019-resource-profiles-and-host-support.md) | Define resource profiles and an explicit host support matrix | proposed | WP3.0 |
| [0020](0020-dependency-intake-controls.md) | Control dependency intake with central versions, lock files, signatures, and a license gate | accepted | Accepted 2026-10-08 in WP1.1 |
| [0021](0021-governance-auditor-cli.md) | Build the governance auditors as one deterministic .NET command line | accepted | Accepted 2026-10-08 in WP1.2 |
| [0022](0022-generated-status-and-traceability.md) | Generate the status page and the traceability report, and prove requirements with tests or an evidence register | accepted | Accepted 2026-10-08 in WP1.2 |
| [0023](0023-documentation-auditor.md) | Audit the documentation with a deterministic .NET tool, and build the site with warnings as errors | accepted | Accepted 2026-10-08 in WP1.3 |
| [0024](0024-verified-tool-installer.md) | Install developer tools with a verified PowerShell installer, and leave mise on hold | accepted | Accepted 2026-10-10 in WP1.4 |
| [0025](0025-dev-command-and-dev-container.md) | Run local development through one PowerShell command, thin shims, and a pinned Dev Container | accepted | Accepted 2026-10-10 in WP1.4 |
| [0026](0026-api-only-compose-stack-and-catalog-realm.md) | Run the API's dependencies in Compose, and keep one catalog realm file as the identity source | accepted | Accepted 2026-10-10 in WP1.4 |
| [0027](0027-contract-linter-and-conformance-tooling.md) | Lint the contract with Spectral, test it with Microsoft.OpenApi, and compare documents with oasdiff | accepted | Accepted 2026-10-11 in WP1.5 |
| [0028](0028-http-api-conventions-of-v1.md) | Fix the HTTP conventions of the version 1 contract | accepted | Accepted 2026-10-11 in WP1.5 |
| [0029](0029-domain-model-and-mutation-baseline.md) | Model the catalog with always-valid value objects, result values, and explicit events, and report mutation scores from Linux | accepted | Accepted 2026-10-12 in WP1.6 |
| [0030](0030-session-boundaries-and-ai-paired-delivery.md) | Advise session boundaries with a deterministic check whose rules and prompts are data | accepted | Accepted 2026-10-12 in WP1.14 |
| [0031](0031-ai-usage-ledger-and-estimate.md) | Record AI usage in a validated ledger and estimate the remaining work from it | accepted | Accepted 2026-10-12 in WP1.15 |
| [0032](0032-decorator-pipeline-and-application-results.md) | Wrap handlers in a fixed decorator pipeline with hand-written registration, typed results, and a scope-and-role permission table | accepted | Accepted 2026-11-01 in WP1.7 |
| [0033](0033-ef-core-mapping-read-model-and-migrations.md) | Map the Domain with EF Core configuration classes, split the read model from the write model, and ship the schema as forward-only migrations | accepted | Accepted 2026-11-02 in WP1.8 |
| [0034](0034-integration-test-database-strategy-and-linux-run.md) | Test the persistence layer on one shared SQL Server container with a database for each test class, and give the Linux run the Docker socket as a reviewed exception | accepted | Accepted 2026-11-02 in WP1.8 |
| [0035](0035-outbox-processor-design.md) | Deliver the outbox with a leased, fenced, at-least-once processor that records a receipt for each handler | accepted | Accepted 2026-11-02 in WP1.8 |
| [0036](0036-idempotency-store.md) | Reserve idempotency keys outside the transaction, record the first result inside it, and compare keys exactly | accepted | Accepted 2026-11-02 in WP1.8 |
| [0037](0037-credential-rotation-and-pool-clearing.md) | Set the database credential on each new connection from a cached source, and clear the pool of an old credential after a grace period | accepted | Accepted 2026-11-02 in WP1.8 |
| [0038](0038-catalog-cache-adapter-and-valkey-connection.md) | Build the catalog cache as a FusionCache adapter in CrossCutting over a Valkey connection in Infrastructure | accepted | Accepted 2026-11-03 in WP1.9 |
| [0039](0039-cache-invalidation-by-immediate-dispatch-and-the-outbox.md) | Invalidate the cache by an immediate in-process delivery and an outbox handler that share one policy | accepted | Accepted 2026-11-03 in WP1.9 |
| [0040](0040-http-api-composition-and-token-validation.md) | Compose the API in one root with a fixed middleware order, two ports, and token validation that fixes the algorithms | accepted | Accepted 2026-11-03 in WP1.10 |
| [0041](0041-http-endpoints-versioning-and-conditional-requests.md) | Serve the version 1 operations with thin endpoints, a strict body reader, conditional requests, and idempotent creates | accepted | Accepted 2026-11-04 in WP1.10 |
| [0042](0042-served-contract-conformance-and-snapshots.md) | Generate the served contract from the endpoints, check it with oasdiff, and keep the snapshots in the repository | accepted | Accepted 2026-11-04 in WP1.10 |
| [0043](0043-observability-with-opentelemetry-and-redaction.md) | Observe the API with OpenTelemetry in the composition root, redact by classification, and keep every label a fixed word | accepted | Accepted 2026-11-04 in WP1.11 |
| [0044](0044-dashboards-and-alerts-as-code-for-the-compose-stack.md) | Provision the dashboards and the alert rules of the catalog as files that Compose mounts into Grafana, and test them against the meters of the code | accepted | Accepted 2026-11-30 in WP1.11 |
| [0045](0045-container-and-infrastructure-rules-of-the-security-auditor.md) | Check Dockerfiles, Compose files, Kubernetes manifests, and Terraform in the security auditor, with rules that read the files as written | accepted | Accepted 2026-12-01 in WP1.12 |
| [0046](0046-content-rules-of-the-blast-radius-evaluator.md) | Read the content of a change in the blast-radius evaluator to find a destructive migration and a breaking contract change | accepted | Accepted 2026-12-01 in WP1.12 |
| [0047](0047-test-plan-evaluator-skill.md) | Make the test-plan evaluator a read-only wrapper of governance trace and blast-radius, with no new command | accepted | Accepted 2026-12-01 in WP1.12 |
| [0048](0048-seed-through-the-api-and-scripted-labs.md) | Seed demonstration data through the API with dev seed, and run each lab from a script that its page includes | accepted | Accepted 2026-12-01 in WP1.13 |
| [0049](0049-end-the-coverage-exemption-of-the-api-assembly.md) | End the coverage exemption of the API assembly and keep every threshold | accepted | Accepted 2026-12-12 in WP1.13 |
| [0050](0050-settings-as-code-prepared-for-the-maintainer.md) | Prepare the required checks, the contract-phase label, and the auditor code owners as reviewed files, and leave the apply step to the maintainer | accepted | Accepted 2026-12-12 in WP1.13 |
| [0051](0051-github-pages-publication.md) | Publish the documentation site to GitHub Pages from master with a work-in-progress banner, and keep the one write permission in the deploy job | accepted | Accepted 2026-12-12 in WP1.13 |
| [0052](0052-release-notes-with-git-cliff.md) | Write the release notes with git-cliff from a digest-pinned image, and correct a message by a preprocessor | accepted | Accepted 2026-12-12 in WP1.13 |

The evidence behind these decisions is in the [research records](../research/README.md). The plan that ties them together is
[the implementation plan](../plans/implementation-plan.md).
