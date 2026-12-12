---
title: "ADR-0051: Publish the documentation site to GitHub Pages from master with a work-in-progress banner, and keep the one write permission in the deploy job"
description: "Publish the DocFX site with a pages workflow that builds with no write scope, deploys from master only in a job that holds pages and id-token write access, and shows a banner on every page through a template layer, and leave enabling Pages and restricting the environment to the maintainer."
status: accepted
date: 2026-12-12
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [github-pages, docfx, github-actions]
related-adrs: ["0002", "0003", "0023", "0050"]
evidence:
  - .github/workflows/pages.yml
  - docs/_template/public/main.js
  - docfx.json
  - governance/policies/security-policy.yaml
  - tests/Documentation.Auditor.Tests/PagesWorkflowTests.cs
  - docs/testing/evidence/2026-12-12-settings-pages-and-notes-run.md
---

# ADR-0051: Publish the documentation site to GitHub Pages from master with a work-in-progress banner, and keep the one write permission in the deploy job

## Context and problem statement

The plan publishes the documentation site to GitHub Pages from `master` at the Phase 1 exit, under a banner that says the project is work in progress ([plan sections 5.2 and 11.3](../plans/implementation-plan.md), `REQ-DOC-007`, [ADR-0002](0002-repository-visibility-and-capability-strategy.md)). Until now the `docs` workflow built the site on every pull request and kept it as an artifact for seven days (checked 2026-12-12). The preview is not published, and the site has no banner.

Publishing creates a public path from the repository to a web address, and it needs two write permissions that no other job holds. The security auditor rejects a write scope unless the policy names the workflow, the job, the scope, and a reason ([ADR-0021](0021-governance-auditor-cli.md)).

## Decision drivers

- Publish only from `master`, only after a build that the pull request checks already proved, and never from the code of a pull request.
- Hold `pages: write` and `id-token: write` in one job, and nothing else with a write scope.
- Pin every action by commit SHA, drop the checkout credentials, bound every job, and use no secret.
- Make the banner part of the site build, so a page cannot be published without it.
- Enabling Pages and restricting its environment are settings, and the maintainer takes them ([ADR-0050](0050-settings-as-code-prepared-for-the-maintainer.md)).

## Considered options

1. A `pages` workflow with a build job and a deploy job, the banner through a DocFX template layer (chosen).
2. Add the publication to the `docs` workflow as one more job.
3. Publish from a branch such as `gh-pages`.
4. Add the banner by rewriting the built HTML in the workflow.

## Decision outcome

Chosen option: **a separate `pages` workflow with a template layer for the banner**, because a workflow of its own keeps the `docs` workflow read-only (`REQ-SEC-007`), and a template layer is the way that the modern template of DocFX expects a site to be customized.

- **Trigger.** A push to `master` and `workflow_dispatch`. No pull request trigger, no `pull_request_target`, and no schedule. The deploy job also checks `github.ref == 'refs/heads/master'`, so a manual run from another branch builds the site and stops.
- **Permissions.** `permissions: {}` at the top. The `build` job holds `contents: read`. The `deploy` job holds `pages: write` and `id-token: write`, and the policy names both with their reasons. No job holds a secret.
- **Actions.** `actions/checkout` and `actions/setup-dotnet` as the `docs` workflow pins them, and `actions/upload-pages-artifact` v5.0.0 and `actions/deploy-pages` v5.0.1, each by commit SHA (all four are GitHub-owned, and the SHAs were read from the tags of the repositories on 2026-12-12). `actions/configure-pages` is not used, because the site is static and its links are relative.
- **Build.** The same commands as the `Documentation site` job: a locked restore, `Invoke-DocFx.ps1 -Command metadata`, and `-Command build`, with warnings as errors. The `_site` folder is the artifact.
- **Banner.** `docfx.json` adds the template layer `docs/_template` after `default` and `modern`. Its `public/main.js` adds a banner to the top of every page when the page starts, and its `public/main.css` styles it. The banner says that the project is built in phases and that a page that names a later phase describes planned work. It comes off at the `v1.0.0` launch.
- **Environment.** The deploy job uses the environment `github-pages`, which the Pages action requires. The maintainer enables Pages with the source GitHub Actions and restricts the deployment branches of that environment to `master`. Until then the deploy job fails and publishes nothing.
- **Tests.** `PagesWorkflowTests` fail when the triggers, the permissions, the pins, the `master` condition, the build commands, or the banner change, and the security auditor reads the workflow on every pull request.

