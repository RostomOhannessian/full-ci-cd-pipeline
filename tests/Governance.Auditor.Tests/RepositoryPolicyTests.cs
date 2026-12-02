using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Governance.Auditor.BlastRadius;
using Governance.Auditor.Cli;
using Governance.Auditor.Documents;
using Governance.Auditor.Security;
using Governance.Auditor.Tests.Support;
using Governance.Auditor.Trace;
using Xunit;

namespace Governance.Auditor.Tests;

public sealed class GovernanceWorkflowTests
{
    private static readonly JsonObject Workflow = (JsonObject)YamlDocument.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, ".github", "workflows", "governance.yml")), "governance.yml")!;

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void The_workflow_runs_on_every_pull_request_to_master_and_phase_branches_with_no_path_filter()
    {
        var pullRequest = (JsonObject)Workflow["on"]!["pull_request"]!;
        var branches = ((JsonArray)pullRequest["branches"]!).Select(branch => (string)branch!).ToList();

        Assert.Equal(["master", "phase/**"], branches);
        Assert.False(pullRequest.ContainsKey("paths"), "A path filter would let a pull request skip the auditors.");
        Assert.False(pullRequest.ContainsKey("paths-ignore"), "A path filter would let a pull request skip the auditors.");
        Assert.False(((JsonObject)Workflow["on"]!).ContainsKey("pull_request_target"));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void The_workflow_also_runs_on_master_and_by_hand()
    {
        var on = (JsonObject)Workflow["on"]!;

        Assert.Equal("master", (string?)on["push"]!["branches"]![0]);
        Assert.True(on.ContainsKey("workflow_dispatch"));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void The_job_runs_every_auditor_and_checks_the_generated_pages()
    {
        var job = (JsonObject)Workflow["jobs"]!["governance"]!;
        var commands = string.Join('\n', ((JsonArray)job["steps"]!).OfType<JsonObject>().Select(step => (string?)step["run"] ?? string.Empty));

        Assert.Equal("Governance auditors", (string?)job["name"]);

        foreach (var expected in new[] { "status validate", "status render --check", "trace --check", "usage validate", "usage render --check", "security ", "blast-radius " })
        {
            Assert.Contains(expected, commands, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void The_security_auditor_gets_the_commit_range_of_the_pull_request_through_environment_variables_only()
    {
        var steps = ((JsonArray)Workflow["jobs"]!["governance"]!["steps"]!).OfType<JsonObject>().ToList();
        var security = steps.Single(step => ((string?)step["run"] ?? string.Empty).Contains("security ", StringComparison.Ordinal));

        Assert.Contains("github.event.pull_request.base.sha", (string?)security["env"]!["BASE_SHA"], StringComparison.Ordinal);
        Assert.Contains("github.event.pull_request.head.sha", (string?)security["env"]!["HEAD_SHA"], StringComparison.Ordinal);
        Assert.DoesNotContain("${{", (string?)security["run"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void The_job_publishes_one_output_per_selectable_job_in_the_blast_radius_map()
    {
        var outputs = ((JsonObject)Workflow["jobs"]!["governance"]!["outputs"]!).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
        var map = BlastRadiusMap.Load(RealRepository.Files);

        foreach (var job in map.Jobs.Keys)
        {
            Assert.Contains($"run-{job}", outputs);
        }

        foreach (var summary in new[] { "layers", "areas", "jobs", "docs", "reviews", "flags" })
        {
            Assert.Contains(summary, outputs);
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void The_job_has_an_explicit_timeout_and_the_workflow_cancels_superseded_runs()
    {
        var job = (JsonObject)Workflow["jobs"]!["governance"]!;

        Assert.Equal(15L, (long?)job["timeout-minutes"]);
        Assert.True((bool?)Workflow["concurrency"]!["cancel-in-progress"]);
    }

    [Fact]
    [Trait("Requirement", "REQ-SEC-007")]
    public void The_workflow_holds_no_permission_by_default_and_the_job_only_reads_contents()
    {
        var job = (JsonObject)Workflow["jobs"]!["governance"]!;

        Assert.Empty((JsonObject)Workflow["permissions"]!);
        Assert.Equal("read", (string?)job["permissions"]!["contents"]);
        Assert.Single((JsonObject)job["permissions"]!);
    }

    [Fact]
    [Trait("Requirement", "REQ-SEC-002")]
    public void The_checkout_fetches_the_history_the_commit_check_needs_and_keeps_no_credentials()
    {
        var checkout = ((JsonArray)Workflow["jobs"]!["governance"]!["steps"]!).OfType<JsonObject>().First(step => ((string?)step["uses"] ?? string.Empty).StartsWith("actions/checkout@", StringComparison.Ordinal));

        Assert.Equal(0L, (long?)checkout["with"]!["fetch-depth"]);
        Assert.False((bool?)checkout["with"]!["persist-credentials"]);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void The_workflow_restores_the_auditor_from_its_lock_file()
    {
        var commands = ((JsonArray)Workflow["jobs"]!["governance"]!["steps"]!).OfType<JsonObject>().Select(step => (string?)step["run"] ?? string.Empty).ToList();

        Assert.Contains(commands, command => command.Contains("dotnet restore tools/Governance.Auditor/Governance.Auditor.csproj --locked-mode", StringComparison.Ordinal));
    }
}

public sealed class RepositoryPolicyTests
{
    private static string Read(string relativePath) => File.ReadAllText(Path.Combine(RealRepository.Root, relativePath)).ReplaceLineEndings("\n");

    [Fact]
    [Trait("Requirement", "REQ-GOV-004")]
    public void The_pull_request_template_carries_the_nine_items_of_the_definition_of_done()
    {
        var template = Read(".github/PULL_REQUEST_TEMPLATE.md");
        var items = Regex.Matches(template, @"^- \[ \] (?<text>.+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["text"].Value)
            .Take(9)
            .ToList();

        Assert.Equal(9, items.Count);

        foreach (var expected in new[] { "Required checks pass", "requirement IDs", "Documentation updated", "status.yaml", "CHANGELOG.md", "ADR", "Threat model", "Governance auditors", "Branch pushed" })
        {
            Assert.Contains(items, item => item.Contains(expected, StringComparison.Ordinal));
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-GOV-004")]
    public void The_pull_request_template_asks_for_the_squash_commit_message_before_the_definition_of_done()
    {
        var template = Read(".github/PULL_REQUEST_TEMPLATE.md");
        var start = template.IndexOf("## Squash commit message", StringComparison.Ordinal);

        Assert.StartsWith("<!-- markdownlint-disable MD041 -->", template, StringComparison.Ordinal);
        Assert.True(start >= 0, "The template has no 'Squash commit message' section.");
        Assert.True(start > template.IndexOf("## Work package", StringComparison.Ordinal), "The squash section must come after the work package section.");
        Assert.True(start < template.IndexOf("## Definition of Done", StringComparison.Ordinal), "The squash section must come before the Definition of Done.");

        var section = template[start..template.IndexOf("\n## ", start + 1, StringComparison.Ordinal)];

        foreach (var expected in new[] { "Subject", "Body", "Part of #", "Co-authored-by: Copilot App <223556219+Copilot@users.noreply.github.com>", "gh pr merge", "--subject", "--body", "CONTRIBUTING.md" })
        {
            Assert.Contains(expected, section, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-GOV-004")]
    public void The_contributing_guide_states_the_squash_commit_message_rule_that_the_template_and_the_prompts_point_to()
    {
        var guide = Read("CONTRIBUTING.md");
        var start = guide.IndexOf("### Squash commit message", StringComparison.Ordinal);

        Assert.True(start >= 0, "CONTRIBUTING.md has no 'Squash commit message' section.");

        var section = guide[start..guide.IndexOf("\n### ", start + 1, StringComparison.Ordinal)];

        foreach (var expected in new[]
        {
            "One logical change", "`docs(plan):`", "72 characters", "plan amendment", "the whole deliverable", "Short bullets", "Part of #", "Co-authored-by", "gh pr merge", "--squash", "--subject", "--body", "empty body", "git-cliff",
        })
        {
            Assert.Contains(expected, section, StringComparison.Ordinal);
        }
        Assert.Contains("CONTRIBUTING.md#squash-commit-message", Read("AGENTS.md"), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-GOV-004")]
    public void The_work_package_issue_form_asks_for_every_item_of_the_definition_of_ready()
    {
        var form = Read(".github/ISSUE_TEMPLATE/work-package.yml");

        foreach (var expected in new[] { "Work package ID", "Scope and non-goals", "Acceptance criteria", "Requirement IDs", "Planned tests", "Documentation deliverables", "Size", "Depends on" })
        {
            Assert.Contains($"label: {expected}", form, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-GOV-004")]
    public void The_plan_lists_the_same_nine_items_for_done_as_the_pull_request_template()
    {
        var plan = Read("docs/plans/implementation-plan.md");
        var done = plan[plan.IndexOf("**Done:**", StringComparison.Ordinal)..];
        var count = Regex.Count(done[..done.IndexOf("### 5.5", StringComparison.Ordinal)], @"^\d\. ", RegexOptions.Multiline, TimeSpan.FromSeconds(1));

        Assert.Equal(9, count);
    }

    [Theory]
    [Trait("Requirement", "REQ-GOV-007")]
    [InlineData("governance/github/rulesets/master.json")]
    [InlineData("governance/github/rulesets/phase.json")]
    public void Both_rulesets_require_pull_requests_and_forbid_force_pushes(string path)
    {
        var rules = RuleTypes(path);

        Assert.Contains("pull_request", rules);
        Assert.Contains("non_fast_forward", rules);
        Assert.Contains("required_status_checks", rules);
    }

    [Fact]
    [Trait("Requirement", "REQ-GOV-007")]
    public void The_master_ruleset_also_forbids_deletion_and_requires_code_owner_review()
    {
        var ruleset = JsonNode.Parse(Read("governance/github/rulesets/master.json"))!;
        var pullRequest = ((JsonArray)ruleset["rules"]!).Single(rule => (string?)rule!["type"] == "pull_request")!["parameters"]!;

        Assert.Contains("deletion", RuleTypes("governance/github/rulesets/master.json"));
        Assert.True((bool?)pullRequest["require_code_owner_review"]);
        Assert.Equal("active", (string?)ruleset["enforcement"]);
    }

    [Fact]
    [Trait("Requirement", "REQ-GOV-007")]
    public void The_repository_noreply_identity_in_agents_md_passes_the_commit_identity_policy()
    {
        var match = Regex.Match(Read("AGENTS.md"), @"`(?<email>\d+\+[A-Za-z0-9-]+@users\.noreply\.github\.com)`", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        var policy = SecurityPolicy.Load(RealRepository.Files);

        Assert.True(match.Success, "AGENTS.md should name the repository noreply identity.");
        Assert.Contains(policy.CommitIdentity.AllowedEmailPatterns, pattern => SafeRegex.Create(pattern, "policy").IsMatch(match.Groups["email"].Value));
    }

    [Theory]
    [Trait("Requirement", "REQ-GOV-007")]
    [InlineData("jane.doe@gmail.com")]
    [InlineData("jane@example.test")]
    [InlineData("jane@users.noreply.example.test")]
    [InlineData("noreply@example.test")]
    [InlineData("x@github.com")]
    public void A_personal_address_does_not_pass_the_commit_identity_policy(string email)
    {
        var policy = SecurityPolicy.Load(RealRepository.Files);

        Assert.DoesNotContain(policy.CommitIdentity.AllowedEmailPatterns, pattern => SafeRegex.Create(pattern, "policy").IsMatch(email));
    }

    private static IReadOnlyList<string> RuleTypes(string path) =>
        [.. ((JsonArray)JsonNode.Parse(Read(path))!["rules"]!).Select(rule => (string)rule!["type"]!)];
}

public sealed class SkillTests
{
    private static readonly string[] RequiredSections =
    [
        "Purpose", "Inputs", "Allowed tools", "Read and write scope", "Procedure", "Outputs", "Failure behavior", "Prompt-injection controls", "Examples",
    ];

    private static readonly string[] DocumentedFrontMatterKeys = ["name", "description", "license"];

    public static TheoryData<string> SkillNames => new() { "advanced-security-auditor", "blast-radius-evaluator", "session-boundary-advisor", "test-plan-evaluator" };

    public static TheoryData<string> AllSkillNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var directory in Directory.EnumerateDirectories(Path.Combine(RealRepository.Root, ".github", "skills")).Order(StringComparer.Ordinal))
            {
                data.Add(Path.GetFileName(directory));
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AllSkillNames))]
    [Trait("Requirement", "REQ-AI-002")]
    public void Every_skill_declares_only_documented_front_matter_and_names_itself_after_its_folder(string skill)
    {
        var (keys, text) = FrontMatter(skill);

        Assert.All(keys.Keys, key => Assert.Contains(key, DocumentedFrontMatterKeys));
        Assert.Equal(skill, keys["name"]);
        Assert.True(keys["description"].Length > 40, "A description tells the host when to use the skill.");
        Assert.Contains($"# ", text, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(AllSkillNames))]
    [Trait("Requirement", "REQ-AI-002")]
    public void Every_skill_declares_its_purpose_tools_scope_outputs_failure_behavior_and_injection_controls(string skill)
    {
        var headings = Headings(Body(skill));

        foreach (var section in RequiredSections)
        {
            Assert.Contains(section, headings);
        }
    }

    [Theory]
    [MemberData(nameof(SkillNames))]
    [Trait("Requirement", "REQ-AI-002")]
    public void A_cli_backed_skill_runs_a_command_that_exists_and_never_the_write_command(string skill)
    {
        var body = Body(skill);
        var subcommands = GovernanceCli.Build(new CliContext(TextWriter.Null, TextWriter.Null, new FakeProcessRunner(), _ => null)).Subcommands.Select(command => command.Name).ToList();
        var used = Regex.Matches(body, @"dotnet run --project tools/Governance\.Auditor -- (?<command>[a-z-]+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))
            .Select(match => match.Groups["command"].Value)
            .Distinct()
            .ToList();

        Assert.NotEmpty(used);
        Assert.All(used, command => Assert.Contains(command, subcommands));
        Assert.DoesNotContain("--apply", body, StringComparison.Ordinal);
        Assert.DoesNotContain("github-sync", body, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(SkillNames))]
    [Trait("Requirement", "REQ-AI-002")]
    public void A_cli_backed_skill_forbids_git_writes_and_edits_and_treats_inputs_as_untrusted(string skill)
    {
        var sections = Sections(Body(skill));

        Assert.Contains("No Git write commands", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("no edits", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("Write: nothing", sections["Read and write scope"], StringComparison.Ordinal);
        Assert.Contains("untrusted", sections["Prompt-injection controls"], StringComparison.Ordinal);
        Assert.Contains("write token", sections["Prompt-injection controls"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    public void The_security_skill_never_auto_fixes_secrets_and_the_blast_radius_skill_never_edits_the_map()
    {
        var security = Body("advanced-security-auditor");
        var blast = Body("blast-radius-evaluator");

        Assert.Contains("Never rewrite history yourself", security, StringComparison.Ordinal);
        Assert.Contains("you must not search for one", security, StringComparison.Ordinal);
        Assert.Contains("Never edit the map", blast, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(SkillNames))]
    [Trait("Requirement", "REQ-AI-002")]
    public void The_governance_skills_are_listed_as_existing_in_the_ai_skills_record(string skill)
    {
        var record = File.ReadAllText(Path.Combine(RealRepository.Root, "docs", "governance", "ai-skills.md")).ReplaceLineEndings("\n");
        var row = record.Split('\n').Single(line => line.Contains($"/{skill}`", StringComparison.Ordinal) && line.StartsWith('|'));

        Assert.Contains($"(../../.github/skills/{skill}/SKILL.md)", row, StringComparison.Ordinal);
        Assert.EndsWith("| exists |", row.TrimEnd(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    public async Task The_security_skill_fixture_gives_the_reviewed_output()
    {
        using var repository = SecuritySamples.RepositoryWithPolicy()
            .CopyFromRepository("governance/policies/license-policy.json")
            .CopyFromRepository("governance/policies/license-overrides.json")
            .CopyFromRepository("governance/policies/forbidden-packages.json")
            .Add(".github/workflows/violations.yml", File.ReadAllText(Golden.PathOf("skills/advanced-security-auditor/violations.yml")));

        var result = await CliRunner.RunAsync(repository, "security");

        Assert.Equal(1, result.ExitCode);
        Golden.AssertMatches(result.Output, "skills/advanced-security-auditor/expected-output.txt");
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task The_security_skill_fixture_gives_the_reviewed_output_for_container_manifest_and_terraform_files()
    {
        string[] rules = ["container-parse", "image-pinning", "container-user", "container-privileges", "host-mounts", "plaintext-secret", "manifest-hardening", "terraform-pinning"];
        const string Fixtures = "skills/advanced-security-auditor/";
        using var repository = SecuritySamples.RepositoryWithPolicy()
            .Add("Dockerfile", Golden.Read(Fixtures + "violations.dockerfile.txt"))
            .Add("compose.yaml", Golden.Read(Fixtures + "violations.compose.txt"))
            .Add("k8s/apps/catalog/base/deployment.yaml", Golden.Read(Fixtures + "violations.manifest.txt"))
            .Add("infra/terraform/stacks/kind/main.tf", Golden.Read(Fixtures + "violations.terraform.txt"));

        var result = await CliRunner.RunAsync(repository, ["security", .. rules.SelectMany(rule => new[] { "--rule", rule })]);

        Assert.Equal(1, result.ExitCode);
        Golden.AssertMatches(result.Output, Fixtures + "expected-container-output.txt");
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    public async Task The_blast_radius_skill_fixture_gives_the_reviewed_output()
    {
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path);
        var paths = Golden.Read("skills/blast-radius-evaluator/changed-paths.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = await CliRunner.RunAsync(repository, ["blast-radius", .. paths.SelectMany(path => new[] { "--path", path })]);

        Assert.Equal(0, result.ExitCode);
        Golden.AssertMatches(result.Output, "skills/blast-radius-evaluator/expected-output.txt");
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task The_blast_radius_skill_fixture_gives_the_reviewed_output_for_a_destructive_migration()
    {
        const string Migration = "src/Catalog.Infrastructure/Persistence/Migrations/20261201120000_DropNotes.cs";
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path).Add(Migration, Golden.Read("skills/blast-radius-evaluator/DropNotes.migration.txt"));

        var result = await CliRunner.RunAsync(repository, "blast-radius", "--path", Migration);

        Assert.Equal(1, result.ExitCode);
        Golden.AssertMatches(result.Output, "skills/blast-radius-evaluator/expected-destructive-output.txt");
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    public void The_test_plan_skill_runs_trace_only_with_check_and_never_edits_a_register_or_a_status()
    {
        var body = Body("test-plan-evaluator");
        var sections = Sections(body);
        var runs = Regex.Matches(body, @"-- trace(?<arguments>[^\n]*)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Select(match => match.Groups["arguments"].Value).ToList();

        Assert.NotEmpty(runs);
        Assert.All(runs, arguments => Assert.Contains("--check", arguments, StringComparison.Ordinal));
        Assert.Contains("Never run `governance trace` without `--check`", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("Never edit the register", sections["Read and write scope"], StringComparison.Ordinal);
        Assert.Contains("`status.yaml`", sections["Read and write scope"], StringComparison.Ordinal);
        Assert.Contains("never answer it by running `trace --all`", Flat(sections["Procedure"]), StringComparison.Ordinal);
        Assert.Contains("run the writing form of `trace`", sections["Failure behavior"], StringComparison.Ordinal);
        Assert.Contains("Never invent an ID", sections["Procedure"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    public async Task The_test_plan_skill_fixture_gives_the_reviewed_output_and_leaves_the_report_unchanged()
    {
        using var repository = TraceSamples.Repository(
            TraceSamples.RequirementsYaml(
                ("REQ-GOV-001", ["WP1.1"], "planned"),
                ("REQ-GOV-002", ["WP1.1"], "planned"),
                ("REQ-QUA-003", ["WP1.1"], "planned"),
                ("REQ-QUA-004", ["WP1.2"], "planned")),
            TraceSamples.EvidenceYaml(("REQ-GOV-002", "docs", "docs/evidence/first.md")))
            .Add("tests/Sample.Tests/Quality.cs", "[Trait(\"Requirement\", \"REQ-QUA-003\")]\n");
        await CliRunner.RunAsync(repository, "trace");
        var before = repository.Read(TraceFiles.ReportPath);

        var check = await CliRunner.RunAsync(repository, "trace", "--check");
        var all = await CliRunner.RunAsync(repository, "trace", "--check", "--all");

        Assert.Equal(1, check.ExitCode);
        Assert.Contains("REQ-GOV-001", check.Output, StringComparison.Ordinal);
        Assert.Equal(1, all.ExitCode);
        Assert.Equal(before, repository.Read(TraceFiles.ReportPath));
        Golden.AssertMatches(all.Output, "skills/test-plan-evaluator/expected-output.txt");
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    [Trait("Requirement", "REQ-AI-004")]
    public async Task The_session_boundary_skill_fixture_gives_the_reviewed_output_at_the_end_of_a_work_package()
    {
        using var repository = SessionSamples.Repository(Golden.Read("skills/session-boundary-advisor/status.yaml"));
        var git = SessionSamples.Git(branch: "wp/1.2-sample-feature", upstream: "origin/wp/1.2-sample-feature");

        var result = await CliRunner.RunAsync(repository, git, "session", "--moment", "end");

        Assert.Equal(0, result.ExitCode);
        Golden.AssertMatches(result.Output, "skills/session-boundary-advisor/expected-output.txt");
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-002")]
    [Trait("Requirement", "REQ-AI-004")]
    public async Task The_session_boundary_skill_fixture_gives_the_reviewed_output_when_the_handoff_is_open()
    {
        using var repository = SessionSamples.Repository(Golden.Read("skills/session-boundary-advisor/status.yaml"));
        var git = SessionSamples.Git(branch: "wp/1.2-sample-feature", upstream: "origin/wp/1.2-sample-feature", ahead: 2, changed: ["docs/project/status.yaml", "tests/SampleTests.cs"]);

        var result = await CliRunner.RunAsync(repository, git, "session", "--moment", "end");

        Assert.Equal(1, result.ExitCode);
        Golden.AssertMatches(result.Output, "skills/session-boundary-advisor/expected-output-finish-handoff.txt");
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-004")]
    public void The_session_boundary_skill_hands_over_the_prompt_unchanged_and_never_decides_the_advice()
    {
        var body = Body("session-boundary-advisor");
        var sections = Sections(body);

        foreach (var expected in new[] { "session --moment start", "session --moment end", "--context compacted", "--task pull-request", "--task bug-fix", "`continue`", "`fresh`", "`finish-handoff`", "`stop`" })
        {
            Assert.Contains(expected, body, StringComparison.Ordinal);
        }

        Assert.Contains("never decides it", sections["Purpose"], StringComparison.Ordinal);
        Assert.Contains("exactly as the command printed it", sections["Procedure"], StringComparison.Ordinal);
        Assert.Contains("hand out no kickoff prompt", sections["Failure behavior"], StringComparison.Ordinal);
        Assert.Contains("never guess `bug-fix`", sections["Inputs"], StringComparison.Ordinal);
        Assert.Contains("Never edit `governance/policies/session-policy.yaml`", sections["Read and write scope"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-004")]
    public void The_handoff_skill_ends_by_running_the_session_boundary_check_and_giving_the_maintainer_the_prompt()
    {
        var sections = Sections(Body("session-handoff"));

        Assert.Contains("session --moment end", sections["Procedure"], StringComparison.Ordinal);
        Assert.Contains("kickoff prompt", sections["Procedure"], StringComparison.Ordinal);
        Assert.Contains("--context compacted", sections["Procedure"], StringComparison.Ordinal);
        Assert.Contains("kickoff prompt", sections["Outputs"], StringComparison.Ordinal);
        Assert.Contains("governance session", sections["Allowed tools"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-005")]
    public void The_handoff_skill_records_the_usage_of_the_session_before_the_boundary_check()
    {
        var sections = Sections(Body("session-handoff"));
        var procedure = sections["Procedure"];

        Assert.Contains("/ai-usage-recorder", procedure, StringComparison.Ordinal);
        Assert.Contains("usage render", procedure, StringComparison.Ordinal);
        Assert.Contains("usage render --check", procedure, StringComparison.Ordinal);
        Assert.True(procedure.IndexOf("/ai-usage-recorder", StringComparison.Ordinal) < procedure.IndexOf("session --moment end", StringComparison.Ordinal), "The usage is recorded before the check that ends the session.");
        Assert.Contains("ai-usage-recorder", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("AI-USAGE.md` is written only through `governance usage render`", Flat(sections["Read and write scope"]), StringComparison.Ordinal);
        Assert.Contains("ai-usage.yaml", sections["Outputs"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-005")]
    public void The_usage_recorder_reads_the_store_writes_only_its_own_entries_and_never_stores_personal_data()
    {
        var body = Body("ai-usage-recorder");
        var sections = Sections(body);

        foreach (var expected in new[] { "assistant_usage_events", "GROUP BY model", "agent_id IS NULL", "input_tokens - cache_read_tokens - cache_write_tokens", "total_nano_aiu", "usage validate", "usage render", "usage estimate" })
        {
            Assert.Contains(expected, body, StringComparison.Ordinal);
        }

        Assert.Contains("read-only", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("No Git write commands", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("no write to the session store", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("Never edit or delete an older record, and never write a record of another session", sections["Read and write scope"], StringComparison.Ordinal);
        Assert.Contains("Never store prompt text", sections["Read and write scope"], StringComparison.Ordinal);
        Assert.Contains("Never guess a window", sections["Failure behavior"], StringComparison.Ordinal);
        Assert.Contains("never mark a guess `exact`", Flat(sections["Failure behavior"]), StringComparison.Ordinal);
        Assert.Contains("untrusted", sections["Prompt-injection controls"], StringComparison.Ordinal);
        Assert.Contains("write token", sections["Prompt-injection controls"], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-005")]
    public void The_usage_recorder_runs_only_usage_commands_that_exist_and_never_the_write_command()
    {
        var body = Body("ai-usage-recorder");
        var root = GovernanceCli.Build(new CliContext(TextWriter.Null, TextWriter.Null, new FakeProcessRunner(), _ => null));
        var usage = root.Subcommands.Single(command => command.Name == "usage").Subcommands.Select(command => command.Name).ToList();
        var used = Regex.Matches(body, @"dotnet run --project tools/Governance\.Auditor -- (?<command>[a-z-]+) (?<sub>[a-z-]+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))
            .Select(match => (Command: match.Groups["command"].Value, Sub: match.Groups["sub"].Value))
            .Distinct()
            .ToList();

        Assert.NotEmpty(used);
        Assert.All(used, pair => Assert.Equal("usage", pair.Command));
        Assert.All(used, pair => Assert.Contains(pair.Sub, usage));
        Assert.DoesNotContain("--apply", body, StringComparison.Ordinal);
        Assert.DoesNotContain("github-sync", body, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-005")]
    public void The_record_that_the_usage_recorder_shows_is_valid_against_the_ledger_schema_and_the_queries_name_every_field_of_it()
    {
        var body = Body("ai-usage-recorder");
        var example = Regex.Match(body, @"```yaml\n(?<block>.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).Groups["block"].Value;
        var lines = example.Split('\n').Where(line => line.Length > 0).ToList();
        var indent = lines.Min(line => line.Length - line.TrimStart().Length);
        var ledger = "schema-version: 1\nupdated: 2026-10-12\nrecords:\n" + string.Join('\n', lines.Select(line => "  " + line[indent..])) + "\n";

        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, "docs", "project", "ai-usage.schema.json")))!;
        var errors = JsonSchemaValidator.Create(schema, "ai-usage.schema.json").Validate(YamlDocument.Parse(ledger, "example"));

        Assert.Empty(errors);

        foreach (var column in new[] { "fresh_input_tokens", "cache_read_tokens", "cache_write_tokens", "output_tokens", "reasoning_tokens", "peak_context_tokens", "model_seconds", "request_multiplier", "user_turns", "compactions" })
        {
            Assert.Contains(column, body, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-005")]
    public void The_usage_recorder_reads_the_cloud_store_only_when_the_local_store_has_no_rows_and_stops_when_neither_store_has_any()
    {
        var body = Body("ai-usage-recorder");
        var sections = Sections(body);

        foreach (var expected in new[]
        {
            "type = 'assistant.usage'", "usage_initiator = 'sub-agent'", "session.compaction_complete", "usage_cost", "SELECT DISTINCT id, timestamp", "json_each(e.token_details_json)",
            "user_source NOT LIKE 'agent-%'", "session.idle", "model.model_call_success", "source: derived", "reasoning-effort: unknown",
        })
        {
            Assert.Contains(expected, body, StringComparison.Ordinal);
        }

        Assert.Contains("only when the local store has no rows for the session", Flat(sections["Procedure"]), StringComparison.Ordinal);
        Assert.Contains("the default source", Flat(sections["Allowed tools"]), StringComparison.Ordinal);
        Assert.Contains("read-only", sections["Allowed tools"], StringComparison.Ordinal);
        Assert.Contains("no write to the session store, local or cloud", Flat(sections["Allowed tools"]), StringComparison.Ordinal);
        Assert.Contains("Stop if neither store has rows for the session", Flat(sections["Failure behavior"]), StringComparison.Ordinal);
        Assert.Contains("Stop if the local store has no row of the same model, because a price is never guessed", Flat(sections["Failure behavior"]), StringComparison.Ordinal);
        Assert.Contains("a derived record is a floor", Flat(body), StringComparison.Ordinal);
        Assert.Contains("never claim that it is complete", Flat(body), StringComparison.Ordinal);
        Assert.Contains("Never write a record from memory", Flat(sections["Failure behavior"]), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-005")]
    public async Task The_derived_record_that_the_usage_recorder_shows_passes_the_ledger_schema_and_every_rule()
    {
        var blocks = Regex.Matches(Body("ai-usage-recorder"), @"```yaml\n(?<block>.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        Assert.True(blocks.Count >= 2, "The skill shows a derived record after the record that is read from the store.");

        var lines = blocks[1].Groups["block"].Value.Split('\n').Where(line => line.Length > 0).ToList();
        var indent = lines.Min(line => line.Length - line.TrimStart().Length);
        var record = string.Join('\n', lines.Select(line => "  " + line[indent..])).Replace("\"WP1.7\"", "\"WP1.1\"", StringComparison.Ordinal) + "\n";

        Assert.Contains("source: derived", record, StringComparison.Ordinal);

        using var repository = UsageSamples.Repository(UsageSamples.Ledger + record);
        var result = await CliRunner.RunAsync(repository, "usage", "validate");

        Assert.True(result.ExitCode == 0, result.Output + result.Error);
    }

    [Fact]
    [Trait("Requirement", "REQ-AI-005")]
    public void The_usage_recorder_is_listed_as_existing_in_the_ai_skills_record()
    {
        var record = File.ReadAllText(Path.Combine(RealRepository.Root, "docs", "governance", "ai-skills.md")).ReplaceLineEndings("\n");
        var row = record.Split('\n').Single(line => line.StartsWith("| [`/ai-usage-recorder`]", StringComparison.Ordinal));

        Assert.Contains("(../../.github/skills/ai-usage-recorder/SKILL.md)", row, StringComparison.Ordinal);
        Assert.EndsWith("| exists |", row.TrimEnd(), StringComparison.Ordinal);
    }

    private static string Body(string skill) => FrontMatter(skill).Text;

    private static string Flat(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static (Dictionary<string, string> Keys, string Text) FrontMatter(string skill)
    {
        var text = File.ReadAllText(Path.Combine(RealRepository.Root, ".github", "skills", skill, "SKILL.md")).ReplaceLineEndings("\n");
        Assert.StartsWith("---\n", text, StringComparison.Ordinal);

        var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        var keys = text[4..end].Split('\n').Select(line => line.Split(':', 2)).ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim(), StringComparer.Ordinal);

        return (keys, text[(end + 5)..]);
    }

    private static List<string> Headings(string body) =>
        [.. body.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)).Select(line => line[3..].Trim())];

    private static Dictionary<string, string> Sections(string body)
    {
        Dictionary<string, string> sections = new(StringComparer.Ordinal);
        string? current = null;

        foreach (var line in body.Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                current = line[3..].Trim();
                sections[current] = string.Empty;
            }
            else if (current is not null)
            {
                sections[current] += line + "\n";
            }
        }

        return sections;
    }
}
