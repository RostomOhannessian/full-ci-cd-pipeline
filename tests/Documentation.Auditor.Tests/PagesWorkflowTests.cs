using System.Text.Json;
using System.Text.Json.Nodes;
using Documentation.Auditor.Tests.Support;
using Governance.Auditor.Documents;
using Xunit;

namespace Documentation.Auditor.Tests;

/// <summary>
/// REQ-DOC-007: the documentation site is published to GitHub Pages from <c>master</c> only, under a work-in-progress banner, and the workflow that publishes holds the one write permission of Pages in the one job
/// that needs it (plan sections 5.2 and 11.3, ADR-0051). Enabling Pages in the repository settings is the maintainer's decision, so these tests prove the workflow and the banner and not the live site.
/// </summary>
public sealed class PagesWorkflowTests
{
    private static readonly JsonObject Workflow = (JsonObject)YamlDocument.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, ".github", "workflows", "pages.yml")), "pages.yml")!;

    private static readonly string[] AllowedActions = ["actions/checkout", "actions/setup-dotnet", "actions/upload-pages-artifact", "actions/deploy-pages"];

    [Fact]
    [Trait("Requirement", "REQ-DOC-007")]
    public void The_workflow_runs_on_a_push_to_master_and_by_hand_and_never_on_a_pull_request_or_a_schedule()
    {
        var on = (JsonObject)Workflow["on"]!;

        Assert.Equal(["push", "workflow_dispatch"], on.Select(trigger => trigger.Key).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(["master"], ((JsonArray)on["push"]!["branches"]!).Select(branch => (string)branch!).ToList());
    }

    [Fact]
    [Trait("Requirement", "REQ-SEC-007")]
    public void Only_the_deploy_job_holds_the_pages_and_id_token_permissions_and_the_build_job_only_reads_contents()
    {
        var jobs = (JsonObject)Workflow["jobs"]!;
        var build = (JsonObject)jobs["build"]!["permissions"]!;
        var deploy = (JsonObject)jobs["deploy"]!["permissions"]!;

        Assert.Empty((JsonObject)Workflow["permissions"]!);
        Assert.Equal(["contents"], build.Select(permission => permission.Key).ToList());
        Assert.Equal("read", (string?)build["contents"]);
        Assert.Equal(["id-token", "pages"], deploy.Select(permission => permission.Key).Order(StringComparer.Ordinal).ToList());
        Assert.All(deploy, permission => Assert.Equal("write", (string?)permission.Value));
        Assert.Equal(["build", "deploy"], jobs.Select(job => job.Key).ToList());
    }

    [Fact]
    [Trait("Requirement", "REQ-SEC-007")]
    public void The_deploy_job_waits_for_the_build_runs_only_from_master_and_uses_the_pages_environment()
    {
        var deploy = (JsonObject)Workflow["jobs"]!["deploy"]!;

        Assert.Equal("build", (string?)deploy["needs"]);
        Assert.Equal("${{ github.ref == 'refs/heads/master' }}", (string?)deploy["if"]);
        Assert.Equal("github-pages", (string?)deploy["environment"]!["name"]);
    }

    [Fact]
    [Trait("Requirement", "REQ-SEC-007")]
    public void Every_action_is_pinned_by_commit_every_checkout_drops_its_credentials_and_every_job_has_a_timeout()
    {
        foreach (var (id, job) in (JsonObject)Workflow["jobs"]!)
        {
            Assert.NotNull(job!["timeout-minutes"]);

            foreach (var step in ((JsonArray)job["steps"]!).OfType<JsonObject>().Where(step => step.ContainsKey("uses")))
            {
                var uses = (string)step["uses"]!;
                var name = uses[..uses.IndexOf('@', StringComparison.Ordinal)];

                Assert.Contains(name, AllowedActions);
                Assert.Matches(@"@[0-9a-f]{40}$", uses);

                if (name == "actions/checkout")
                {
                    Assert.False((bool?)step["with"]!["persist-credentials"], $"The checkout in '{id}' should not persist credentials.");
                }
            }
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-DOC-007")]
    public void The_build_job_runs_the_metadata_and_the_build_through_the_script_and_uploads_the_site_folder()
    {
        var job = (JsonObject)Workflow["jobs"]!["build"]!;
        var commands = string.Join('\n', ((JsonArray)job["steps"]!).OfType<JsonObject>().Select(step => (string?)step["run"] ?? string.Empty));
        var upload = ((JsonArray)job["steps"]!).OfType<JsonObject>().Single(step => ((string?)step["uses"] ?? string.Empty).StartsWith("actions/upload-pages-artifact@", StringComparison.Ordinal));

        Assert.Contains("dotnet restore ProductCatalog.slnx --locked-mode", commands, StringComparison.Ordinal);
        Assert.Contains("tools/ci/Invoke-DocFx.ps1 -Command metadata", commands, StringComparison.Ordinal);
        Assert.Contains("tools/ci/Invoke-DocFx.ps1 -Command build", commands, StringComparison.Ordinal);
        Assert.Equal("_site", (string?)upload["with"]!["path"]);
    }

    [Fact]
    [Trait("Requirement", "REQ-DOC-007")]
    public void The_site_carries_a_work_in_progress_banner_through_a_template_layer_that_the_build_uses()
    {
        var config = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(RealRepository.Root, "docfx.json")), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip })!;
        var templates = ((JsonArray)config["build"]!["template"]!).Select(node => (string)node!).ToList();
        var script = File.ReadAllText(Path.Combine(RealRepository.Root, "docs", "_template", "public", "main.js"));
        var style = File.ReadAllText(Path.Combine(RealRepository.Root, "docs", "_template", "public", "main.css"));

        Assert.Equal("docs/_template", templates[^1]);
        Assert.Contains("Work in progress", script, StringComparison.Ordinal);
        Assert.Contains("wip-banner", script, StringComparison.Ordinal);
        Assert.Contains(".wip-banner", style, StringComparison.Ordinal);
    }
}
