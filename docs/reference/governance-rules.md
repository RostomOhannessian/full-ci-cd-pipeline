---
title: "Governance auditor rules"
description: "The rules of governance security and governance blast-radius: what each rule checks, which policy file holds its list, how a finding looks, which exit code it gives, and how to add or change a rule."
audience: [learners, contributors, maintainers]
type: reference
tools: [governance-auditor]
last-verified: 2026-12-01
owner: "@RostomOhannessian"
---

# Governance auditor rules

`governance security` and `governance blast-radius` are the two auditors that run on every pull request in [the `governance` workflow](../../.github/workflows/governance.yml)
([ADR-0021](../adr/0021-governance-auditor-cli.md)). They are deterministic and offline: they read the repository and the Git state, print findings with a rule ID, a file, and a message,
and never read the network, the clock, or a secret. This page lists the rules, the policy file that holds each list, and what to do about a finding.

## How the auditors answer

| Exit code | Meaning |
| --- | --- |
| 0 | Every rule passed. Warnings are printed and do not fail the check. |
| 1 | A rule found an error. Do not merge. |
| 2 | The tool could not run, for example because a policy file is missing or is not valid. |

A finding reads `error [rule-id] path:line: message`. A message never shows a secret value or a personal email address.

```bash illustrative
dotnet run --project tools/Governance.Auditor -- security
dotnet run --project tools/Governance.Auditor -- security --rule image-pinning --rule host-mounts
dotnet run --project tools/Governance.Auditor -- security --base origin/phase/1-api-core
```

## Security rules

The rules live in [tools/Governance.Auditor/Security](../../tools/Governance.Auditor/Security/SecurityAuditor.cs), and the policy is
[governance/policies/security-policy.yaml](../../governance/policies/security-policy.yaml). The rule `--rule` names a rule, and an unknown name is an error, so a typo cannot skip a check.

| Rule | What it checks | Policy section |
| --- | --- | --- |
| `secret-patterns` | Text that has the shape of a credential, in any file | `secret-patterns`, `secret-scan` |
| `workflow-parse` | A workflow that cannot be read | none |
| `workflow-permissions` | A read-only top-level token, explicit job permissions, and a reasoned entry for every write scope | `workflows` |
| `action-pinning` | Every action and image pinned to a commit or a digest | none |
| `workflow-secrets` | No secret except the platform token | `workflows` |
| `checkout-credentials` | `persist-credentials: false` on every checkout | none |
| `pull-request-target` | No `pull_request_target` without a reason | `workflows` |
| `workflow-limits` | A timeout on every job and a retention on every artifact | none |
| `license-policy` | The license allow-list, the forbidden packages, and the lock files | `licenses` |
| `commit-identity` | Noreply emails in the pull request range | `commit-identity` |
| `container-parse` | A Compose file, manifest, or Terraform file that cannot be read | `containers` |
| `image-pinning` | A digest and no `latest` tag in a Dockerfile, a Compose file, and a manifest | `containers` |
| `container-user` | A non-root `USER` in the last stage, and `runAsNonRoot: true` in a workload | `containers` |
| `container-privileges` | No privileged mode and no namespace of the host | `containers` |
| `host-mounts` | No host path, no Docker socket, and no `hostPath` volume | `containers` |
| `plaintext-secret` | No literal secret in a Dockerfile, a Compose file, a manifest, or Terraform | `containers` |
| `manifest-hardening` | Requests and limits, no privilege escalation, no capabilities, and a seccomp profile | `containers` |
| `terraform-pinning` | A pinned Terraform version, providers, and modules, and a committed lock file for a stack | `containers` |

## Container, manifest, and Terraform rules

[ADR-0045](../adr/0045-container-and-infrastructure-rules-of-the-security-auditor.md) records why these eight rules exist and how they read files. The files that most of them protect are planned: the API image in
WP2.1, Terraform in WP3.1, Kyverno policy in WP3.6, and the manifests of `k8s/` in WP3.8. Until then the tests prove each rule on a file that passes and a file that fails, and the rules read the three real inputs of
the repository: [the Dev Container Dockerfile](../../.devcontainer/Dockerfile), [compose.yaml](../../compose.yaml), and [the lint compose file](../../tools/lint/compose.yaml).

The `containers` section of the policy names the files by glob, so a rule that finds no file passes:

