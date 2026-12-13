using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Governance.Auditor.BlastRadius;
using Governance.Auditor.Common;
using Governance.Auditor.Documents;
using Governance.Auditor.Tests.Support;
using Xunit;

namespace Governance.Auditor.Tests;

/// <summary>What the blast-radius map promises, checked against the files that it describes: the paths that start a workflow, the documents that a change owes, and the content rules.</summary>
public sealed partial class BlastRadiusPolicyTests
{
    private static readonly string[] FilteredEvents = ["pull_request", "push"];

    [GeneratedRegex(@"\b(?:docs|governance|contracts|tools|\.github)/[A-Za-z0-9_./-]*[A-Za-z0-9_]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RepositoryPathPattern();

    /// <summary>A path that a glob of a path filter matches, so the map can be asked about it.</summary>
    private static string Sample(string glob) => glob.Replace("**", "sample/deep/file.txt", StringComparison.Ordinal).Replace("*", "file", StringComparison.Ordinal);

    /// <summary>The paths of the filter of a workflow, for the events that have one.</summary>
    private static Dictionary<string, string[]> Filters(string workflow)
    {
        var events = (YamlDocument.Parse(workflow, "workflow.yml") as JsonObject)?["on"] as JsonObject;

        return FilteredEvents
            .Where(name => events?[name]?["paths"] is JsonArray)
            .ToDictionary(name => name, name => ((JsonArray)events![name]!["paths"]!).Select(path => (string?)path ?? string.Empty).Where(path => !path.StartsWith('!')).ToArray(), StringComparer.Ordinal);
    }

    /// <summary>Every pair of a path that starts a workflow and a job of that workflow which the map does not require for that path.</summary>
    private static List<string> MissingJobs(BlastRadiusMap map, string workflowFile, string workflow)
    {
        List<string> missing = [];

        foreach (var glob in Filters(workflow).Values.SelectMany(paths => paths).Distinct(StringComparer.Ordinal))
        {
            var sample = Sample(glob);
            Assert.True(Glob.IsMatch(glob, sample), $"The sample '{sample}' does not match the filter '{glob}'.");
            var result = BlastRadiusEvaluator.Evaluate(map, [sample]);

            missing.AddRange(map.Jobs.Where(job => job.Value.Workflow == workflowFile && !result.Run[job.Key]).Select(job => $"{glob} does not require {job.Key}"));
        }

        return missing;
    }

    /// <summary>
    /// Where the path filter of a workflow and the map disagree, in both directions. A path that a rule requires a job of the workflow for must be in the filter of each event, or the job does not start
    /// for it. A path of the filter must be named by a rule that requires a job of the workflow, or the filter starts the job for a change that the map does not ask it for. Two things are exempt on purpose.
    /// The workflow file itself needs no rule that names it, because the rule for workflows says <c>all</c>, but the filter must list it so that a change to the workflow runs its jobs. And a rule or the
    /// fallback that says <c>all</c> is no requirement for any one path: a filter cannot list every path that the fallback covers, and a change to another workflow does not change what this one runs.
    /// </summary>
    private static List<string> FilterDisagreements(BlastRadiusMap map, string workflowFile, string workflow)
    {
        var own = $".github/workflows/{workflowFile}";
        var jobs = map.Jobs.Where(job => job.Value.Workflow == workflowFile).Select(job => job.Key).ToList();
        var named = map.Rules.Where(rule => rule.Jobs.Intersect(jobs, StringComparer.Ordinal).Any()).ToList();
        List<string> problems = [];

        foreach (var (name, globs) in Filters(workflow))
        {
            foreach (var rule in named)
            {
                foreach (var path in rule.Paths)
                {
                    var sample = Sample(path);
                    Assert.True(Glob.IsMatch(path, sample), $"The sample '{sample}' does not match the rule path '{path}'.");

                    if (!globs.Any(glob => Glob.IsMatch(glob, sample)))
                    {
                        problems.AddRange(rule.Jobs.Intersect(jobs, StringComparer.Ordinal).Select(job => $"{rule.Id}: {path} requires {job} and is not in the {name} filter"));
                    }
                }
            }

            if (!globs.Contains(own, StringComparer.Ordinal))
            {
                problems.Add($"{own} is not in the {name} filter");
            }

            problems.AddRange(globs
                .Where(glob => glob != own && !named.Any(rule => rule.Paths.Any(path => Glob.IsMatch(path, Sample(glob)))))
                .Select(glob => $"{glob} is in the {name} filter and no rule of the map requires {string.Join(" or ", jobs)} for it"));
        }

        return problems;
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    [Trait("Requirement", "REQ-CI-005")]
    public void Every_path_that_the_map_requires_the_dev_container_job_for_is_in_its_path_filter_and_every_path_of_the_filter_is_named_by_the_map()
    {
        var map = BlastRadiusMap.Load(RealRepository.Files);
        var workflows = Directory.EnumerateFiles(Path.Combine(RealRepository.Root, ".github", "workflows"), "*.yml").Order(StringComparer.Ordinal).ToList();
        List<string> filtered = [];
        List<string> problems = [];

        foreach (var file in workflows)
        {
            var text = File.ReadAllText(file).ReplaceLineEndings("\n");

            if (Filters(text).Count > 0)
            {
                filtered.Add(Path.GetFileName(file));
                problems.AddRange(FilterDisagreements(map, Path.GetFileName(file), text).Select(problem => $"{Path.GetFileName(file)}: {problem}"));
            }
        }

        Assert.Contains("devcontainer.yml", filtered);

        if (problems.Count > 0)
        {
            Assert.Fail($"The path filters and the map disagree:\n{string.Join('\n', problems)}");
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void A_filter_that_leaves_out_a_path_of_the_map_or_adds_one_that_the_map_does_not_name_is_found_so_the_check_can_fail()
    {
        var map = BlastRadiusMap.Load(RealRepository.Files);
        var workflow = ContainerSamples.Text("""
            name: devcontainer
            on:
              pull_request:
                paths:
                  - ".devcontainer/**"
                  - "scripts/**"
                  - "newtool/**"
              push:
                paths:
                  - ".devcontainer/**"
                  - ".github/workflows/devcontainer.yml"
                  - "tools/**"
            """);

        var found = FilterDisagreements(map, "devcontainer.yml", workflow);

        Assert.Contains("scripts: tools/ci/** requires devcontainer and is not in the pull_request filter", found);
        Assert.Contains("observability: observability/** requires devcontainer and is not in the push filter", found);
        Assert.Contains(".github/workflows/devcontainer.yml is not in the pull_request filter", found);
        Assert.Contains("newtool/** is in the pull_request filter and no rule of the map requires devcontainer for it", found);
        Assert.Contains("tools/** is in the push filter and no rule of the map requires devcontainer for it", found);
        Assert.DoesNotContain(found, problem => problem.Contains(".devcontainer/**", StringComparison.Ordinal));
        Assert.DoesNotContain("scripts: scripts/** requires devcontainer and is not in the pull_request filter", found);
        Assert.DoesNotContain(".github/workflows/devcontainer.yml is not in the push filter", found);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    [Trait("Requirement", "REQ-CI-005")]
    public void Every_path_that_can_start_the_dev_container_job_requires_it_in_the_map()
    {
        var map = BlastRadiusMap.Load(RealRepository.Files);
        var workflow = File.ReadAllText(Path.Combine(RealRepository.Root, ".github", "workflows", "devcontainer.yml")).ReplaceLineEndings("\n");

        var filters = Filters(workflow);

        Assert.Equal(["pull_request", "push"], filters.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(filters["pull_request"].Order(StringComparer.Ordinal), filters["push"].Order(StringComparer.Ordinal));
        Assert.Contains(".devcontainer/**", filters["pull_request"]);
        Assert.Contains("compose.yaml", filters["pull_request"]);
        Assert.Empty(MissingJobs(map, "devcontainer.yml", workflow));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void Every_workflow_with_a_path_filter_has_every_one_of_its_jobs_required_by_the_map_for_every_path_of_the_filter()
    {
        var map = BlastRadiusMap.Load(RealRepository.Files);
        var workflows = Directory.EnumerateFiles(Path.Combine(RealRepository.Root, ".github", "workflows"), "*.yml").Order(StringComparer.Ordinal).ToList();
        var filtered = 0;

        foreach (var file in workflows)
        {
            var text = File.ReadAllText(file).ReplaceLineEndings("\n");

            if (Filters(text).Count > 0)
            {
                filtered++;
                Assert.Empty(MissingJobs(map, Path.GetFileName(file), text));
            }
        }

        Assert.True(filtered > 0, "No workflow has a path filter, so this test proves nothing.");
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void A_path_that_starts_a_job_and_that_the_map_does_not_name_is_found_so_the_check_can_fail()
    {
        var map = BlastRadiusMap.Load(RealRepository.Files);
        var workflow = ContainerSamples.Text("""
            name: devcontainer
            on:
              pull_request:
                paths:
                  - ".devcontainer/**"
                  - "newtool/**"
                  - "!docs/**"
              push:
                paths:
                  - "newtool/**"
            """);

        var missing = MissingJobs(map, "devcontainer.yml", workflow);

        // The fallback of the map runs every job for a path that no rule names, so only a path that a rule names without the job can be missing. A rule for the folder that leaves the job out is the case.
        Assert.Empty(missing);

        var narrowed = ContainerSamples.Mutate(ContainerSamples.Text(File.ReadAllText(Path.Combine(RealRepository.Root, BlastRadiusMap.Path))), "    jobs: [script-tests, docs-site, devcontainer]\n", "    jobs: [script-tests, docs-site]\n");
        using var repository = new TestRepository().Add(BlastRadiusMap.Path, narrowed);
        var narrowedMap = BlastRadiusMap.Load(repository.Files);

        var found = MissingJobs(narrowedMap, "devcontainer.yml", ContainerSamples.Text("on:\n  pull_request:\n    paths:\n      - \"scripts/**\"\n"));

        Assert.Equal(["scripts/** does not require devcontainer"], found);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void Every_path_that_the_documents_of_the_catalog_name_exists()
    {
        var map = BlastRadiusMap.Load(RealRepository.Files);
        var named = map.DocsCatalog.Concat(map.ReviewsCatalog).SelectMany(entry => RepositoryPathPattern().Matches(entry.Value).Select(match => match.Value)).Distinct(StringComparer.Ordinal).ToList();

        Assert.Contains("docs/reference/api-contract.md", named);
        Assert.Contains("docs/reference/error-catalog.md", named);
        Assert.Contains("docs/testing/evidence.yaml", named);
        Assert.All(named, path => Assert.True(File.Exists(Path.Combine(RealRepository.Root, path)) || Directory.Exists(Path.Combine(RealRepository.Root, path)), $"The catalog names '{path}', which does not exist."));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void A_change_that_owes_tests_also_owes_the_test_plan_so_the_output_names_the_evidence_a_reviewer_looks_for()
    {
        var map = BlastRadiusMap.Load(RealRepository.Files);

        Assert.Contains("test-plan", map.DocsCatalog.Keys);
        Assert.All(map.Rules.Where(rule => rule.Docs.Contains("tests")), rule => Assert.Contains("test-plan", rule.Docs));

        foreach (var path in new[] { "src/Catalog.Domain/Money.cs", "src/Catalog.Infrastructure/Persistence/Migrations/20261201_X.cs", "contracts/openapi/catalog/v1/catalog.openapi.yaml", "tools/Governance.Auditor/Program.cs", ".github/workflows/ci.yml", "k8s/apps/catalog/base/deployment.yaml", "tests/Catalog.Domain.Tests/A.cs" })
        {
            Assert.Contains(BlastRadiusEvaluator.Evaluate(map, [path]).Docs, doc => doc.Id == "test-plan");
        }

        Assert.DoesNotContain(BlastRadiusEvaluator.Evaluate(map, ["docs/page.md"]).Docs, doc => doc.Id == "test-plan");
    }

    // The content rules.
    private static string MapWith(string find, string replace) =>
        ContainerSamples.Mutate(ContainerSamples.Text(File.ReadAllText(Path.Combine(RealRepository.Root, BlastRadiusMap.Path))), find, replace);

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("reviews: [codeowners, migration-contract-phase]", "reviews: [codeowners, nope]", "'content-rules.migrations' names the unknown review 'nope'")]
    [InlineData("docs: [contract-docs, adr]\n\n#", "docs: [contract-docs, nope]\n\n#", "'content-rules.contracts' names the unknown documentation item 'nope'")]
    [InlineData("'\\bsp_rename\\b'", "'(unclosed'", "the pattern '(unclosed' is not valid")]
    [InlineData("evidence-paths: ['docs/adr/**', 'docs/runbooks/**']", "evidence-paths: []", "content-rules lists no paths")]
    [InlineData("content-rules:", "ignored-rules:", "does not have the expected shape")]
    public void A_map_whose_content_rules_name_something_that_does_not_exist_or_hold_a_bad_pattern_is_refused(string find, string replace, string expected)
    {
        using var repository = new TestRepository().Add(BlastRadiusMap.Path, MapWith(find, replace));

        var exception = Assert.Throws<GovernanceException>(() => BlastRadiusMap.Load(repository.Files));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task The_content_rules_read_the_operations_the_policy_names_so_a_listed_operation_is_judged_and_an_unlisted_one_is_not()
    {
        using var repository = new TestRepository().Add(BlastRadiusMap.Path, MapWith("drop-operations: [DropTable, DropColumn]", "drop-operations: [DropTable]"))
            .Add("src/Catalog.Infrastructure/Persistence/Migrations/20261201120000_DropNotes.cs", "public partial class DropNotes : Migration { protected override void Up(MigrationBuilder migrationBuilder) { migrationBuilder.DropColumn(name: \"A\", table: \"T\"); } }");

        var result = await CliRunner.RunAsync(repository, "blast-radius", "--path", "src/Catalog.Infrastructure/Persistence/Migrations/20261201120000_DropNotes.cs");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("destructive-migration", result.Output, StringComparison.Ordinal);
    }
}
