using MeiliShop.Application.Abstractions;
using MeiliShop.Application.Search;
using MeiliShop.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MeiliShop.Infrastructure.Persistence;

/// <summary>
/// 启动引导：建库 → 灌种子 → 对齐索引。
/// <para>
/// 刻意实现为会阻塞启动的 <see cref="IHostedService"/>：演示场景下「打开页面就能搜」比「秒开但空结果」重要。
/// 引擎不可用时只降级告警，不阻断宿主启动——主库读写不应被检索故障拖死。
/// </para>
/// </summary>
public sealed class SearchBootstrapService(
    IServiceScopeFactory scopeFactory,
    IProductSearchIndex searchIndex,
    IOptions<MeilisearchOptions> options,
    ILogger<SearchBootstrapService> logger) : IHostedService
{
    private readonly MeilisearchOptions _options = options.Value;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_options.BootstrapOnStartup)
        {
            logger.LogInformation("已关闭启动引导（Meilisearch:BootstrapOnStartup=false）");
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<MeiliShopDbContext>();

            await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            await SeedAsync(dbContext, cancellationToken);

            await searchIndex.EnsureReadyAsync(cancellationToken);
            await AlignIndexAsync(dbContext, cancellationToken);
        }
        catch (Exception exception)
        {
            // 不抛：检索不可用不应阻断整个 API 启动。业务码 50001 会把原因如实告诉调用方。
            logger.LogError(
                exception,
                "启动引导失败：检索能力暂不可用（主库读写不受影响）。请确认 Meilisearch 已启动：docker compose up -d");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task SeedAsync(MeiliShopDbContext dbContext, CancellationToken cancellationToken)
    {
        if (!await dbContext.Categories.AnyAsync(cancellationToken))
        {
            dbContext.Categories.AddRange(SeedData.Categories());
        }

        if (!await dbContext.Products.AnyAsync(cancellationToken))
        {
            dbContext.Products.AddRange(SeedData.Products());
            logger.LogInformation("主库为空，写入种子商品数据");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task AlignIndexAsync(MeiliShopDbContext dbContext, CancellationToken cancellationToken)
    {
        var status = await searchIndex.GetStatusAsync(cancellationToken);
        var products = await dbContext.Products.AsNoTracking().ToListAsync(cancellationToken);

        if (status.IsReady && status.NumberOfDocuments == products.Count)
        {
            logger.LogInformation(
                "索引 {IndexUid} 已对齐：{Count} 条文档，引擎 {Version}",
                status.IndexUid,
                status.NumberOfDocuments,
                status.EngineVersion);
            return;
        }

        logger.LogInformation(
            "索引与主库不一致（索引 {Indexed} 条 / 主库 {Total} 条），执行全量重建",
            status.NumberOfDocuments,
            products.Count);

        var documents = products.Select(p => p.ToDocument()).ToArray();
        await searchIndex.RebuildAsync(documents, cancellationToken);
    }
}
