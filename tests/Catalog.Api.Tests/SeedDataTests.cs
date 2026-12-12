using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Catalog.Api.Tests.Support;
using Catalog.Infrastructure.Tests.Support;
using Xunit;

namespace Catalog.Api.Tests;

/// <summary>
/// REQ-DATA-007: the demonstration data of <c>scripts/seed/demo-catalog.json</c> is created through the API command path, as <c>dev seed</c> does it, and never by a migration (plan section 8.4). The test sends the file
/// to the real API with the same requests and the same idempotency keys as the script, so a second run replays the first and creates nothing. The production overlay is never seeded: that rule belongs to the
/// deployment (planned for WP3.8), and <c>dev seed</c> refuses an address that is not the machine itself (<c>scripts/tests/Dev.Seed.Tests.ps1</c>).
/// </summary>
public sealed partial class SeedDataTests(CatalogApiFixture api) : IClassFixture<CatalogApiFixture>
{
    [Fact]
    [Trait("Requirement", "REQ-DATA-007")]
    public async Task The_demo_file_creates_its_catalog_through_the_api_and_a_second_run_replays_the_first_and_creates_nothing()
    {
        await api.ResetAsync();
        var seed = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(Repository.Root, "scripts", "seed", "demo-catalog.json"), TestContext.Current.CancellationToken)).RootElement;
        var categories = seed.GetProperty("categories").GetArrayLength();
        var products = seed.GetProperty("products").GetArrayLength();

        var first = await RunAsync(seed);
        var second = await RunAsync(seed);

        first.Should().OnlyContain(response => response.Status == HttpStatusCode.Created);
        first.Should().HaveCount(categories + products);
        second.Select(response => response.Id).Should().Equal(first.Select(response => response.Id), "the same idempotency keys replay the first answers");
        (await api.SendAsync(HttpMethod.Get, "/api/v1/categories?pageSize=100", ApiCalls.Reader)).Json.GetProperty("items").GetArrayLength().Should().Be(categories);
        (await api.SendAsync(HttpMethod.Get, "/api/v1/products?pageSize=100", ApiCalls.Reader)).Json.GetProperty("items").GetArrayLength().Should().Be(products);
        (await SqlProbe.ScalarAsync<int>(api.ConnectionString, "SELECT COUNT(*) FROM catalog.OutboxMessages")).Should().Be(categories + products, "each created item committed its domain event to the outbox, which only the command path does");
    }

    // The same requests as scripts/modules/Dev.Seed.psm1: a category by its name, then each product in its category, each with a key that the item names, so that a repeat is a replay.
    private async Task<List<ApiResponse>> RunAsync(JsonElement seed)
    {
        var answers = new List<ApiResponse>();
        var categoryIds = new Dictionary<string, Guid>();

        foreach (var category in seed.GetProperty("categories").EnumerateArray())
        {
            var name = category.GetProperty("name").GetString()!;
            api.Host.Clock.Advance(TimeSpan.FromSeconds(1));
            var created = await api.SendAsync(HttpMethod.Post, "/api/v1/categories", ApiCalls.Admin, JsonSerializer.Serialize(new { name }), ApiCalls.WithKey(ApiCalls.Quote($"seed-category-{Slug(name)}")));
            created.Status.Should().Be(HttpStatusCode.Created, created.Body);
            categoryIds[name] = created.Id;
            answers.Add(created);
        }

        foreach (var product in seed.GetProperty("products").EnumerateArray())
        {
            var sku = product.GetProperty("sku").GetString()!;
            var price = product.GetProperty("price");
            var description = product.GetProperty("description").GetString();
            api.Host.Clock.Advance(TimeSpan.FromSeconds(1));
            var created = await api.SendAsync(
                HttpMethod.Post,
                "/api/v1/products",
                ApiCalls.Editor,
                CatalogApiFixture.ProductJson(categoryIds[product.GetProperty("category").GetString()!], sku, product.GetProperty("name").GetString()!, price.GetProperty("amount").GetString()!, price.GetProperty("currency").GetString()!, description),
                ApiCalls.WithKey(ApiCalls.Quote($"seed-product-{Slug(sku)}")));
            created.Status.Should().Be(HttpStatusCode.Created, created.Body);
            answers.Add(created);
        }

        return answers;
    }

    private static string Slug(string text) => NotLetterOrDigit().Replace(text.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NotLetterOrDigit();
}
