---
title: "GitHub Pages"
description: "GitHub's static site hosting, which publishes the documentation site from master with the pages workflow, under a work-in-progress banner, with the only write permission of the publication in one deploy job."
audience: [learners, contributors]
tier: B
tools: [github-pages, docfx, github-actions]
introduced: "phase-1"
prerequisites: ["A clone of the repository", "The GitHub CLI, signed in, for steps 1 and 2", "curl, for step 3", "Docker, or the .NET SDK that global.json pins, for step 4"]
estimated-time: "20 minutes"
last-verified: 2026-12-13
verified-against: { github-pages: "n/a" }
owner: "@RostomOhannessian"
---

# GitHub Pages

## Overview

The documentation of this repository is code, and a site that nobody can open teaches nobody. GitHub Pages is the static hosting service of GitHub: it takes the files of a build and serves them at a web address, with HTTPS (checked 2026-12-13 in [What is GitHub Pages?](https://docs.github.com/en/pages/getting-started-with-github-pages/what-is-github-pages)). This repository uses it to publish the DocFX site, and nothing else. Four ideas are enough to read the setup:

| Idea | What it means here |
| --- | --- |
| Project site | The address is `https://rostomohannessian.github.io/full-ci-cd-pipeline/`, one site for the repository. The links of the site are relative, so the sub-path does not matter |
| Publishing source | A repository setting. The value here is GitHub Actions, which means that a workflow builds the site and uploads it, and no branch holds the files |
| Artifact and deployment | The `build` job uploads the folder `_site` as a Pages artifact with `actions/upload-pages-artifact`, and the `deploy` job publishes it with `actions/deploy-pages` |
| The `github-pages` environment | The deploy job runs in it. A custom branch policy lets only `master` deploy to it |

The workflow is [.github/workflows/pages.yml](../../../.github/workflows/pages.yml) ([ADR-0051](../../adr/0051-github-pages-publication.md)). It runs for a push to `master` and by hand, never for a pull request. The `build` job reads the contents and nothing else, and it runs the same commands as the `Documentation site` job of the `docs` workflow, so a page that built in the pull request builds here. The `deploy` job is the only job of the repository with `pages: write` and `id-token: write`, and it runs only from `master`.
Every page of the site shows a banner that says the project is built in phases, and that a page that names a later phase describes planned work. A template layer adds it (`docs/_template`), and it comes off at the `v1.0.0` launch.

The site has been live since 2026-12-12. The maintainer set the source to GitHub Actions and restricted the environment to `master` before the merge of the phase pull request, and the merge push ran the first deployment (run 49037679503), which succeeded ([the settings record](../../governance/github-settings.md#github-pages)). Every later push to `master` deploys again.

## Decision rationale

[Plan section 11.3](../../plans/implementation-plan.md) and [ADR-0005](../../adr/0005-documentation-system.md) publish the documentation to GitHub Pages from the Phase 1 exit, and [ADR-0051](../../adr/0051-github-pages-publication.md) records the design. The alternatives were another hosting service, which adds an account and a credential to the repository, and a `gh-pages` branch, which needs a workflow to push to a second branch with a write token on the contents.

| Criterion | What was found |
| --- | --- |
| License | A GitHub service, so the inventory records `service` |
| Availability | Pages is available for public repositories on GitHub Free (checked 2026-12-13 in [GitHub Pages limits](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits)). A private repository on that plan has no Pages, which is one reason the repository became public ([ADR-0002](../../adr/0002-repository-visibility-and-capability-strategy.md)) |
| Limits | A published site may be at most 1 GB, a deployment times out after 10 minutes, and the soft bandwidth limit is 100 GB a month. The soft limit of 10 builds an hour does not apply to a site that a custom workflow builds (all checked 2026-12-13). The site is 54 MB, and the build takes minutes |
| Cost | None for a public repository |
| Trade-off | The site is a copy of every repository file that the build does not exclude, so a file that must not be public must not be in the repository. The banner is a script, so a reader who blocks scripts sees none, and the README says the same thing in text ([ADR-0051](../../adr/0051-github-pages-publication.md)) |

Pages is a repository setting that a workflow cannot make. The maintainer takes the two settings, and the workflow fails its deploy job and publishes nothing until they exist. The usage terms of Pages forbid a business or a store (checked 2026-12-13), which a documentation site for a learning project is not.

## Setup tutorial

**Prerequisites:** a clone of the repository. Steps 1 and 2 need the GitHub CLI signed in, and step 3 needs curl. Step 4 needs Docker, or the .NET SDK that `global.json` pins. Nothing here changes a setting. The steps check what is live. Enabling Pages again, or changing the environment, is the maintainer's decision ([the settings record](../../governance/github-settings.md#github-pages)).

1. Read how Pages is set up.

   ```bash illustrative
   gh api repos/RostomOhannessian/full-ci-cd-pipeline/pages --jq '{build_type, https_enforced, html_url}'
   ```

   Expected output (checked 2026-12-13): the source is a workflow, HTTPS is enforced, and the address is the one above.

   ```text
   {"build_type":"workflow","html_url":"https://rostomohannessian.github.io/full-ci-cd-pipeline/","https_enforced":true}
   ```

2. Read the branches that may deploy.

   ```bash illustrative
   gh api repos/RostomOhannessian/full-ci-cd-pipeline/environments/github-pages/deployment-branch-policies --jq '.branch_policies[].name'
   ```

   Expected output (checked 2026-12-13): the one branch that the policy names.

   ```text
   master
   ```

3. Request the site, and the script that adds the banner.

   ```bash illustrative
   curl -sI https://rostomohannessian.github.io/full-ci-cd-pipeline/ | head -n 1
   curl -s https://rostomohannessian.github.io/full-ci-cd-pipeline/public/main.js | grep -c wip-banner
   ```

   Expected output (checked 2026-12-13): the status line (curl prints `HTTP/2 200` when it speaks HTTP/2), and one line of the script that names the banner. The static HTML of a page has no banner, because the script adds it when the page starts.

   ```text
   HTTP/1.1 200 OK
   1
   ```

4. Build the site that the workflow publishes, with the commands that the `build` job runs. Restore the solution and the local tools first, because DocFX builds the API reference from the projects under `src`.

   ```bash illustrative
   dotnet restore ProductCatalog.slnx --locked-mode
   dotnet tool restore
   pwsh -NoProfile -File tools/ci/Invoke-DocFx.ps1 -Command metadata
   pwsh -NoProfile -File tools/ci/Invoke-DocFx.ps1 -Command build
   grep -c wip-banner _site/public/main.js
   ```

   Expected output (checked 2026-12-13): both DocFX commands pass with no warning, and the script is in the folder that the workflow uploads. On a host without the pinned SDK, run the same commands in the Linux SDK image of the `mutation` service ([AGENTS.md](../../../AGENTS.md)).

   ```text
   DocFX metadata passed.
   DocFX build passed.
   1
   ```

5. Publish a change. A push to `master` runs the workflow, so merge the pull request, then read the run.

   ```bash illustrative
   gh run list --workflow pages.yml --limit 1
   ```

   Expected output: a run on `master` with the event `push`, and the conclusion `success` once the `build` and `deploy` jobs finish. `gh workflow run pages.yml --ref <branch>` runs the build job from a branch by hand, and the `deploy` job is skipped there, because it needs `master`.

**Cleanup:** step 4 leaves the folders `_site` and `.docfx`, which Git ignores. Delete them before the working-tree secret scan, because the build output holds copies of repository files and triggers false findings. Nothing else was created.

## Further research

- [What is GitHub Pages?](https://docs.github.com/en/pages/getting-started-with-github-pages/what-is-github-pages): the kinds of site, the address of a project site, and what Pages logs (checked 2026-12-13)
- [GitHub Pages limits](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits): who can use Pages, the size, time, and bandwidth limits, and the usage terms (checked 2026-12-13)
- [Using custom workflows with GitHub Pages](https://docs.github.com/en/pages/getting-started-with-github-pages/using-custom-workflows-with-github-pages): the upload and deploy actions, the permissions, and the environment that a deploy job needs (checked 2026-12-13)
- [actions/deploy-pages](https://github.com/actions/deploy-pages): the action of the deploy job, with its requirements (checked 2026-12-13)
- [ADR-0051](../../adr/0051-github-pages-publication.md): why the workflow, the permissions, and the banner are built this way
