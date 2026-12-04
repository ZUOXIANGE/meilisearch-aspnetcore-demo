using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using MeiliShop.Api.Common;
using MeiliShop.Api.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit;

namespace MeiliShop.UnitTests;

/// <summary>
/// 共享测试装置：一个 Meilisearch 容器 + 一个 WebApplicationFactory + 一份 SQLite 临时库，
/// 由整个测试集合复用。
/// <para>
/// 为什么用 CollectionFixture 而不是每个测试各自 IAsyncLifetime：
/// 后者会让每个测试方法都起一次容器（6 个测试 = 6 次 Docker 启动），
/// 单次约 3 秒，是纯粹的浪费；而且并发删临时库会互相抢文件锁。
/// </para>
/// </summary>
public sealed class MeilisearchFixture : IAsyncLifetime
{
    private const string MasterKey = "masterKey";

    private IContainer? _container;
    private WebApplicationFactory<Program>? _factory;
    private string? _dbPath;

    public HttpClient Client { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        _container = new ContainerBuilder()
            .WithImage("getmeili/meilisearch:v1.59.0")
            .WithPortBinding(7700, assignRandomHostPort: true)
            .WithEnvironment("MEILI_MASTER_KEY", MasterKey)
            .WithEnvironment("MEILI_ENV", "development")
            .WithEnvironment("MEILI_NO_ANALYTICS", "true")
            // 不用 HTTP wait strategy（不同 Testcontainers 版本的 API 差异较大）。
            // 就绪判定交给应用侧：SearchBootstrapService 的 ReadyTimeoutSeconds=30 会退避重试。
            .Build();

        await _container.StartAsync();

        var host = $"http://{_container.Hostname}:{_container.GetMappedPublicPort(7700)}";
        _dbPath = Path.Combine(Path.GetTempPath(), $"meilishop-test-{Guid.NewGuid():N}.db");

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Meilisearch:Host", host);
            builder.UseSetting("Meilisearch:ApiKey", MasterKey);
            builder.UseSetting("Meilisearch:IndexUid", "products_e2e");
            builder.UseSetting("Meilisearch:ReadyTimeoutSeconds", "30");
            builder.UseSetting("ConnectionStrings:Main", $"Data Source={_dbPath}");
        });

        Client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();

        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }

        // EF Core 的 SQLite 连接池会持有文件句柄，不清池直接 Delete 会抛 IOException
        SqliteConnection.ClearAllPools();

        if (_dbPath is not null && File.Exists(_dbPath))
        {
            try
            {
                File.Delete(_dbPath);
            }
            catch (IOException)
            {
                // 临时目录会被系统回收，清理失败不影响测试结论
            }
        }
    }
}

[CollectionDefinition(Name)]
public sealed class MeilisearchCollection : ICollectionFixture<MeilisearchFixture>
{
    public const string Name = "meilisearch";
}

/// <summary>
/// 端到端测试：真实 Meilisearch 容器 + 真实 SQLite + 完整 HTTP 管道。
/// <para>
/// 刻意不 mock 检索引擎——搜索的正确性几乎全部来自引擎行为（分词、排名、过滤语法），
/// 用 mock 换来的「绿」没有信息量。
/// </para>
/// </summary>
[Collection(MeilisearchCollection.Name)]
public sealed class SearchEndToEndTests(MeilisearchFixture fixture)
{
    [Fact]
    public async Task Search_EmptyKeyword_ReturnsSeededCatalog()
    {
        var envelope = await fixture.GetEnvelopeAsync<SearchResultDto>("/api/v1/products/search?pageSize=5");

        Assert.Equal(200, envelope.Code);
        Assert.NotNull(envelope.Data);
        Assert.True(envelope.Data!.TotalHits >= 40, $"种子数据应有 40+ 条，实际 {envelope.Data.TotalHits}");
        Assert.Equal(5, envelope.Data.Hits.Count);
    }

    [Fact]
    public async Task Search_ChineseKeyword_ReturnsHighlightedHits()
    {
        var envelope = await fixture.GetEnvelopeAsync<SearchResultDto>(
            "/api/v1/products/search?q=" + Uri.EscapeDataString("耳机"));

        Assert.Equal(200, envelope.Code);
        Assert.NotNull(envelope.Data);
        Assert.True(envelope.Data!.TotalHits > 0);
        Assert.Contains(envelope.Data.Hits, hit => hit.Highlighted.ContainsKey("name"));
    }

    [Fact]
    public async Task Search_PriceFilterAndSort_RespectsBoundaries()
    {
        var envelope = await fixture.GetEnvelopeAsync<SearchResultDto>(
            "/api/v1/products/search?priceMin=1000&priceMax=2000&sort=price_asc&pageSize=50");

        Assert.Equal(200, envelope.Code);
        var hits = envelope.Data!.Hits;
        Assert.NotEmpty(hits);
        Assert.All(hits, hit => Assert.InRange(hit.Price, 1000m, 2000m));

        var prices = hits.Select(h => h.Price).ToList();
        Assert.Equal(prices.OrderBy(p => p), prices);
    }

    [Fact]
    public async Task Create_WithSync_IsImmediatelySearchable()
    {
        var request = new
        {
            sku = $"E2E-{Guid.NewGuid():N}"[..16],
            name = "集成测试 · 便携显示器 15.6 英寸",
            subtitle = "type-c 一线连",
            brand = "TestBrand",
            categoryId = "laptop",
            price = 1299m,
            stock = 8,
            sales = 0,
            rating = 4.4m,
            description = "",
            tags = new[] { "显示器", "便携" },
            isOnSale = false
        };

        var createResponse = await fixture.Client.PostAsJsonAsync("/api/v1/products?sync=true", request);
        var createEnvelope = await TestHttp.DeserializeAsync<ProductDto>(createResponse);

        Assert.Equal(200, createEnvelope.Code);
        Assert.NotNull(createEnvelope.Data);

        var searchEnvelope = await fixture.GetEnvelopeAsync<SearchResultDto>(
            "/api/v1/products/search?q=" + Uri.EscapeDataString("便携显示器"));

        Assert.Equal(200, searchEnvelope.Code);
        Assert.Contains(searchEnvelope.Data!.Hits, hit => hit.Id == createEnvelope.Data!.Id);
    }

    [Fact]
    public async Task Get_MissingProduct_ReturnsBusinessCodeWithHttp200()
    {
        var response = await fixture.Client.GetAsync("/api/v1/products/does-not-exist");
        var envelope = await TestHttp.DeserializeAsync<ProductDto>(response);

        // 全 200 契约的核心断言：HTTP 状态是 200，业务语义在 code 里
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(40002, envelope.Code);
        Assert.Null(envelope.Data);
    }

    [Fact]
    public async Task UnknownRoute_IsNormalizedToBusinessCode()
    {
        var response = await fixture.Client.GetAsync("/api/v1/definitely-not-here");
        var envelope = await TestHttp.DeserializeAsync<object>(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(40005, envelope.Code);
    }
}

internal static class TestHttp
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static async Task<ApiEnvelope<T>> GetEnvelopeAsync<T>(this MeilisearchFixture fixture, string url)
    {
        var response = await fixture.Client.GetAsync(url);
        return await DeserializeAsync<T>(response);
    }

    public static async Task<ApiEnvelope<T>> DeserializeAsync<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        var envelope = JsonSerializer.Deserialize<ApiEnvelope<T>>(json, Options);

        Assert.NotNull(envelope);
        return envelope!;
    }
}