### Consequences

- Good: the site is public from the first merge to `master` after the maintainer enables Pages, and every page carries the banner.
- Good: the `docs` workflow keeps its read-only jobs, and the one publishing job has a reason for each of its two scopes.
- Good: a page that builds in the pull request job builds here, because both run the same script.
- Bad: the site is a copy of every repository file that the build does not exclude, so a file that must not be public must not be in the repository. Mitigation: the repository is public, gitleaks and the `secret-patterns` rule scan it, and the threat model lists the row.
- Bad: the banner is a script. A reader who blocks scripts sees no banner. Mitigation: the README and the first page of the site say that the project is work in progress too.
- Bad: the first deployment after the maintainer enables Pages is untested here, because no session can enable Pages or run the workflow from `master`. Mitigation: the build job runs from any branch by hand (`workflow_dispatch`), and the first run on `master` is the proof that [the settings record](../governance/github-settings.md) asks the maintainer to record.
- Neutral: Pages shows the site at `https://rostomohannessian.github.io/full-ci-cd-pipeline/`. The links of the site are relative, so the sub-path does not matter.

### Confirmation

- `PagesWorkflowTests` pass in the Linux SDK image, and `governance security` passes with the two entries of the policy.
- A DocFX build in the same image wrote `_site/public/main.js` with the banner and `_site/public/main.css` with its style, and the build reports no warning.
- After the maintainer enables Pages, the first run of the workflow on `master` deploys, and the page at the address above shows the banner. The maintainer records the date in the settings record, and `REQ-DOC-007` is still `in_progress` for the portfolio assets of WP4.7 and the launch.

### Execution record (2026-12-12)

The maintainer approved the two settings on 2026-12-12, and the order mattered: the workflow runs on every push to `master`, so enabling Pages after the merge would have made the first run fail. The `github-pages` environment was created first, with a custom branch policy that allows `master` only, and Pages was enabled second with the source GitHub Actions. The merge commit of the phase pull request (`2bf42a3`) then pushed to `master` and ran the workflow (run 49037679503): the build job and the deploy job succeeded, the address answered HTTP 200, and a browser showed the banner as the first element of the page. The consequences above hold: the banner is a script, so the static HTML of a page does not contain it (the template of DocFX loads `public/main.js` after its own script). The record of the settings is in [the settings record](../governance/github-settings.md). `REQ-DOC-007` stays `in_progress` for the manual mode and for the portfolio assets of WP4.7 and the launch.

## Pros and cons of the options

### A separate pages workflow with a template layer

- Good: least privilege, a clear trigger, and a banner that the build cannot skip.
- Bad: a second workflow and a template folder to maintain.

### One more job in the docs workflow

- Good: one file.
- Bad: the `docs` workflow would trigger on pull requests and hold a write permission in the same file, and its path to `master` would be harder to audit.

### A `gh-pages` branch

- Good: no Pages workflow permissions.
- Bad: a second long-lived branch that a job must push to with a token, which is a write token on contents.

### Rewrite the built HTML

- Good: no template layer.
- Bad: a script that edits generated files, which breaks when the template changes, and a banner that is not part of the build.

## Revisit when

- The `v1.0.0` launch removes the banner and starts versioned snapshots of the site ([plan section 11.3](../plans/implementation-plan.md)).
- The preview of a pull request is published to Pages, which would need a trusted workflow of its own.
- GitHub changes the permissions that the Pages actions need.

## Further reading

- [Using custom workflows with GitHub Pages](https://docs.github.com/en/pages/getting-started-with-github-pages/using-custom-workflows-with-github-pages): the build, the artifact, and the deploy job (checked 2026-12-12).
- [actions/deploy-pages](https://github.com/actions/deploy-pages): the permissions and the environment that the action needs (checked 2026-12-12).
- [DocFX modern template](https://dotnet.github.io/docfx/docs/template.html): custom template layers and `main.js` (checked 2026-12-12).