| Key | Files |
| --- | --- |
| `dockerfiles` | `Dockerfile`, `Dockerfile.*`, `*.Dockerfile`, and `Containerfile`, at any depth |
| `compose-files` | `compose.yaml`, `compose.*.yaml`, and `docker-compose.yaml`, with the `.yml` forms |
| `manifests` | The YAML files under `k8s/` |
| `terraform` | The `.tf` and `.tfvars` files under `infra/` |
| `terraform-stacks` | The directories that are stacks and need a lock file |

### What each rule accepts

- **`image-pinning`.** The reference ends in `@sha256:` and 64 hexadecimal characters, and its tag is not `latest`. A stage that starts from an earlier stage or from `scratch` passes, and a `FROM ${NAME}` reads the default of the `ARG` before the first `FROM`.
- **`container-user`.** The last `USER` of the final stage is not `root` or `0`. A stage that starts from an earlier stage inherits its user. A variable such as `$APP_UID` passes. A workload sets `runAsNonRoot: true` in the container or in the pod, and no `runAsUser: 0`.
- **`container-privileges`.** No `privileged: true`, and no `network_mode`, `pid`, `ipc`, `uts`, or `userns_mode` of `host` in Compose. No `hostNetwork`, `hostPID`, `hostIPC`, or privileged container in a manifest.
- **`host-mounts`.** A named volume, an anonymous volume, and a relative path that stays inside the repository pass. An absolute path, `~`, a variable, a drive path, a relative path that climbs above the root, the Docker socket, and a `hostPath` volume fail unless the policy names the file, the service, and the source.
- **`plaintext-secret`.** A name that matches `secret-names` (`password`, `token`, `api-key`, and the others in the policy) with a value that someone typed in. A reference such as `${NAME}`, a name that ends in `_FILE`, a flag, a number, and a URL without credentials are not literals. A Terraform variable with a secret name needs `sensitive = true` and no literal default. A static Kubernetes `Secret` fails, because credentials come from the secret broker.
- **`manifest-hardening`.** Requests and limits for `cpu` and `memory`, `allowPrivilegeEscalation: false`, `capabilities.drop` with `ALL`, and `seccompProfile.type` of `RuntimeDefault` or `Localhost` in the container or in the pod. Init containers are checked like containers.
- **`terraform-pinning`.** A provider or a registry module has a version constraint with an upper bound (`~>`, an exact version, or a `<` clause), and `>=` alone fails. A module from Git has `?ref=` with a commit or a version tag. A module in the repository, named by a relative path, needs none. A stack sets `required_version` and has a `.terraform.lock.hcl` next to its files.

### Exceptions

An exception is an entry in the policy with a reason. There are two today.

| Entry | File | Reason |
| --- | --- | --- |
| `allowed-root-users` | `.devcontainer/Dockerfile` | The Dev Container is a developer tool, and its base image provides the non-root user `vscode` ([ADR-0025](../adr/0025-dev-command-and-dev-container.md)). |
| `allowed-host-mounts` | `tools/lint/compose.yaml`, service `linux-tests`, source `/var/run/docker.sock` | Testcontainers starts SQL Server through the socket, for a developer machine only ([ADR-0034](../adr/0034-integration-test-database-strategy-and-linux-run.md)). |

An entry covers exactly the file, service, and source that it names. A test removes both entries and shows that the repository then fails the two rules, so nothing else is letting it pass.

### What the rules do not do

They read each file as written. They resolve no variable, no Kustomize overlay, no Helm chart, and no Terraform module, and they do not replace Trivy, tflint, or Kyverno, which the plan adds in later phases.

## Blast-radius rules

`governance blast-radius` answers two questions about a change: which layers, jobs, documents, and reviews it needs, from the paths and the map, and what it does, from its files
([ADR-0046](../adr/0046-content-rules-of-the-blast-radius-evaluator.md)). The policy is [governance/policies/blast-radius-map.yaml](../../governance/policies/blast-radius-map.yaml): the `rules` map paths, and `content-rules` holds the lists of the two rules that read the files.

```bash illustrative
dotnet run --project tools/Governance.Auditor -- blast-radius --base origin/phase/1-api-core
dotnet run --project tools/Governance.Auditor -- blast-radius --path src/Catalog.Infrastructure/Persistence/Migrations/20261201120000_DropNotes.cs --json
```

Without `--base`, a list of paths and `--all-files` read the working tree and have no base, so a rule that compares two versions of a file says that it cannot.
A path that no rule covers gets the strict fallback and a warning. An error of a content rule exits 1, and a tool error exits 2.

