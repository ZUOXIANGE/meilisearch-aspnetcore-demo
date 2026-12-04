using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using MeiliShop.Application.Abstractions;
using MeiliShop.Application.Common;
using MeiliShop.Application.Search;
using MeiliShop.Infrastructure.Diagnostics;
using Meilisearch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MeiliIndex = Meilisearch.Index;

namespace MeiliShop.Infrastructure.Search;

/// <summary>
/// Meilisearch 检索适配器。
/// <para>
/// 职责边界：把应用层语义翻译成 Meilisearch 查询与任务，把引擎错误翻译成业务码。
/// 不在这里做业务校验（属于应用层），也不让 Meilisearch 类型泄漏到上层。
/// </para>
/// </summary>
public sealed class MeilisearchProductIndex(
    MeilisearchClient client,
    IOptions<MeilisearchOptions> options,
    ILogger<MeilisearchProductIndex> logger) : IProductSearchIndex
{
    private readonly MeilisearchOptions _options = options.Value;

    private MeiliIndex CurrentIndex => client.Index(_options.IndexUid);

    public async Task EnsureReadyAsync(CancellationToken cancellationToken)
    {
        await WaitUntilHealthyAsync(cancellationToken);

        if (!await IndexExistsAsync(cancellationToken))
        {
            logger.LogInformation("索引 {IndexUid} 不存在，创建中", _options.IndexUid);
            var createTask = await client.CreateIndexAsync(_options.IndexUid, "id", cancellationToken);
            await WaitForTaskAsync(createTask.TaskUid, cancellationToken);
        }

        await ProductIndexSettings.ApplyAsync(CurrentIndex, _options.TaskTimeoutMs, cancellationToken);
        logger.LogInformation("索引 {IndexUid} 设置已就绪", _options.IndexUid);
    }

    public async Task<SearchOutcome> SearchAsync(SearchProductsQuery query, CancellationToken cancellationToken)
    {
        var page = query.NormalizedPage;
        var pageSize = query.NormalizedPageSize;
        var filter = FilterExpressionBuilder.Build(query);
        var sort = FilterExpressionBuilder.BuildSort(query.Sort);

        using var activity = SearchDiagnostics.ActivitySource.StartActivity("product.search", ActivityKind.Server);
        activity?.SetTag("search.keyword", query.Keyword ?? string.Empty);
        activity?.SetTag("search.page", page);
        activity?.SetTag("search.page_size", pageSize);
        activity?.SetTag("search.sort", query.Sort.ToString());
        activity?.SetTag("search.filter", filter);

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var searchQuery = new SearchQuery
            {
                Limit = pageSize,
                Offset = (page - 1) * pageSize,
                // 只高亮会展示的字段：高亮字段越多，引擎要回传的 _formatted 体积越大
                AttributesToHighlight = ["name", "subtitle"],
                HighlightPreTag = "<mark>",
                HighlightPostTag = "</mark>",
                // 一次请求同时拿结果与分面，供筛选面板渲染，省掉一次往返
                Facets = ["categoryId", "brand"],
                ShowRankingScore = true
            };

            if (!string.IsNullOrEmpty(filter))
            {
                searchQuery.Filter = filter;
            }

            if (sort is not null)
            {
                searchQuery.Sort = sort;
            }

            var raw = await CurrentIndex.SearchAsync<ProductIndexDocument>(
                query.Keyword?.Trim() ?? string.Empty,
                searchQuery,
                cancellationToken);

            // 用 Limit/Offset 时返回 SearchResult<T>；用 HitsPerPage/Page 时返回 PaginatedSearchResult<T>。
            // 这里固定用前者，因此类型不符即为契约被破坏，直接失败而不是猜测。
            if (raw is not SearchResult<ProductIndexDocument> result)
            {
                throw new BusinessException(BizCodes.SearchUnavailable, "检索引擎返回了非预期的分页模型");
            }

            stopwatch.Stop();

            var hits = result.Hits.Select(MapHit).ToList();
            var totalHits = result.EstimatedTotalHits;
            var totalPages = totalHits == 0 ? 0 : (int)Math.Ceiling((double)totalHits / pageSize);

            activity?.SetTag("search.hits", hits.Count);
            activity?.SetTag("search.total_hits", totalHits);
            activity?.SetTag("search.engine_ms", result.ProcessingTimeMs);
            activity?.SetStatus(ActivityStatusCode.Ok);

            SearchDiagnostics.SearchRequests.Add(1, new KeyValuePair<string, object?>("outcome", "success"));
            SearchDiagnostics.SearchDuration.Record(stopwatch.Elapsed.TotalMilliseconds);

            return new SearchOutcome(
                hits,
                totalHits,
                page,
                pageSize,
                totalPages,
                result.ProcessingTimeMs,
                result.FacetDistribution);
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            stopwatch.Stop();
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);

            SearchDiagnostics.SearchRequests.Add(1, new KeyValuePair<string, object?>("outcome", "failed"));
            SearchDiagnostics.SearchDuration.Record(stopwatch.Elapsed.TotalMilliseconds);

            throw Translate(exception);
        }
    }

    public async Task<IReadOnlyList<FacetBucket>> GetFacetsAsync(SearchProductsQuery query, CancellationToken cancellationToken)
    {
        var filter = FilterExpressionBuilder.Build(query);

        try
        {
            var searchQuery = new SearchQuery
            {
                // 只需要分面分布，limit 取最小值以降低回传体积
                Limit = 1,
                Facets = ["categoryId", "brand"],
                AttributesToHighlight = []
            };

            if (!string.IsNullOrEmpty(filter))
            {
                searchQuery.Filter = filter;
            }

            var raw = await CurrentIndex.SearchAsync<ProductIndexDocument>(
                query.Keyword?.Trim() ?? string.Empty,
                searchQuery,
                cancellationToken);

            if (raw is not SearchResult<ProductIndexDocument> result)
            {
                throw new BusinessException(BizCodes.SearchUnavailable, "检索引擎返回了非预期的分页模型");
            }

            return result.FacetDistribution
                .SelectMany(kv => kv.Value.Select(v => new FacetBucket(kv.Key, v.Key, v.Value)))
                .OrderByDescending(b => b.Count)
                .ToList();
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            throw Translate(exception);
        }
    }

    public async Task IndexDocumentsAsync(
        IReadOnlyCollection<ProductIndexDocument> documents,
        CancellationToken cancellationToken)
    {
        if (documents.Count == 0)
        {
            return;
        }

        try
        {
            var task = await CurrentIndex.AddDocumentsAsync(documents, "id", cancellationToken);
            await WaitForTaskAsync(task.TaskUid, cancellationToken);

            SearchDiagnostics.IndexSyncTotal.Add(1, new KeyValuePair<string, object?>("op", "upsert"));
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            throw Translate(exception);
        }
    }

    public async Task DeleteDocumentsAsync(IReadOnlyCollection<string> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return;
        }

        try
        {
            var task = await CurrentIndex.DeleteDocumentsAsync(productIds, cancellationToken);
            await WaitForTaskAsync(task.TaskUid, cancellationToken);

            SearchDiagnostics.IndexSyncTotal.Add(1, new KeyValuePair<string, object?>("op", "delete"));
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            throw Translate(exception);
        }
    }

    /// <summary>
    /// 全量重建：写影子索引 → swap → 删影子。
    /// <para>
    /// 不使用 <c>DeleteAllDocumentsAsync</c> + 重灌：那会让重建期间搜索结果为空。
    /// swap 是原子的，重建全程线上索引始终可查。
    /// </para>
    /// </summary>
    public async Task RebuildAsync(
        IReadOnlyCollection<ProductIndexDocument> documents,
        CancellationToken cancellationToken)
    {
        // Meilisearch 的 uid 上限 400 字符，这里约 50 字符，无需截断
        var shadowUid = $"{_options.IndexUid}_rebuild_{Guid.NewGuid():N}";

        try
        {
            var createTask = await client.CreateIndexAsync(shadowUid, "id", cancellationToken);
            await WaitForTaskAsync(createTask.TaskUid, cancellationToken);

            var shadowIndex = client.Index(shadowUid);
            await ProductIndexSettings.ApplyAsync(shadowIndex, _options.TaskTimeoutMs, cancellationToken);

            if (documents.Count > 0)
            {
                var addTask = await shadowIndex.AddDocumentsAsync(documents, "id", cancellationToken);
                await WaitForTaskAsync(addTask.TaskUid, cancellationToken);
            }

            // 原子交换：swap 后 products 指向新数据，影子索引持有旧数据
            var swapTask = await client.SwapIndexesAsync(
                [new IndexSwap(_options.IndexUid, shadowUid)],
                cancellationToken);
            await WaitForTaskAsync(swapTask.TaskUid, cancellationToken);

            // 影子索引此刻是旧数据，删除失败不影响正确性，降级为告警
            try
            {
                var deleteTask = await client.DeleteIndexAsync(shadowUid, cancellationToken);
                await WaitForTaskAsync(deleteTask.TaskUid, cancellationToken);
            }
            catch (Exception cleanupException)
            {
                logger.LogWarning(cleanupException, "重建完成但清理影子索引 {ShadowUid} 失败，可稍后手工删除", shadowUid);
            }

            SearchDiagnostics.IndexSyncTotal.Add(1, new KeyValuePair<string, object?>("op", "rebuild"));
            logger.LogInformation("索引重建完成：{Count} 条文档已 swap 到 {IndexUid}", documents.Count, _options.IndexUid);
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            throw Translate(exception);
        }
    }

    public async Task<SearchIndexStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            var version = await client.GetVersionAsync(cancellationToken);

            try
            {
                var stats = await CurrentIndex.GetStatsAsync(cancellationToken);
                return new SearchIndexStatus(
                    _options.IndexUid,
                    stats.NumberOfDocuments,
                    stats.IsIndexing,
                    version.Version,
                    IsReady: true);
            }
            catch (MeilisearchApiError)
            {
                // 索引尚未创建：返回未就绪而不是抛错，便于前端展示引导信息
                return new SearchIndexStatus(_options.IndexUid, 0, false, version.Version, IsReady: false);
            }
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            throw Translate(exception);
        }
    }

    private async Task WaitUntilHealthyAsync(CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(_options.ReadyTimeoutSeconds);
        var delay = TimeSpan.FromMilliseconds(200);

        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                await client.HealthAsync(cancellationToken);
                return;
            }
            catch (Exception exception) when (exception is MeilisearchCommunicationError or MeilisearchTimeoutError or HttpRequestException)
            {
                logger.LogInformation("等待 Meilisearch 就绪：{Reason}", exception.Message);
                await Task.Delay(delay, cancellationToken);
                delay = TimeSpan.FromMilliseconds(Math.Min(delay.TotalMilliseconds * 2, 2000));
            }
        }

        throw new BusinessException(BizCodes.IndexNotReady, "检索引擎未在预期时间内就绪");
    }

    private async Task<bool> IndexExistsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await client.GetIndexAsync(_options.IndexUid, cancellationToken);
            return true;
        }
        catch (MeilisearchApiError)
        {
            return false;
        }
    }

    private async Task WaitForTaskAsync(int taskUid, CancellationToken cancellationToken)
    {
        var resource = await client.WaitForTaskAsync(taskUid, _options.TaskTimeoutMs, 50, cancellationToken);

        if (resource.Status == TaskInfoStatus.Succeeded)
        {
            return;
        }

        var detail = resource.Error is { Count: > 0 } error
            ? string.Join("; ", error.Select(kv => $"{kv.Key}={kv.Value}"))
            : "no-error-detail";

        // 详细信息只进日志，响应里返回固定文案，避免把引擎内部结构回传给客户端
        logger.LogError(
            "Meilisearch 任务失败：taskUid={TaskUid}, status={Status}, type={Type}, detail={Detail}",
            taskUid,
            resource.Status,
            resource.Type,
            detail);

        throw new BusinessException(BizCodes.IndexSyncFailed, "索引任务执行失败");
    }

    private static ProductSearchHit MapHit(ProductIndexDocument document)
    {
        var highlighted = new Dictionary<string, string>(StringComparer.Ordinal);
        if (document.Formatted is not null)
        {
            foreach (var (field, value) in document.Formatted)
            {
                if (value.ValueKind == JsonValueKind.String && value.GetString() is { } text)
                {
                    highlighted[field] = text;
                }
            }
        }

        return new ProductSearchHit(
            document.Id,
            document.Sku,
            document.Name,
            document.Subtitle,
            document.Brand,
            document.CategoryId,
            document.CategoryName,
            document.Price,
            document.Stock,
            document.InStock,
            document.Sales,
            document.Rating,
            document.Tags,
            document.IsOnSale,
            document.CreatedAt,
            highlighted);
    }

    /// <summary>
    /// 引擎异常 → 业务码。所有对外文案固定，原始异常只进日志。
    /// </summary>
    private BusinessException Translate(Exception exception)
    {
        var (code, message) = exception switch
        {
            MeilisearchApiError api => (BizCodes.SearchUnavailable, $"检索引擎返回错误（{api.Code}）"),
            MeilisearchCommunicationError => (BizCodes.SearchUnavailable, "检索引擎不可达"),
            MeilisearchTimeoutError => (BizCodes.SearchUnavailable, "检索引擎响应超时"),
            TaskCanceledException => (BizCodes.SearchUnavailable, "检索请求超时"),
            _ => (BizCodes.IndexSyncFailed, "索引操作失败")
        };

        logger.LogError(exception, "Meilisearch 调用失败，映射为业务码 {Code}（{Message}）", code, message);

        return new BusinessException(code, message);
    }
}
