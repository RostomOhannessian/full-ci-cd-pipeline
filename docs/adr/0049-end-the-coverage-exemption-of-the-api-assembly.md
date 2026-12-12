---
title: "ADR-0049: End the coverage exemption of the API assembly and keep every threshold"
description: "Remove the Catalog.Api exemption from the coverage policy because the API tests now measure the assembly, keep every number of plan section 10.4, and add no per-assembly threshold for the API, the infrastructure, or the cross-cutting assembly."
status: accepted
date: 2026-12-12
decision-makers: ["@RostomOhannessian"]
supersedes: []
superseded-by: []
tools: [ms-code-coverage]
related-adrs: ["0018", "0034", "0042"]
evidence:
  - governance/policies/coverage-thresholds.json
  - tools/ci/CoverageThresholds.psm1
  - tools/ci/CoverageThresholds.Tests.ps1
  - docs/testing/evidence/2026-12-12-phase-1-test-plan-run.md
---

# ADR-0049: End the coverage exemption of the API assembly and keep every threshold

## Context and problem statement

`governance/policies/coverage-thresholds.json` held one exemption: the composition root `Catalog.Api` had "no coverage data" because the architecture tests analyze it without loading it, and the exemption was to end in WP1.10, "when the API integration tests cover it".
[Plan section 10.4](../plans/implementation-plan.md) says that thresholds change only through an ADR, and `docs/testing/strategy.md` still says that the composition root is exempt until WP1.10 (checked 2026-12-12).

WP1.10 delivered the API tests, which start the real host, so the assembly is measured now. The full suite in the pinned Linux SDK image with coverage gave these line rates (2,521 tests, checked 2026-12-12):

| Assembly | Lines covered | Rate |
| --- | --- | --- |
| Catalog.Api | 1,226 of 1,272 | 96.38 percent |
| Catalog.Infrastructure | 1,186 of 1,224 | 96.90 percent |
| Catalog.CrossCutting | 453 of 460 | 98.48 percent |
| Catalog.Application | 433 of 435 | 99.54 percent |
| Catalog.Domain | 271 of 272 | 99.63 percent |

The exemption only applies to an assembly that has code and no coverage data, so it no longer does anything. It still says that the API is not measured, which is false, and a reader of the policy would believe it.

## Decision drivers

- A policy file must not make a claim that the tests contradict.
- No threshold may go down, and a number changes only through an ADR.
- The plan names thresholds for the Domain (90 percent of lines), the Application (85 percent of lines), both for branches (80 percent), and the solution (80 percent of lines). It names none for the other assemblies.
- A threshold that is added now is a decision about the next phases, when the Api, Infrastructure, and CrossCutting assemblies grow.

## Considered options

1. Remove the exemption and change no number (chosen).
2. Remove the exemption and add a line threshold of 85 percent for `Catalog.Api`, `Catalog.Infrastructure`, and `Catalog.CrossCutting`.
3. Keep the exemption until the plan names a threshold for the API.

## Decision outcome

Chosen option: **remove the exemption and change no number**, because it makes the policy true and lowers nothing.

- The `exemptions` list is empty. The mechanism stays in `tools/ci/CoverageThresholds.psm1`, which a Pester test exercises, so a later work package can name an exemption with its reason and the work package that ends it.
- The API, Infrastructure, and CrossCutting assemblies are inside the solution threshold of 80 percent of lines, because the solution threshold counts every `Catalog.*` assembly. An assembly that has code and no coverage data still fails the gate.
- No per-assembly threshold is added. Option 2 is a ratchet that the plan does not name. It is cheap to add later, and the work package that owns the quality gates of the launch (WP4.8) is the place to decide it with the figures of that day.

### Consequences

- Good: the policy and `docs/testing/strategy.md` say what the gate does.
- Good: nothing can pass that failed before, and nothing fails that passed before. The gate prints the same table as in the run of 2026-12-01.
- Bad: the API, Infrastructure, and CrossCutting assemblies can lose coverage down to the solution threshold before a gate notices, because the solution rate is dominated by the larger assemblies. Mitigation: they sit at 96 to 98 percent today, and the retrospective of Phase 1 lists the ratchet as an open decision.
- Neutral: the architecture tests still analyze assemblies without loading them. That is unrelated to coverage.

### Confirmation

- `pwsh -NoProfile -File tools/ci/Test-CoverageThresholds.ps1 -CoverageFile 'TestResults/*.cobertura.xml'` passes after the full suite in the Linux image, with the same five rows as before (the record of 2026-12-12 holds the output).
- The 18 Pester tests of `tools/ci/CoverageThresholds.Tests.ps1` still pass, including the test of an exemption.

## Pros and cons of the options

### Remove the exemption and change no number

- Good: a true policy with no new decision.
- Bad: no floor for the three assemblies that the plan does not name.

### Remove the exemption and add per-assembly thresholds

- Good: a floor for every assembly with logic.
- Bad: an invented number, and a script change, because a per-assembly entry needs `branch`, which the script reads without a default.

### Keep the exemption

- Good: no change.
- Bad: a policy that says "not measured" about a measured assembly.

## Revisit when

- A coverage drop in an unnamed assembly escapes the solution threshold.
- The launch work package (WP4.8) decides the quality gates of `v1.0.0`.

## Further reading

- [ADR-0018](0018-test-stack-and-quality-gates.md): the test stack and the first thresholds.
- [The testing strategy](../testing/strategy.md): how the numbers are enforced.
