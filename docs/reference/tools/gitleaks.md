---
title: "gitleaks"
description: "The secret scanner that checks the full Git history in CI and the working tree before every commit, from a digest-pinned container image."
audience: [learners, contributors]
tier: B
tools: [gitleaks, docker-compose, governance-auditor]
introduced: "phase-0"
prerequisites: ["Docker", "A clone of the repository"]
estimated-time: "10 minutes"
last-verified: 2026-12-01
verified-against: { gitleaks: "v8.30.1" }
owner: "@RostomOhannessian"
---

# gitleaks

## Overview

gitleaks looks for text that has the shape of a secret, such as a password, an API key, or a token, in Git history and in files. Three ideas cover its use here (checked 2026-12-01 in the [README](https://github.com/gitleaks/gitleaks)):

| Idea | What it means | Where it lives here |
| --- | --- | --- |
| Mode | `git` scans the patches of a repository, and `dir` scans the files of a folder | The services `secrets` (history) and `secrets-worktree` (working tree) in [tools/lint/compose.yaml](../../../tools/lint/compose.yaml) |
| Rule | A pattern for one kind of secret. The default rule set is the one that ships with gitleaks | [gitleaks-worktree.toml](../../../tools/lint/gitleaks-worktree.toml) keeps the default rules with `useDefault = true` |
| Redaction | `--redact` replaces the secret in the output, so a log never repeats it | Both services pass `--redact` |

The two services run the image `ghcr.io/gitleaks/gitleaks`, pinned by tag and digest, over a read-only mount of the repository. The job `Secret scan (full history)` in [docs.yml](../../../.github/workflows/docs.yml) runs `secrets` on every pull request after a checkout of the whole history, and it is one of the 14 required checks in [the master ruleset](../../../governance/github/rulesets/master.json) (checked 2026-12-12).
`dev test docs` runs `secrets-worktree` locally, because gitleaks does not read `.gitignore` and the scan must also see files that are not committed yet. That scan allows one path: the git-ignored `.env` that `dev bootstrap` writes with random local passwords. The history scan never reads that exception, so a committed `.env` still fails it ([ADR-0026](../../adr/0026-api-only-compose-stack-and-catalog-realm.md)).

## Decision rationale

[ADR-0013](../../adr/0013-shift-left-security-toolchain.md) names gitleaks, GitHub secret scanning, and push protection as the answer to "did a secret leak into source or history". That ADR is still `proposed`, and WP2.5 accepts it. The security auditor adds a few precise patterns of its own in [security-policy.yaml](../../../governance/policies/security-policy.yaml), and it never prints a value ([Governance.Auditor](governance-auditor.md)).

| Criterion | What was found |
| --- | --- |
| License | MIT (checked 2026-12-01 on the [repository](https://github.com/gitleaks/gitleaks)) |
| Maintenance | The image is pinned at v8.30.1, which GitHub marked as the latest release on 2026-12-01. The README says that gitleaks is feature complete, that future releases are security patches only, and that the maintainer is shifting focus to another project (checked 2026-12-01). ADR-0013 lists a maintained replacement as a reason to revisit the choice |
| Cost | A container image and no token. Dependabot proposes updates to the tag and the digest ([dependabot.yml](../../../.github/dependabot.yml)) |
| Trade-off | A scanner finds only what a rule matches. Push protection blocks a push before it reaches GitHub, and gitleaks finds what is already in history or in the working tree |

## Setup tutorial

**Prerequisites:** Docker, and a clone of the repository. Both scans mount the repository read-only and change nothing.

1. Scan the working tree before every commit. It also reads files that Git has not seen yet.

   ```bash illustrative
   docker compose -f tools/lint/compose.yaml run --rm secrets-worktree
   ```

   Expected output ends with these lines, and the size and time vary (checked 2026-12-01):

   ```text
   INF scanned ~337202167 bytes (337.20 MB) in 37.8s
   INF no leaks found
   ```

2. Scan the full history, as CI does.

   ```bash illustrative
   docker compose -f tools/lint/compose.yaml run --rm secrets
   ```

   Expected output ends with the number of commits that it scanned and `INF no leaks found`.

3. Read a finding. gitleaks exits with 1, and it prints the finding with the secret redacted, the rule ID, the file, the line, and the commit. Do not paste a secret into an issue or a log. Revoke the credential first, then remove it from the files. A secret that reached history also needs a rewrite of history, which needs the maintainer's approval, because the repository forbids force-pushes without it ([AGENTS.md](../../../AGENTS.md)).

**Cleanup:** nothing is left behind. `--rm` deletes the container.

## Further research

- [The gitleaks repository](https://github.com/gitleaks/gitleaks): the modes, the configuration file, the baseline, and the license (checked 2026-12-01)
- [Release v8.30.1](https://github.com/gitleaks/gitleaks/releases/tag/v8.30.1): the release that the image is pinned to (checked 2026-12-01)
- [Push protection](https://docs.github.com/en/code-security/concepts/secret-security/push-protection): GitHub's check that blocks a push that contains a secret (checked 2026-12-01)
- [ADR-0013](../../adr/0013-shift-left-security-toolchain.md): the layered security toolchain, and where gitleaks sits in it