| Rule | What it checks | Result |
| --- | --- | --- |
| `destructive-migration` | The `Up` method of each migration that the change adds or changes | An error, or a warning when an ADR or a runbook of the change names the migration. It raises the flag `migration-destructive` and the review `migration-contract-phase` |
| `contract-breaking` | Each authored OpenAPI contract that the change touches, against its base | A warning, with the flag `contract-breaking` and the reviews `contract-review` and `breaking-change`. A contract that cannot be read is an error |

### What `destructive-migration` finds

The policy names the operations of the migration builder, and the code judges the narrowing.

- **Dropped or renamed.** `DropTable`, `DropColumn`, `RenameTable`, and `RenameColumn`. A dropped index or a dropped and re-created primary key is not one of them.
- **Narrowed.** An `AlterColumn` that changes a type to one that is not a widening (`nvarchar(256)` to `nvarchar(64)`, `bigint` to `int`, `nvarchar` to `varchar`), shortens the length or the precision, turns a nullable column into NOT NULL, removes Unicode, or states a new type without the old one. A wider type, a longer length, and a change of the collation alone pass.
- **New NOT NULL column.** An `AddColumn` that is not nullable and has no `defaultValue`, `defaultValueSql`, `computedColumnSql`, or row version. A column of a table that the same migration creates is exempt.
- **Raw SQL.** A `Sql` call that matches a pattern of the policy (`DROP TABLE`, `DROP COLUMN`, `sp_rename`, `TRUNCATE TABLE`, `ALTER COLUMN`, and `DELETE FROM`), because the tool cannot judge it.
- **Only `Up`.** `Down` is never run in a deployment, so it is not read. Comments and strings are hidden before the scan. A call with positional arguments that the tool cannot judge is reported, and not passed. An operation that a helper method builds is not seen, so the review of the migration still matters.

A change to a migration that already had an operation does not report that operation again, and a deleted migration is skipped. The two migrations of this repository are expand steps, and the tests judge them so.

### The record of a contract step

A destructive migration is a contract step of the expand and contract policy (plan section 8.10, [the migration runbook](../runbooks/database-migration.md)). The change must hold an ADR or a runbook file whose text names the migration by its identifier or its class,
for example `20261201120000_DropNotes`. With one, the finding is a warning. The label `migration:contract-phase` and the code owner review stay with the maintainer, because the offline tool cannot see them (the label does not exist in `governance/github/labels.json` yet).

### What `contract-breaking` finds

A removed path, operation, successful response, request body type, property, or schema, a changed `type` or `format`, a lost `enum` value, a new required property, parameter, or request body, and a parameter that became required.
It ignores descriptions, examples, and extensions, and it cannot tell a request schema from a response schema, so it may flag a safe change. oasdiff in the conformance job is the authority.

### Documents and test-plan evidence

The output lists the documents that a change owes, from the `docs` of each rule and the `docs-catalog` of the map. `test-plan` asks for tests that carry a requirement ID, an entry in `docs/testing/evidence.yaml` for proof that no test can carry, and a run of `governance trace`. `contract-docs` names `docs/reference/api-contract.md` and `docs/reference/error-catalog.md`.
A test fails when a catalog text names a file that does not exist, and when a workflow with a path filter has a path that does not require every job of that workflow in the map (the Dev Container job is the case that WP1.9 missed). A second test checks the other direction: it fails when a path that the map requires a job of a workflow for is not in the `pull_request` or `push` filter, when a path of the filter is named by no rule that requires a job of that workflow, and when a filter does not list its own workflow file (the case of retrospective item 15, [ADR-0046](../adr/0046-content-rules-of-the-blast-radius-evaluator.md), update of 2026-12-12).

## The skills that explain the auditors

Three repository skills run these commands and explain the answer: `/advanced-security-auditor` for `governance security`, `/blast-radius-evaluator` for `governance blast-radius`, and `/test-plan-evaluator` for `governance trace --check` and the documents that
`blast-radius` lists. They hold no write scope, and the tests run each command over a fixture and compare the output with a reviewed file ([AI skills governance](../governance/ai-skills.md)).

## Change a rule or a policy

1. Write the test first: a conforming file that passes and a violating file that fails, in `tests/Governance.Auditor.Tests`, tagged with the requirement it protects.
2. Change the rule in `tools/Governance.Auditor` and the list in `governance/policies`. A rule reads its policy and never holds a list of its own, and a policy change that loosens a gate needs a decision record.
3. Run the golden tests, read the diff of any reviewed output, and update it only by running the tool.
4. An auditor change needs a close human read, because the auditor cannot vouch for a change to itself. The blast-radius flag `auditor-change` says so.
