---
title: "ADR-0045: Check Dockerfiles, Compose files, Kubernetes manifests, and Terraform in the security auditor, with rules that read the files as written"
description: "Add eight rules to governance security that read Dockerfiles, Compose files, manifests, and Terraform from the globs of the policy, prove them on fixtures because the files they protect are planned for Phase 2 and Phase 3, and keep every exception in the policy with a reason."
status: accepted
date: 2026-12-01
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [governance-auditor, yamldotnet, docker-compose, terraform, trivy, kyverno]
related-adrs: ["0004", "0020", "0021", "0025", "0034"]
evidence:
  - governance/policies/security-policy.yaml
  - tools/Governance.Auditor/Security/ContainerRules.cs
  - tools/Governance.Auditor/Security/TerraformRules.cs
  - tools/Governance.Auditor/Security/HclFile.cs
  - tools/Governance.Auditor/Security/ContainerFiles.cs
  - tests/Governance.Auditor.Tests/ContainerRuleTests.cs
  - tests/Governance.Auditor.Tests/ContainerParsingTests.cs
  - docs/testing/evidence/2026-12-01-container-rules-run.md
---

# ADR-0045: Check Dockerfiles, Compose files, Kubernetes manifests, and Terraform in the security auditor, with rules that read the files as written

## Context and problem statement

[ADR-0021](0021-governance-auditor-cli.md) built the security auditor around workflows and left the Dockerfile, infrastructure, and manifest
rules to WP1.12, and the plan names the same controls in several places: every image pinned by digest ([plan section 8.13](../plans/implementation-plan.md)),
no secret outside the broker (section 8.8), least privilege at runtime (section 9), the Pod Security `restricted` profile and requests and limits for
a workload that Argo CD deploys (section 8.12 and the manifest rules of the repository), and Terraform that pins its version and its providers.
The requirements are `REQ-CI-002` (every pull request runs the auditors), `REQ-SEC-001`, and `REQ-SEC-007`.

The files that most of these rules protect do not exist yet. The API image arrives in WP2.1, Terraform in WP3.1, the Kyverno policy in WP3.6, and the
manifests of `k8s/` in WP3.8 (all planned, checked 2026-12-01). Three real inputs exist today: [the Dev Container Dockerfile](../../.devcontainer/Dockerfile),
[compose.yaml](../../compose.yaml), and [the lint compose file](../../tools/lint/compose.yaml). A rule that is written when its first file arrives
is written under review pressure and proven on one file, so the rules are written now and proven on fixtures that pass and fixtures that fail.
The facts that shaped the design (checked 2026-12-01):

- `tools/lint/compose.yaml` uses a YAML anchor and a merge key (`secrets: &gitleaks` and `<<: *gitleaks`), and the shared YAML reader of the auditor refuses
  anchors, because an alias can multiply a small file into a huge tree ([ADR-0021](0021-governance-auditor-cli.md)).
- The `linux-tests` service mounts the Docker socket, which [ADR-0034](0034-integration-test-database-strategy-and-linux-run.md) and the threat model review as the one exception.
  `compose.yaml` and the lint compose file also bind-mount paths of the repository, such as `./identity/keycloak/...` and `../..`.
- The Dev Container Dockerfile sets no `USER`, because its base image provides the non-root user `vscode` and the container runs the tools as that user
  ([ADR-0025](0025-dev-command-and-dev-container.md)).
- No HCL parser is a dependency of the repository, and a new package goes through [ADR-0020](0020-dependency-intake-controls.md).

## Decision drivers

- A rule is proven by a file that passes and a file that fails, and a rule that reads no file must still be proven (REQ-CI-002).
- The rules read the policy, so a list or an exception is a reviewed change to `governance/policies/security-policy.yaml`, and no exception hides in code.
- The repository passes its own rules as it is. An exception that it needs is written in the policy with its reason, and a rule is never weakened.
- No new linked dependency.
- Hostile input is the normal case, because a pull request controls what the auditor reads.

## Considered options

1. Add the rules to the security auditor, read the files with what the tool already references, and write the exceptions in the policy (chosen).
2. Wait for the files, and write each rule in the work package that adds its first file.
3. Rely on third-party scanners only, which are Trivy for misconfigurations, tflint for Terraform, and Kyverno at admission.

## Decision outcome

Chosen option: **the rules in the security auditor, with fixtures now**, because it is the only option that gives a pull request the same offline answer on
every machine today, in the same command and with the same exit codes as the workflow rules, and because the repository already has three files for them to read.

The design:

- **Eight rules.** `container-parse` reports a Compose file, manifest, or Terraform file that cannot be read, because a rule that skips a file silently is
  worse than no rule. `image-pinning` requires a digest and refuses the tag `latest` in a Dockerfile `FROM`, a Compose `image`, and a manifest `image`, and a stage that starts from an
  earlier stage or from `scratch` passes. `container-user` requires a non-root `USER` in the final stage (it follows a stage that starts from an earlier stage) and
  `runAsNonRoot: true` in a workload. `container-privileges` refuses privileged mode and the namespaces of the host. `host-mounts` refuses a bind mount of a path outside the repository,
  of the Docker socket, and a `hostPath` volume. `plaintext-secret` refuses a literal value under a secret name in a Dockerfile `ENV` or `ARG`, a Compose environment
  or build argument, a container environment, a Terraform attribute or default, and a static Kubernetes `Secret`. `manifest-hardening` requires requests and limits for CPU and memory, `allowPrivilegeEscalation: false`, `drop: [ALL]`,
  and a seccomp profile. `terraform-pinning` requires `required_version` and a committed lock file for a stack, and a version constraint with an upper bound for a provider and a registry
  module, and a commit or a version tag for a module from Git.
