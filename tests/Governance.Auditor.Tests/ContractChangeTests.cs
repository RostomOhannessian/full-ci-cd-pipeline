using System.Text.Json.Nodes;
using Governance.Auditor.BlastRadius;
using Governance.Auditor.Documents;
using Governance.Auditor.Tests.Support;
using Xunit;

namespace Governance.Auditor.Tests;

/// <summary>The contract-change detection of the blast-radius evaluator: what a change to an authored contract asks for, and which changes it flags as possibly breaking.</summary>
public sealed class ContractChangeTests
{
    private const string ContractPath = "contracts/openapi/catalog/v1/catalog.openapi.yaml";

    private const string Contract = """
        openapi: 3.1.0
        info:
          title: Sample
          version: 1.0.0
          description: A text that may change.
        paths:
          /items:
            get:
              operationId: listItems
              summary: List the items
              parameters:
                - name: limit
                  in: query
                  required: false
                  schema: { type: integer, format: int32 }
                - $ref: '#/components/parameters/Filter'
              responses:
                '200':
                  description: A page.
                  content:
                    application/json:
                      schema: { $ref: '#/components/schemas/Item' }
                '404':
                  description: Not found.
            post:
              operationId: createItem
              requestBody:
                required: false
                content:
                  application/json:
                    schema: { $ref: '#/components/schemas/NewItem' }
                    example: { name: first }
              responses:
                '201':
                  description: Created.
          /items/{id}:
            get:
              operationId: getItem
              responses:
                '200':
                  description: One item.
        components:
          parameters:
            Filter:
              name: filter
              in: query
              required: false
              schema: { type: string }
          schemas:
            Item:
              type: object
              required: [id]
              properties:
                id: { type: string, format: uuid }
                status: { type: string, enum: [active, retired, hidden] }
                note: { type: string, description: A free text. }
            Extra:
              type: object
            NewItem:
              type: object
              required: [name]
              properties:
                name: { type: string }
        """;

    private static IReadOnlyList<string> Breaking(string before, string after) =>
        OpenApiChanges.Breaking((JsonObject)YamlDocument.Parse(ContainerSamples.Text(before), "before.yaml")!, (JsonObject)YamlDocument.Parse(ContainerSamples.Text(after), "after.yaml")!);

