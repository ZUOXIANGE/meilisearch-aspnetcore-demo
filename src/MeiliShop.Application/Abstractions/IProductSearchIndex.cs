using MeiliShop.Application.Search;

namespace MeiliShop.Application.Abstractions;

/// <summary>
/// 检索端口。实现方（基础设施层）负责与 Meilisearch 交互、序列化、任务等待与错误翻译。
/// 应用层只依赖这些语义，不依赖 Meilisearch SDK。
/// </summary>
public interface IProductSearchIndex
{
    /// <summary>等待引擎就绪并确保索引与设置存在。启动与重建时调用，内部幂等。</summary>
    Task EnsureReadyAsync(CancellationToken cancellationToken);

    Task<SearchOutcome> SearchAsync(SearchProductsQuery query, CancellationToken cancellationToken);

    Task<IReadOnlyList<FacetBucket>> GetFacetsAsync(SearchProductsQuery query, CancellationToken cancellationToken);

    /// <summary>增量 upsert（按 id 覆盖）。返回后不保证已可检索——索引写入是异步任务。</summary>
    Task IndexDocumentsAsync(IReadOnlyCollection<ProductIndexDocument> documents, CancellationToken cancellationToken);

    Task DeleteDocumentsAsync(IReadOnlyCollection<string> productIds, CancellationToken cancellationToken);

    /// <summary>全量重建：写入新索引 → swap 别名 → 删除旧索引，搜索期间零中断。</summary>
    Task RebuildAsync(IReadOnlyCollection<ProductIndexDocument> documents, CancellationToken cancellationToken);

    Task<SearchIndexStatus> GetStatusAsync(CancellationToken cancellationToken);
}
