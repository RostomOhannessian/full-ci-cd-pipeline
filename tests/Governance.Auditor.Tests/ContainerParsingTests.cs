using Governance.Auditor.Security;
using Governance.Auditor.Tests.Support;
using Xunit;

namespace Governance.Auditor.Tests;

/// <summary>The small readers behind the container and Terraform rules: what they see in a file, and what they refuse.</summary>
public sealed class ContainerParsingTests
{
    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_dockerfile_joins_continuation_lines_skips_comments_and_names_the_stages_and_the_global_arguments()
    {
        var file = DockerfileFile.Parse("Dockerfile", ContainerSamples.Text("""
            # syntax=docker/dockerfile:1
            ARG BASE=example/base:1
            ARG PLAIN
            FROM --platform=linux/amd64 ${BASE} AS build
            RUN apt-get update \
                # a comment inside the continuation
                && apt-get install -y curl
            from build
            USER app
            """));

        Assert.Equal("example/base:1", file.GlobalArguments["BASE"]);
        Assert.DoesNotContain("PLAIN", file.GlobalArguments.Keys);
        Assert.Equal(2, file.Stages.Count);
        Assert.Equal("${BASE}", file.Stages[0].Image);
        Assert.Equal("build", file.Stages[0].Alias);
        Assert.Equal(4, file.Stages[0].Line);
        Assert.Equal("build", file.Stages[1].Image);
        Assert.Null(file.Stages[1].Alias);

        var run = Assert.Single(file.Stages[0].Body);
        Assert.Equal("RUN", run.Keyword);
        Assert.Equal(5, run.Line);
        Assert.Contains("apt-get install -y curl", run.Arguments, StringComparison.Ordinal);
        Assert.DoesNotContain("comment", run.Arguments, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void An_env_instruction_gives_its_pairs_in_the_equals_form_and_in_the_space_form_and_an_arg_may_have_no_value()
    {
        var instructions = DockerfileFile.Parse("Dockerfile", ContainerSamples.Text("""
            FROM scratch
            ENV A=1 B="two words" C='x'
            ENV D three words
            ARG E=5
            ARG F
            """)).Instructions;

        Assert.Equal(["A=1", "B=two words", "C=x"], DockerfileFile.Assignments(instructions[1]).Select(pair => $"{pair.Name}={pair.Value}"));
        Assert.Equal(["D=three words"], DockerfileFile.Assignments(instructions[2]).Select(pair => $"{pair.Name}={pair.Value}"));
        Assert.Equal(["E=5"], DockerfileFile.Assignments(instructions[3]).Select(pair => $"{pair.Name}={pair.Value}"));
        Assert.Equal(["F="], DockerfileFile.Assignments(instructions[4]).Select(pair => $"{pair.Name}={pair.Value}"));
        Assert.Null(DockerfileFile.Assignments(instructions[4])[0].Value);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_terraform_file_gives_its_blocks_labels_attributes_and_object_values_with_their_lines()
    {
        var file = HclFile.Load("main.tf", ContainerSamples.Text("""
            # a comment with a { brace
            terraform {
              required_version = "~> 1.14" // trailing comment
              required_providers {
                aws = {
                  source  = "hashicorp/aws"
                  version = "~> 6.0"
                }
              }
            }

            /* a block comment
               with a } brace */
            module "network" {
              source = "git::https://example.com/m.git?ref=v1" # not a comment inside the string? it is outside
              tags   = { Name = "a # not a comment", Other = "b" }
              list   = [
                "a",
                "b",
              ]
              text   = <<-EOT
                { not a block }
              EOT
            }
            """));

        Assert.Null(file.ParseError);
        var terraform = Assert.Single(file.Blocks, block => block.Type == "terraform");
        Assert.Equal("\"~> 1.14\"", terraform.Attribute("required_version")!.Value);
        Assert.Equal("~> 1.14", terraform.Attribute("required_version")!.Literal);
        Assert.Equal(3, terraform.Attribute("required_version")!.Line);

        var aws = terraform.Blocks.Single(block => block.Type == "required_providers").Blocks.Single(block => block.Type == "aws");
        Assert.Equal("~> 6.0", aws.Attribute("version")!.Literal);
        Assert.Equal(7, aws.Attribute("version")!.Line);

        var module = Assert.Single(file.Blocks, block => block.Type == "module");
        Assert.Equal(["network"], module.Labels);
        Assert.Equal(14, module.Line);
        Assert.Equal("git::https://example.com/m.git?ref=v1", module.Attribute("source")!.Literal);
        Assert.Equal("b", Assert.Single(module.Blocks, block => block.Type == "tags").Attribute("Other")!.Literal);
        Assert.Null(module.Attribute("list")!.Literal);
        Assert.StartsWith("<<-EOT", module.Attribute("text")!.Value, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_variable_file_gives_its_top_level_attributes_and_a_string_with_an_interpolation_is_not_a_literal()
    {
        var file = HclFile.Load("dev.tfvars", "region = \"eu\"\nname = \"a-${var.env}\"\nlookup = var.other\n");

        Assert.Equal(["region", "name", "lookup"], file.Attributes.Select(attribute => attribute.Name));
        Assert.Equal("eu", file.Attributes[0].Literal);
        Assert.Null(file.Attributes[1].Literal);
        Assert.Null(file.Attributes[2].Literal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void An_object_value_that_is_a_for_expression_is_not_an_error_but_a_broken_file_is()
    {
        var valid = HclFile.Load("main.tf", "locals {\n  by_name = { for k, v in var.items : k => v }\n}\n");

        Assert.Null(valid.ParseError);
        Assert.Equal("by_name", Assert.Single(Assert.Single(valid.Blocks).Attributes).Name);

        foreach (var broken in new[] { "resource \"a\" \"b\" {\n", "}\n", "name = \"never closed\n", "resource \"a\"\n", "/* never closed", "x = <<EOT\nnever closed\n", "= 5\n" })
        {
            var file = HclFile.Load("main.tf", broken);

            Assert.NotNull(file.ParseError);
            Assert.Contains("invalid HCL at line", file.ParseError, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_file_that_nests_blocks_or_strings_without_end_is_refused_and_does_not_exhaust_the_stack()
    {
        var blocks = HclFile.Load("main.tf", string.Concat(Enumerable.Repeat("a {\n", 5000)));
        var objects = HclFile.Load("main.tf", $"x = {string.Concat(Enumerable.Repeat("{ y = ", 5000))}1{new string('}', 5000)}\n");
        var strings = HclFile.Load("main.tf", $"x = {string.Concat(Enumerable.Repeat("\"${", 5000))}1{string.Concat(Enumerable.Repeat("}\"", 5000))}\n");

        Assert.Contains("levels deep", blocks.ParseError, StringComparison.Ordinal);
        Assert.Contains("levels deep", objects.ParseError, StringComparison.Ordinal);
        Assert.Contains("levels deep", strings.ParseError, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_manifest_gives_every_workload_kind_the_pod_specification_it_runs_and_skips_documents_without_a_kind()
    {
        var file = ManifestFile.Load("k8s/all.yaml", ContainerSamples.Text("""
            kind: Pod
            metadata: { name: pod }
            spec: { containers: [{ name: a }] }
            ---
            kind: StatefulSet
            metadata: { name: set }
            spec: { template: { spec: { containers: [{ name: b }], initContainers: [{ name: c }] } } }
            ---
            kind: CronJob
            metadata: { name: cron }
            spec: { jobTemplate: { spec: { template: { spec: { containers: [{ name: d }] } } } } }
            ---
            kind: ConfigMap
            metadata: { name: config }
            ---
            just: a document without a kind
            """));

        Assert.Equal(["Pod 'pod'", "StatefulSet 'set'", "CronJob 'cron'"], file.Workloads.Select(workload => workload.Label));
        Assert.Equal(["a", "b", "c", "d"], file.Workloads.SelectMany(workload => workload.Containers).Select(container => (string?)container["name"]).OfType<string>().Order(StringComparer.Ordinal));
        Assert.Equal(4, file.Resources.Count);
    }
}
