using System.Text.Json.Nodes;
using Governance.Auditor.Documents;
using Governance.Auditor.Tests.Support;
using Xunit;

namespace Governance.Auditor.Tests;

/// <summary>
/// The rulesets and the label set are inputs of <c>governance github-sync</c> and of the maintainer's settings. These tests keep them in step with the workflows and with the blast-radius map,
/// because a required check that no job reports blocks every merge, and a job that no ruleset requires can fail without stopping one (plan section 5.3, ADR-0021).
/// </summary>
public sealed class RulesetRequiredCheckTests
{
    private const int GitHubActionsIntegrationId = 15368;

    private static readonly string[] WorkflowFiles = ["ci.yml", "docs.yml", "governance.yml"];

    // The nightly job never runs on a pull request. A path-filtered workflow (devcontainer.yml) is left out of the list above for the same reason.
    private static readonly string[] NightlyOnly = ["External links"];

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("master.json")]
    [InlineData("phase.json")]
    public void A_ruleset_requires_every_job_of_the_ci_docs_and_governance_workflows_that_runs_on_a_pull_request(string file)
    {
        var expected = WorkflowFiles.SelectMany(JobNames).Where(name => !NightlyOnly.Contains(name, StringComparer.Ordinal)).Order(StringComparer.Ordinal).ToList();

        var required = RequiredChecks(file);

        Assert.Equal(expected, required.Select(check => check.Context).Order(StringComparer.Ordinal).ToList());
        Assert.All(required, check => Assert.Equal(GitHubActionsIntegrationId, check.IntegrationId));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void The_two_rulesets_require_the_same_checks()
    {
        Assert.Equal(
            RequiredChecks("master.json").Select(check => check.Context).Order(StringComparer.Ordinal),
            RequiredChecks("phase.json").Select(check => check.Context).Order(StringComparer.Ordinal));
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("master.json")]
    [InlineData("phase.json")]
    public void A_ruleset_file_holds_the_fields_of_the_pull_request_rule_that_the_live_ruleset_has_so_that_a_put_of_the_file_drops_none(string file)
    {
        var ruleset = JsonNode.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, "governance", "github", "rulesets", file)))!;
        var parameters = ((JsonArray)ruleset["rules"]!).Single(candidate => (string?)candidate!["type"] == "pull_request")!["parameters"]!;

        Assert.Empty((JsonArray)parameters["required_reviewers"]!);
        Assert.True((bool)parameters["require_extra_approval_for_unattributed_changes"]!);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-004")]
    public void The_label_that_the_blast_radius_map_asks_for_is_in_the_label_set()
    {
        var labels = ((JsonArray)JsonNode.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, "governance", "github", "labels.json")))!)
            .Select(label => (string)label!["name"]!)
            .ToList();
        var map = File.ReadAllText(Path.Combine(RealRepository.Root, "governance", "policies", "blast-radius-map.yaml"));

        Assert.Contains("migration:contract-phase", map, StringComparison.Ordinal);
        Assert.Contains("migration:contract-phase", labels);
        Assert.Equal(labels.Count, labels.Distinct(StringComparer.Ordinal).Count());
    }

    private static IEnumerable<string> JobNames(string workflowFile)
    {
        var workflow = (JsonObject)YamlDocument.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, ".github", "workflows", workflowFile)), workflowFile)!;

        return ((JsonObject)workflow["jobs"]!).Select(job => (string)job.Value!["name"]!);
    }

    private static List<(string Context, int IntegrationId)> RequiredChecks(string rulesetFile)
    {
        var ruleset = JsonNode.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, "governance", "github", "rulesets", rulesetFile)))!;
        var rule = ((JsonArray)ruleset["rules"]!).Single(candidate => (string?)candidate!["type"] == "required_status_checks")!;

        return ((JsonArray)rule["parameters"]!["required_status_checks"]!)
            .Select(check => ((string)check!["context"]!, (int)check["integration_id"]!))
            .ToList();
    }
}