    private static IReadOnlyList<string> BreakingAfter(string find, string replace) => Breaking(Contract, ContainerSamples.Mutate(ContainerSamples.Text(Contract), find, replace));

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_contract_compared_with_itself_has_no_breaking_change()
    {
        Assert.Empty(Breaking(Contract, Contract));
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("  /items/{id}:\n    get:\n      operationId: getItem\n      responses:\n        '200':\n          description: One item.\n", "", "the path paths > /items/{id} was removed")]
    [InlineData("    post:\n      operationId: createItem\n      requestBody:\n        required: false\n        content:\n          application/json:\n            schema: { $ref: '#/components/schemas/NewItem' }\n            example: { name: first }\n      responses:\n        '201':\n          description: Created.\n", "", "the operation paths > /items > post was removed")]
    [InlineData("        '200':\n          description: A page.\n          content:\n            application/json:\n              schema: { $ref: '#/components/schemas/Item' }\n", "", "the successful response paths > /items > get > responses > 200 was removed")]
    [InlineData("          application/json:\n            schema: { $ref: '#/components/schemas/NewItem' }\n            example: { name: first }\n", "          application/xml:\n            schema: { $ref: '#/components/schemas/NewItem' }\n", "the request body type paths > /items > post > requestBody > content > application/json was removed")]
    [InlineData("        status: { type: string, enum: [active, retired, hidden] }\n", "", "the property components > schemas > Item > properties > status was removed")]
    [InlineData("    Extra:\n      type: object\n", "", "the schema components > schemas > Extra was removed")]
    public void A_removed_path_operation_response_body_type_property_or_schema_is_flagged(string find, string replace, string expected)
    {
        var found = BreakingAfter(find, replace);

        Assert.Contains(expected, found);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("id: { type: string, format: uuid }", "id: { type: integer, format: uuid }", "properties > id > type changed from \"string\" to \"integer\"")]
    [InlineData("id: { type: string, format: uuid }", "id: { type: string, format: byte }", "properties > id > format changed from \"uuid\" to \"byte\"")]
    [InlineData("enum: [active, retired, hidden]", "enum: [active, retired]", "enum lost the value \"hidden\"")]
    [InlineData("required: [name]", "required: [name, sku]", "required gained the required property \"sku\"")]
    [InlineData("      requestBody:\n        required: false", "      requestBody:\n        required: true", "became required")]
    [InlineData("    Filter:\n      name: filter\n      in: query\n      required: false", "    Filter:\n      name: filter\n      in: query\n      required: true", "components > parameters > Filter became required")]
    [InlineData("          required: false\n          schema: { type: integer, format: int32 }", "          required: true\n          schema: { type: integer, format: int32 }", "the parameter 'limit' in query of paths > /items > get became required")]
    [InlineData("        - $ref: '#/components/parameters/Filter'", "        - $ref: '#/components/parameters/Filter'\n        - name: tenant\n          in: header\n          required: true\n          schema: { type: string }", "gained the required parameter 'tenant' in header")]
    public void A_changed_type_or_format_a_lost_enum_value_a_new_required_property_or_parameter_is_flagged(string find, string replace, string expected)
    {
        var found = BreakingAfter(find, replace);

        Assert.Contains(found, change => change.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_new_required_parameter_that_is_a_reference_is_judged_by_the_component()
    {
        const string Reference = "        - $ref: '#/components/parameters/Filter'";
        var after = ContainerSamples.Mutate(ContainerSamples.Text(Contract), Reference, Reference + "\n        - $ref: '#/components/parameters/Tenant'");
        var withComponent = ContainerSamples.Mutate(after, "  parameters:\n    Filter:", "  parameters:\n    Tenant:\n      name: tenant\n      in: header\n      required: true\n      schema: { type: string }\n    Filter:");

        Assert.Empty(Breaking(Contract, after));
        Assert.Single(Breaking(Contract, withComponent), change => change.Contains("gained the required parameter '#/components/parameters/Tenant'", StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("description: A text that may change.", "description: Another text.")]
    [InlineData("summary: List the items", "summary: Items")]
    [InlineData("example: { name: first }", "example: { name: second }")]
    [InlineData("description: A free text.", "description: A longer free text.")]
    [InlineData("'404':\n          description: Not found.", "'404':\n          description: Gone.")]
    [InlineData("enum: [active, retired, hidden]", "enum: [active, retired, hidden, deleted]")]
    [InlineData("id: { type: string, format: uuid }", "id: { type: string, format: uuid }\n        added: { type: string }")]
    [InlineData("    Extra:\n      type: object\n", "    Extra:\n      type: object\n    More:\n      type: object\n")]
    public void A_change_of_text_an_example_or_an_addition_that_cannot_break_a_caller_is_not_flagged(string find, string replace)
    {
        Assert.Empty(BreakingAfter(find, replace));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_new_path_and_a_new_operation_are_not_flagged()
    {
        var withPath = ContainerSamples.Mutate(ContainerSamples.Text(Contract), "components:\n", "  /more:\n    get:\n      responses:\n        '200':\n          description: New.\ncomponents:\n");
        var withOperation = ContainerSamples.Mutate(ContainerSamples.Text(Contract), "  /items/{id}:\n", "  /items/{id}:\n    delete:\n      responses:\n        '204':\n          description: Deleted.\n");

        Assert.Empty(Breaking(Contract, withPath));
        Assert.Empty(Breaking(Contract, withOperation));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public void A_non_successful_response_that_is_removed_is_not_flagged_and_a_removed_operation_hides_what_was_inside_it()
    {
        Assert.Empty(BreakingAfter("        '404':\n          description: Not found.\n", string.Empty));

        var found = BreakingAfter("    get:\n      operationId: getItem\n      responses:\n        '200':\n          description: One item.\n", string.Empty);

        Assert.Single(found);
    }

    // The command.
    private static async Task<CliResult> RunGitAsync(string? before, string? head, params string[] extra)
    {
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path);
        var git = GitChange.Of([ContractPath], head: new() { [ContractPath] = head }, before: new() { [ContractPath] = before });

        return await CliRunner.RunAsync(repository, git, ["blast-radius", "--base", "origin/phase/1-api-core", "--head", GitChange.Head, .. extra]);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_change_to_the_contract_asks_for_the_lint_the_conformance_check_the_contract_tests_and_the_contract_pages()
    {
        var result = await RunGitAsync(Contract, ContainerSamples.Mutate(ContainerSamples.Text(Contract), "summary: List the items", "summary: Items"), "--json");

        Assert.Equal(0, result.ExitCode);
        using var document = System.Text.Json.JsonDocument.Parse(result.Output);
        var jobs = document.RootElement.GetProperty("jobs").EnumerateArray().Select(job => job.GetString()).ToList();
        Assert.Contains("contract", jobs);
        Assert.Contains("build-test", jobs);
        Assert.Contains("script-tests", jobs);
        Assert.Contains("contract-docs", document.RootElement.GetProperty("docs").EnumerateArray().Select(doc => doc.GetString()));
        Assert.Contains("contract-change", document.RootElement.GetProperty("flags").EnumerateArray().Select(flag => flag.GetString()));
        Assert.DoesNotContain("contract-breaking", document.RootElement.GetProperty("flags").EnumerateArray().Select(flag => flag.GetString()));
        Assert.Empty(result.Error);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_breaking_change_is_flagged_with_its_reviews_and_documents_and_stays_a_warning()
    {
        var after = ContainerSamples.Mutate(ContainerSamples.Text(Contract), "enum: [active, retired, hidden]", "enum: [active, retired]");

        var result = await RunGitAsync(Contract, after);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains($"warning [contract-breaking] {ContractPath}: A possible breaking change: components > schemas > Item > properties > status > enum lost the value \"hidden\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("oasdiff in the conformance job is the authority", result.Output, StringComparison.Ordinal);
        Assert.Contains("contract-breaking", result.Output, StringComparison.Ordinal);
        Assert.Contains("breaking-change", result.Output, StringComparison.Ordinal);
        Assert.Contains("passed (1 warnings)", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_new_contract_has_nothing_to_break_and_a_removed_contract_is_a_warning()
    {
        var added = await RunGitAsync(null, Contract);
        var removed = await RunGitAsync(Contract, null);

        Assert.Equal(0, added.ExitCode);
        Assert.DoesNotContain("contract-breaking", added.Output, StringComparison.Ordinal);
        Assert.Equal(0, removed.ExitCode);
        Assert.Contains("The contract was removed", removed.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_contract_that_cannot_be_read_is_an_error_and_a_change_without_a_base_says_that_it_cannot_look()
    {
        var broken = await RunGitAsync(Contract, "openapi: [unclosed");
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path).Add(ContractPath, Contract);
        var withoutBase = await CliRunner.RunAsync(repository, "blast-radius", "--path", ContractPath);

        Assert.Equal(1, broken.ExitCode);
        Assert.Contains("error [contract-breaking]", broken.Output, StringComparison.Ordinal);
        Assert.Equal(0, withoutBase.ExitCode);
        Assert.Contains("note [contract-breaking]", withoutBase.Output, StringComparison.Ordinal);
        Assert.Contains("Pass --base", withoutBase.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task The_real_contract_has_no_breaking_change_against_itself_and_removing_an_operation_from_it_is_flagged()
    {
        var real = await File.ReadAllTextAsync(Path.Combine(RealRepository.Root, ContractPath), TestContext.Current.CancellationToken);
        var root = (JsonObject)YamlDocument.Parse(real, ContractPath)!;
        var paths = (JsonObject)root["paths"]!;
        var firstPath = paths.First();
        var firstOperation = ((JsonObject)firstPath.Value!).First();

        Assert.Empty(OpenApiChanges.Breaking(root, (JsonObject)JsonNode.Parse(root.ToJsonString())!));

        var changed = (JsonObject)JsonNode.Parse(root.ToJsonString())!;
        ((JsonObject)((JsonObject)changed["paths"]!)[firstPath.Key]!).Remove(firstOperation.Key);

        Assert.Contains(OpenApiChanges.Breaking(root, changed), change => change.Contains($"the operation paths > {firstPath.Key} > {firstOperation.Key} was removed", StringComparison.Ordinal));
    }
}
