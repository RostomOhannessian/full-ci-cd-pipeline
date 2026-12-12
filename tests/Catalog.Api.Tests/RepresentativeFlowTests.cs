using System.Net;
using AwesomeAssertions;
using Catalog.Api.Tests.Support;
using Catalog.Application.Caching;
using Catalog.Application.Products;
using Catalog.Application.Results;
using Catalog.Infrastructure.Tests.Support;
using Xunit;

namespace Catalog.Api.Tests;

/// <summary>
/// REQ-API-008: the representative flow of the Phase 1 exit gate, over the real API on a clean database. A command commits on one host, the outbox delivers the events of the commit, a read on a second host fills the
/// cache, and a change on the first host removes the entry of the second host, which then serves the new data. Two hosts share one SQL Server database, one Valkey server, and one cache environment, and nothing
/// else, as two replicas do. The parts are proved in depth elsewhere (<c>OutboxProcessorTests</c>, <c>CacheAcrossNodesTests</c>, <c>CacheInvalidationConvergenceTests</c>), and this test proves that they work together
/// through HTTP (docs/labs/create-a-product-and-watch-the-outbox.md and docs/labs/prove-two-level-caching.md follow the same steps by hand).
/// </summary>
public sealed class RepresentativeFlowTests(SqlServerFixture sql, ValkeyFixture valkey) : IAsyncLifetime
{
    private CatalogDatabaseFixture _database = null!;
    private TestIssuer _issuer = null!;
    private ApiTestHost _writer = null!;
    private ApiTestHost _reader = null!;

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        // A database of its own, created and migrated with the migrations that ship, so the flow starts from a clean database.
        _database = new CatalogDatabaseFixture(sql);
        await _database.InitializeAsync();
        _issuer = await TestIssuer.StartAsync();

