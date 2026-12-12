---
title: "ADR-0050: Prepare the required checks, the contract-phase label, and the auditor code owners as reviewed files, and leave the apply step to the maintainer"
description: "Make the 14 jobs of the ci, docs, and governance workflows that run on every pull request the required checks of both rulesets, add the label migration:contract-phase, and add the two auditors and their tests to CODEOWNERS, as file changes that a pull request reviews, with tests that keep the files in step with the workflows and the blast-radius map, and with no change to GitHub until the maintainer applies them."
status: accepted
date: 2026-12-12
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [github-rulesets, governance-auditor, github-actions]
related-adrs: ["0003", "0007", "0021", "0023", "0046"]
evidence:
  - governance/github/rulesets/master.json
  - governance/github/rulesets/phase.json
  - governance/github/labels.json
  - .github/CODEOWNERS
  - governance/policies/blast-radius-map.yaml
  - tests/Governance.Auditor.Tests/RulesetRequiredCheckTests.cs
  - docs/testing/evidence/2026-12-12-settings-pages-and-notes-run.md
  - docs/testing/evidence/2026-12-12-applied-settings-run.md
  - governance/github/snapshot.json
---

# ADR-0050: Prepare the required checks, the contract-phase label, and the auditor code owners as reviewed files, and leave the apply step to the maintainer

## Context and problem statement

Three decisions have waited since Phase 1 began, and each is a setting of the repository (checked 2026-12-12):

- The rulesets require three checks, **Markdown style**, **Internal links**, and **Secret scan (full history)**. The plan says that both auditors are required from WP1.2 on ([plan section 5.3](../plans/implementation-plan.md)), but the jobs of `ci` and `governance`, and four of the jobs of `docs`, run on every pull request and no ruleset requires them. `REQ-CI-002` stays `in_progress` for that reason ([ADR-0021](0021-governance-auditor-cli.md)).
- [Plan section 8.10](../plans/implementation-plan.md) and [ADR-0046](0046-content-rules-of-the-blast-radius-evaluator.md) tell a destructive migration to carry the label `migration:contract-phase`, and `governance/github/labels.json` does not hold it.
- The auditors audit every pull request, including a pull request that changes them, and `CODEOWNERS` does not cover `tools/Governance.Auditor` or `tools/Documentation.Auditor` (risk R20, [ADR-0021](0021-governance-auditor-cli.md), [ADR-0023](0023-documentation-auditor.md)).

Each decision changes what GitHub enforces, and the maintainer takes it. A repository file that nobody applies changes nothing live, and a setting that GitHub holds and no file records drifts. [AGENTS.md](../../AGENTS.md) forbids a settings change without explicit approval.

## Decision drivers

- A change to a setting is a reviewed diff first, and a live change second ([the settings record](../governance/github-settings.md)).
- A required check that no job reports blocks every merge, and a job that no ruleset requires can fail without stopping one, so the two lists must agree and a test must say so.
- A path-filtered workflow cannot be required, because its jobs do not run on every pull request. A nightly job never runs on one.
- The live check names and the integration id come from the live settings, and not from memory.
- Nothing is applied from a session, and `governance github-sync --apply` refuses to run in GitHub Actions.

## Considered options

1. Prepare the three changes as file changes in one pull request, with tests, and leave the apply step to the maintainer (chosen).
2. Apply the changes live from the session with `gh api` and `github-sync --apply`, and record them afterwards.
3. Require only the two auditors and leave the other jobs optional.
4. Add the files for the rulesets and the label, and leave CODEOWNERS for the retrospective.

## Decision outcome

Chosen option: **prepare the files, test them, and leave the apply step to the maintainer**, because the files are what a pull request can review and the live settings are what only the maintainer may change.

- **Required checks.** Both rulesets require the 14 jobs of the three workflows that run on every pull request, named exactly as the live checks report them (read from the check runs of pull request 62 on 2026-12-12, all from the GitHub Actions app, integration id 15368): `Markdown style`, `Internal links`, `Secret scan (full history)`, `Spelling`, `Diagrams`, `Documentation site`, `Documentation auditor`, `Build and test`, `Script tests`, `Contract lint`, `Format verification`, `License gate`, `Conventional Commit title`, and `Governance auditors`. The first three were required already. `External links` is left out because it runs nightly, and the `Dev Container onboarding` job is left out because its workflow runs only for the paths that the Dev Container uses ([ADR-0025](0025-dev-command-and-dev-container.md)).
- **The label.** `governance/github/labels.json` holds `migration:contract-phase`. `governance github-sync` creates it, and a test shows that the label that the blast-radius map names is in the set.
- **Code owners.** `.github/CODEOWNERS` covers `/tools/Governance.Auditor/`, `/tools/Documentation.Auditor/`, and the two test projects of the auditors. Their policies are under `/governance/`, which was covered. The blast-radius map asks for the review `codeowners` for the same paths, because a test requires every code owner path to be covered by a rule that asks for the review. A new rule covers the two test projects, since a deleted test weakens an auditor as much as a changed rule.
- **Tests.** `RulesetRequiredCheckTests` fails when a ruleset requires a check that no job reports, when a job of the three workflows that runs on a pull request is not required, when the two rulesets differ, or when the label set lacks the label.
- **The apply step.** None of this changes GitHub until the maintainer applies it. A merge of the files into the phase branch changes nothing live, and a merge into `master` changes only what `CODEOWNERS` means, because GitHub reads that file from the branch that a pull request targets. The commands are in [the settings record](../governance/github-settings.md), and `governance github-sync` prints the label and the Issues that it would change as a dry run.

