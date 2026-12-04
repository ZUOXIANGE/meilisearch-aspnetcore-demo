using MeiliShop.Domain.Products;

namespace MeiliShop.Application.Search;

/// <summary>单条搜索命中。Infrastructure 层负责把引擎返回的多态结果归一化为该模型。</summary>
public sealed record ProductSearchHit(
    string Id,
    string Sku,
    string Name,
    string Subtitle,
    string Brand,
    string CategoryId,
    string CategoryName,
    decimal Price,
    int Stock,
    bool InStock,
    int Sales,
    decimal Rating,
    IReadOnlyList<string> Tags,
    bool IsOnSale,
    DateTimeOffset CreatedAt,
    /// <summary>字段名 → 带 &lt;em&gt; 标记的 HTML 片段。渲染前必须转义或按标签白名单重建，禁止直接 innerHTML。</summary>
    IReadOnlyDictionary<string, string> Highlighted);

/// <summary>搜索用例的输出。刻意不暴露 SDK 的 SearchResult 类型，避免 Meilisearch 类型泄漏到 Api 层。</summary>
public sealed record SearchOutcome(
    IReadOnlyList<ProductSearchHit> Hits,
    int TotalHits,
    int Page,
    int PageSize,
    int TotalPages,
    int ProcessingTimeMs,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Facets);

public sealed record FacetBucket(string Field, string Value, int Count);

public sealed record SearchIndexStatus(
    string IndexUid,
    int NumberOfDocuments,
    bool IsIndexing,
    string EngineVersion,
    bool IsReady);

/// <summary>把商品实体映射为索引文档。映射规则集中在此，避免各处复制字段顺序。</summary>
public static class ProductIndexDocumentMapper
{
    public static ProductIndexDocument ToDocument(this Product product) => new()
    {
        Id = product.Id,
        Sku = product.Sku,
        Name = product.Name,
        Subtitle = product.Subtitle,
        Brand = product.Brand,
        CategoryId = product.CategoryId,
        CategoryName = product.CategoryName,
        Price = product.Price,
        Stock = product.Stock,
        InStock = product.InStock,
        Sales = product.Sales,
        Rating = product.Rating,
        Tags = [.. product.Tags],
        IsOnSale = product.IsOnSale,
        CreatedAt = product.CreatedAt
    };
}
