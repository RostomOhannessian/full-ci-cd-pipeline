---
title: "Docker Compose"
description: "The tool that runs the repository's pinned lint containers and the API-only stack of SQL Server, Valkey, Keycloak, and the telemetry stack from two Compose files."
audience: [learners, contributors]
tier: B
tools: [docker-compose, dev-command, gitleaks, lychee]
introduced: "phase-0"
prerequisites: ["Docker with the Compose plugin", "A clone of the repository"]
estimated-time: "15 minutes"
last-verified: 2026-12-01
verified-against: { docker-compose: "v5.6.0" }
owner: "@RostomOhannessian"
---

# Docker Compose

## Overview

Docker Compose describes a set of containers in one YAML file and runs them with one command (checked 2026-12-01 in the [Compose documentation](https://docs.docker.com/compose/)). A service names an image and says how to run it: ports, volumes, environment, a health check, and a memory limit. This repository has two Compose files with two jobs:

| File | Project | Job | How you run it |
| --- | --- | --- | --- |
| [tools/lint/compose.yaml](../../../tools/lint/compose.yaml) | `repo-lint` | One service for each check: Markdown, links, spelling, diagrams, secrets, and the contract lint. It also holds the `mutation` and `linux-tests` services, which are not checks | `docker compose -f tools/lint/compose.yaml run --rm <service>` |
| [compose.yaml](../../../compose.yaml) | `catalog` | The API-only stack: `sqlserver`, `valkey`, `keycloak`, and `otel-lgtm`, with disposable data | `dev compose up`, which runs `up --detach --wait --wait-timeout 300` |

Both files pin every image by tag and digest. The lint services mount the repository read-only, and the stack binds every port to `127.0.0.1`. The stack needs a `.env` file that `dev bootstrap` generates with random local secrets, so no credential is in the file. The static credentials are for Compose only, and Phase 3 replaces them with credentials that Vault delivers (plan section 8.8).
The stack uses inline `configs` for the Valkey ACL. `dev doctor` checks for Compose 2.23 or newer, and the Compose file reference dates the `content` source of a config to release 2.23.1 (checked 2026-12-01 in [the configs reference](https://docs.docker.com/reference/compose-file/configs/)).

## Decision rationale

[ADR-0026](../../adr/0026-api-only-compose-stack-and-catalog-realm.md) chooses Compose for the `api` resource profile, and [ADR-0019](../../adr/0019-resource-profiles-and-host-support.md) defines the profiles and holds Aspire back. The lint file exists so that a local result is the CI result.

| Criterion | What was found |
| --- | --- |
| License | Apache-2.0 (checked 2026-12-01 on the [repository](https://github.com/docker/compose)) |
| Maintenance | The inventory records v5.6.0. The Dev Container ran Compose 2.40.3 and Docker Desktop ran 5.5.1 on 2026-10-10, so the files only rely on features of 2.23 and later |
| Cost | The plugin comes with Docker Desktop and with the Dev Container, so a contributor installs nothing more |
| Trade-off | Compose runs on one host and does not schedule or heal. The Kubernetes platform covers that path in Phase 3. One service, `linux-tests`, mounts the Docker socket, which is root-equivalent on a Linux host. That is a reviewed exception for a developer machine ([ADR-0034](../../adr/0034-integration-test-database-strategy-and-linux-run.md)), and it never belongs in CI or in the stack |

## Setup tutorial

**Prerequisites:** Docker with the Compose plugin, and a clone of the repository. The commands run from the repository root.

1. Check the version. The output is one line that starts with `Docker Compose version` and names 2.23 or newer.

   ```bash illustrative
   docker compose version
   ```

2. List the services of the lint file.

   ```bash illustrative
   docker compose -f tools/lint/compose.yaml config --services
   ```

   Expected output is eleven lines, one service name each, in no fixed order: `contract-lint`, `external-links`, `linux-tests`, `secrets`, `secrets-worktree`, `contract-conformance`, `diagrams`, `links`, `markdownlint`, `mutation`, and `spelling` (checked 2026-12-01).

3. Run one check. `--rm` deletes the container when it exits. CI runs this step, which is a workflow step, so the lines below are YAML.

   [!code-bash[Lint Markdown](../../../.github/workflows/docs.yml#markdown)]

   Expected output ends with `Summary: 0 issues in 0 files`.

4. Start the API stack with the dev command, and prove it with the quick-start lab: [Lab 1](../../labs/quick-start-api-stack.md). The `devcontainer` workflow runs that lab end to end.

**Cleanup:** steps 1 to 3 leave nothing behind. The lab has its own cleanup, `dev lab 1 cleanup`, and `dev compose reset` deletes the data of the stack as well.

## Further research

- [Docker Compose documentation](https://docs.docker.com/compose/): the model, the commands, and the install guide (checked 2026-12-01)
- [Compose file reference](https://docs.docker.com/reference/compose-file/): services, configs, volumes, and health checks (checked 2026-12-01)
- [docker compose up](https://docs.docker.com/reference/cli/docker/compose/up/): the `--detach` and `--wait` flags that `dev compose up` uses (checked 2026-12-01)
- [The Compose repository](https://github.com/docker/compose): the source, the license, and the releases (checked 2026-12-01)