### Consequences

- Good: the three decisions are reviewed files with tests, and the maintainer's step is one list of commands.
- Good: `REQ-CI-002` has its last open item named, and it closes when the rulesets are applied.
- Good: a new job that a later work package adds to the three workflows fails the test until a ruleset requires it, so the list cannot go stale.
- Bad: every required check needs a workflow run on a pull request, so a workflow outage blocks every merge, and the `Dev Container onboarding` job is not protected by a required check. Mitigation: the owner bypass for pull requests exists and is recorded, and the job runs weekly.
- Bad: the files are ahead of GitHub until the owner applies them, so a reader can mistake them for the live state. Mitigation: the settings record says `prepared, not applied`, and `snapshot.json` stays the capture of the live values until the apply step re-exports it.
- Bad: a pull request that changes an auditor or its tests needs the owner's review, so the solo maintainer bypasses the code owner rule for each one (the bypass is recorded by GitHub). That is the cost of the control that R20 asks for.
- Neutral: `governance github-sync` does not read rulesets, so the live rulesets are still compared by hand with `gh api` (the settings record lists the commands).

### Confirmation

- `RulesetRequiredCheckTests` and `BlastRadiusTests` (every code owner path is covered by a rule that asks for the review) pass in the Linux SDK image.
- `governance github-sync` as a dry run lists the label as the one thing it would create ([the record of 2026-12-12](../testing/evidence/2026-12-12-settings-pages-and-notes-run.md)).
- After the apply step, `gh api repos/RostomOhannessian/full-ci-cd-pipeline/rulesets` shows the 14 contexts, and a pull request of the next phase shows each of them. The maintainer records the date in [the settings record](../governance/github-settings.md).

Execution record (WP1.13, 2026-12-12): the maintainer approved the apply step, and the coordinating session ran it and read each result back with `gh api` ([the record](../testing/evidence/2026-12-12-applied-settings-run.md)).

- **The rulesets.** Both live rulesets (24472816 `master protection` and 24472817 `phase branch protection`) now require the 14 checks, each from the GitHub Actions app (integration id 15368). `rules/branches/master` and `rules/branches/phase%2F1-api-core` report 14 checks, and strictness, code owner review, thread resolution, the bypass actor (the admin role, `pull_request` mode), and every other field are unchanged.
- **A finding that changed the way of applying.** The input files `master.json` and `phase.json` omitted two fields of the `pull_request` rule that the live rulesets have, `required_reviewers` (an empty list) and `require_extra_approval_for_unattributed_changes` (true). A `PUT` replaces the whole ruleset, so a `PUT` of the prepared files would have dropped the second field without any error, and the Phase 0 `snapshot.json` already held both. The coordinating session therefore sent the live JSON with only the list of required checks replaced. This record's pull request adds both fields to both files, so each file equals its live ruleset field by field, and a `PUT` of a file is safe. `RulesetRequiredCheckTests` asserts that the two fields are in both files.
- **The label and the Issues.** `governance github-sync --apply` created the label `migration:contract-phase` and closed Issues 2 to 14, 24, and 25, which are the completed work packages. A dry run now reports `GitHub already matches the repository.`, and Issue 15 stays open until the phase exits. The command offers no way to apply only the label, so the 15 closures came with it, as the dry run of 2026-12-12 had said.
- **`snapshot.json`.** It was re-exported from the live state on 2026-12-12 and compared field by field with `gh api` (repository, security, Actions, immutable releases, and both rulesets). It holds no token, no key, and no email address.
- **Not applied.** The `CODEOWNERS` entries take effect when the file reaches `master`, because GitHub reads it from the branch that a pull request targets, and GitHub Pages stays off until the maintainer enables it ([ADR-0051](0051-github-pages-publication.md)).

## Pros and cons of the options

### Prepare the files and leave the apply step to the maintainer

- Good: reviewable, tested, and no live change from a session.
- Bad: two steps, and the live state lags.

### Apply the changes from the session

- Good: one step.
- Bad: a settings change without the maintainer's approval, which the repository rules forbid, and a required check that is wrong blocks every merge until someone repairs it.

### Require only the two auditors

- Good: the smallest change, and it completes the plan's sentence on the auditors.
- Bad: the build, the tests, the format, the license gate, and the documentation checks could fail and still merge.

### Leave CODEOWNERS for later

- Good: no review burden on the auditor pull requests.
- Bad: risk R20 stays open for another phase, and the auditors keep checking the pull requests that change them without a person reading the change.

## Revisit when

- A job is added to or renamed in `ci`, `docs`, or `governance`. The test fails and says which.
- The `Dev Container onboarding` workflow stops using path filters, which makes it required too.
- A second maintainer joins, which turns the code owner entries into a real review and ends the bypass.
- Code scanning (WP2.3), the image jobs (WP2.2 to WP2.5), or the policy checks (WP3.6) arrive, and each adds required checks.

## Further reading

- [GitHub settings record](../governance/github-settings.md): the commands and the evidence.
- [REST API endpoints for rules](https://docs.github.com/en/rest/repos/rules): the repository ruleset endpoints that the commands in the settings record call, with the required status checks and the bypass actors (checked 2026-12-12).
- [About code owners](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/about-code-owners): how GitHub reads the file (checked 2026-12-12).