        var environment = $"flow{Guid.NewGuid():N}"[..11];
        _writer = await ApiTestHost.StartAsync(Settings(environment));
        _reader = await ApiTestHost.StartAsync(Settings(environment));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _writer.DisposeAsync();
        await _reader.DisposeAsync();
        await _issuer.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Fact]
    [Trait("Requirement", "REQ-API-008")]
    public async Task A_commit_on_one_host_is_delivered_by_the_outbox_and_the_cache_of_the_other_host_fills_and_is_invalidated()
    {
        var connection = _database.ConnectionString;
        (await SqlProbe.ScalarAsync<int>(connection, "SELECT COUNT(*) FROM catalog.Products")).Should().Be(0, "the flow starts from a clean database");
        (await SqlProbe.ScalarAsync<int>(connection, "SELECT COUNT(*) FROM catalog.__EFMigrationsHistory")).Should().BeGreaterThan(0, "the migrations that ship built the schema");

        // 1. Commit: a category and a product, created through the command path of the first host. Each commit writes its domain events to the outbox in the same transaction.
        Tick();
        var category = await Send(_writer, HttpMethod.Post, "/api/v1/categories", ApiCalls.Admin, """{"name":"Keyboards"}""", ApiCalls.WithKey(ApiCalls.NewKey()));
        category.Status.Should().Be(HttpStatusCode.Created, category.Body);
        Tick();
        var created = await Send(_writer, HttpMethod.Post, "/api/v1/products", ApiCalls.Editor, CatalogApiFixture.ProductJson(category.Id, "FLOW-100", "Mechanical keyboard", "89.99", "USD"), ApiCalls.WithKey(ApiCalls.NewKey()));
        created.Status.Should().Be(HttpStatusCode.Created, created.Body);
        var path = $"/api/v1/products/{created.Id}";
        (await SqlProbe.ScalarAsync<int>(connection, "SELECT COUNT(*) FROM catalog.OutboxMessages")).Should().Be(2, "one event for the category and one for the product");

        // 2. Outbox delivery: every message of the commit reaches Done, and the cache subscriber leaves a receipt for each message that it handled.
        await Poll.UntilAsync(async () => await SqlProbe.ScalarAsync<int>(connection, "SELECT COUNT(*) FROM catalog.OutboxMessages WHERE CompletedAt IS NULL") == 0, "the outbox delivered the two messages of the commit", TestContext.Current.CancellationToken);
        (await SqlProbe.ScalarAsync<int>(connection, "SELECT COUNT(*) FROM catalog.OutboxReceipts")).Should().BeGreaterThan(0, "a handler records a receipt for each message that it handled");

        // 3. Cache fill: the first read on the second host loads the product from the database, and the entry is then in the cache, so the loader of a probe that asks for the same key never runs.
        Tick();
        var key = new GetProduct(created.Id).CacheKey;
        (await Send(_reader, HttpMethod.Get, "/api/v1/products", ApiCalls.Reader)).Json.GetProperty("items")[0].GetProperty("name").GetString().Should().Be("Mechanical keyboard");
        var filled = await Send(_reader, HttpMethod.Get, path, ApiCalls.Reader);
        filled.Status.Should().Be(HttpStatusCode.OK);
        filled.ETag.Should().Be(created.ETag);
        (await LoaderRuns(_reader, key)).Should().Be(0, "the read filled the cache of the second host");
        (await LoaderRuns(_writer, key)).Should().Be(0, "the entry is in the shared cache, so the first host finds it too");

        // 4. Invalidation: a change on the first host commits a new event, and the removal of the entry reaches the second host through the shared cache and the backplane, with the outbox as the fallback.
        Tick();
        var changed = await Send(_writer, HttpMethod.Put, path, ApiCalls.Editor, CatalogApiFixture.ProductJson(category.Id, null, "Mechanical keyboard 75", "79.99", "USD"), ApiCalls.WithIfMatch(ApiCalls.Quote(created.ETag!)));
        changed.Status.Should().Be(HttpStatusCode.OK, changed.Body);
        changed.ETag.Should().NotBe(created.ETag);
        await Poll.UntilAsync(async () => await LoaderRuns(_reader, key) == 1, "the entry of the second host was removed after the change on the first host", TestContext.Current.CancellationToken);
        await Poll.UntilAsync(async () => await SqlProbe.ScalarAsync<int>(connection, "SELECT COUNT(*) FROM catalog.OutboxMessages WHERE CompletedAt IS NULL") == 0, "the outbox delivered the message of the change", TestContext.Current.CancellationToken);

        // 5. The second host serves the new data, from the database first and from the cache after that.
        Tick();
        var after = await Send(_reader, HttpMethod.Get, path, ApiCalls.Reader);
        after.Status.Should().Be(HttpStatusCode.OK);
        after.Json.GetProperty("name").GetString().Should().Be("Mechanical keyboard 75");
        after.Json.GetProperty("price").GetProperty("amount").GetString().Should().Be("79.99");
        after.ETag.Should().Be(changed.ETag);
        (await Send(_reader, HttpMethod.Get, "/api/v1/products", ApiCalls.Reader)).Json.GetProperty("items")[0].GetProperty("name").GetString().Should().Be("Mechanical keyboard 75", "the list of the second host dropped with the product");
        (await LoaderRuns(_reader, key)).Should().Be(0, "the read after the change filled the cache again");
    }

    // A removal by tag expires the entries that are older than the removal, so both hosts keep the same time and it moves on before each step. A fill is then always newer than the removal before it.
    private void Tick()
    {
        _writer.Clock.Advance(TimeSpan.FromSeconds(1));
        _reader.Clock.Advance(TimeSpan.FromSeconds(1));
    }

    private HostSettings Settings(string environment) =>
        new HostSettings(_issuer)
            .WithDatabase(_database.ConnectionString)
            .With("Catalog:Valkey:Endpoint", valkey.Server.Endpoint)
            .With("Catalog:Valkey:UserName", "default")
            .With("Catalog:Valkey:Password", valkey.Server.AdminPassword)
            .With("Catalog:Valkey:ConnectTimeout", "00:00:05")
            .With("Catalog:Valkey:CommandTimeout", "00:00:05")
            .With("Catalog:Cache:SharedTimeout", "00:00:02")
            .With("Catalog:Cache:Environment", environment);

    private Task<ApiResponse> Send(ApiTestHost host, HttpMethod method, string path, TokenSpec caller, string? json = null, Action<HttpRequestMessage>? configure = null) =>
        host.Client.SendAsync(_issuer, method, path, caller, json, configure);

    /// <summary>
    /// Asks the cache of a host for the key with a loader that fails, and returns how many times the loader ran. A cached entry answers without the loader (0), and a missing entry runs it (1). The loader returns an error,
    /// and the cache keeps only a success, so the probe never changes the state that it reads.
    /// </summary>
    private static async Task<int> LoaderRuns(ApiTestHost host, CacheKey key)
    {
        var runs = 0;
        await host.Services.GetRequiredService<ICatalogCache>().GetOrLoadAsync<ProductView>(
            key,
            _ =>
            {
                runs++;

                return Task.FromResult(Result.Failure<ProductView>(new NotFound("product")));
            },
            TestContext.Current.CancellationToken);

        return runs;
    }
}