- **The policy is the list.** The `containers` section holds the globs that name the files, the secret names, and the two exceptions below. It is required, so a policy that
  lost the section is refused and no rule can pass by reading nothing.
- **Two exceptions, each with a reason.** `.devcontainer/Dockerfile` may set no `USER` (ADR-0025), and the service `linux-tests` of `tools/lint/compose.yaml` may mount
  `/var/run/docker.sock` (ADR-0034). An exception names the file, the service, and the source exactly, so it covers nothing else.
- **A path inside the repository is not a host path.** Git holds it, so a relative bind mount that stays inside the repository passes. An absolute path, a home path, a variable (which the auditor cannot resolve), and a relative path that climbs above the root of the repository are host paths.
- **No new package.** A Dockerfile is read line by line. A Compose file and a manifest are read by the YAML reader, which gains an opt-in for aliases and merge keys with a limit of 50,000 nodes, and the default is
  unchanged, so the status file, the policies, and the workflows still refuse an anchor. Terraform is read by a small scanner that finds blocks, attributes, strings, heredocs, and comments, and reports a file that it cannot read.
- **The rules read files as written.** They resolve no variable, no Kustomize overlay, no Helm chart, and no Terraform module. The deeper checks stay where the plan puts them: the image tests of WP2.1, Trivy IaC and
  tflint in Phase 3 (WP3.1), and Kyverno at admission (WP3.6).

### Consequences

- Good: a Dockerfile, a manifest, or a Terraform stack that arrives in a later work package meets rules that already have tests, and a pull request that adds a privileged container fails the `governance` job and not a review that nobody remembers.
- Good: the exceptions of the repository are two lines of a reviewed policy file, each with its reason, and a test shows that they are the only thing that lets the repository pass.
- Bad: the rules are a floor and not a scanner. A manifest that Kustomize builds from a base and a patch is read as two files, so a setting that a patch adds is reported on the base. Mitigation: the plan keeps Kyverno and
  Trivy, and the first overlay of WP3.8 will show whether a rule needs to read a rendered form.
- Bad: the Terraform scanner is code that the project maintains, and it is not a full HCL parser. Mitigation: it reports a file that it cannot read, a value that it cannot read as a structure is skipped and not guessed, and tests cover each construct it reads (heredocs, comments, interpolations, one-line objects, and for expressions).
- Bad: the alias opt-in widens the YAML reader for the container files. Mitigation: the opt-in is a parameter that only the Compose reader passes, and a test shows that the node limit stops an alias bomb.
- Neutral: the rules for `k8s/` and `infra/` pass today because no file exists, which the policy comment says. Every rule has a failing fixture, so a pass is not an absence of a test.

### Confirmation

- **WP1.12** delivers the rules, the policy, and the tests: each rule against a conforming and a violating file, the readers against what they accept and refuse, the policy against a missing reason, a bad pattern, and a missing section, and the real repository against every rule with its two exceptions.
- The `governance` workflow already runs `governance security` on every pull request with a read-only token, so the new rules need no new permission, and a finding exits 1 and an unreadable policy exits 2.
- **WP2.1** adds the API Dockerfile, and `image-pinning` and `container-user` read it from the day it exists. **WP3.1** and **WP3.8** do the same for Terraform and the manifests.

## Pros and cons of the options

### The rules in the security auditor, with fixtures now

- Good: one engine, one policy, one set of tests, and an answer on a laptop in a second.
- Bad: the project maintains the readers.

### Wait for the files

- Good: each rule meets a real file first.
- Bad: the rule is written late, the plan row is not met, and a first Dockerfile or manifest has no gate on the day it is added.

### Third-party scanners only

- Good: maintained by others, with a large rule set.
- Bad: none of them knows the exceptions of this repository, they run later in the plan (Phase 2 and Phase 3), and several need a container image or the network, so they cannot be the offline check of a pull request today.

## Revisit when

- A rendered form of the manifests (Kustomize output) exists in CI, which could be the input of the manifest rules.
- A permissively licensed HCL parser with no extra dependencies passes the intake of ADR-0020, which could replace the scanner.
- A new exception is needed. It is a change to the policy with a reason and an ADR note, and the second exception of the same kind is a sign to change the rule.
- Trivy IaC, tflint, or Kyverno cover a rule completely, which could retire it.

## Further reading

- [Pod Security Standards: the restricted profile](https://kubernetes.io/docs/concepts/security/pod-security-standards/#restricted): the settings that `manifest-hardening` follows (checked 2026-12-01)
- [Compose file reference: volumes](https://docs.docker.com/reference/compose-file/services/#volumes): the short and the long syntax that `host-mounts` reads (checked 2026-12-01)
- [Terraform: version constraints](https://developer.hashicorp.com/terraform/language/expressions/version-constraints): the operators that `terraform-pinning` reads (checked 2026-12-01)
