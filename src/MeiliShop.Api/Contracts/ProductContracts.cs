using MeiliShop.Application.Abstractions;
using MeiliShop.Application.Common;
using MeiliShop.Application.Search;
using MeiliShop.Domain.Products;

namespace MeiliShop.Api.Contracts;

/// <summary>搜索入参。用 query string 传递，故为可空属性 + <c>[AsParameters]</c> 绑定。</summary>
public sealed class SearchProductsRequest
{
    /// <summary>关键词。支持 typo 容错（如「蓝耳」可命中「蓝牙耳机」）。</summary>
    public string? Q { get; init; }

    public string? CategoryId { get; init; }

    public string? Brand { get; init; }

    public decimal? PriceMin { get; init; }

    public decimal? PriceMax { get; init; }

    /// <summary>true=仅有货，false=仅无货，null=不限。</summary>
    public bool? InStock { get; init; }

    public bool? OnSale { get; init; }

    /// <summary>逗号分隔的标签，语义为「任一命中」。</summary>
    public string? Tags { get; init; }

    /// <summary>relevance | price_asc | price_desc | sales_desc | rating_desc | newest</summary>
    public string? Sort { get; init; }

    /// <summary>
    /// 注意：<c>[AsParameters]</c> 不识别 init 属性的默认值，声明为非空 int 会强制客户端必须传参。
    /// 因此这里用可空类型，默认值在 <see cref="ProductContracts.ToQuery"/> 中补齐。
    /// </summary>
    public int? Page { get; init; }

    public int? PageSize { get; init; }
}

public sealed record CreateProductRequest(
    string Sku,
    string Name,
    string? Subtitle,
    string Brand,
    string CategoryId,
    decimal Price,
    int Stock,
    int Sales,
    decimal Rating,
    string? Description,
    string[]? Tags,
    bool IsOnSale);

public sealed record UpdateProductRequest(
    string Sku,
    string Name,
    string? Subtitle,
    string Brand,
    string CategoryId,
    decimal Price,
    int Stock,
    int Sales,
    decimal Rating,
    string? Description,
    string[]? Tags,
    bool IsOnSale);

public sealed record ProductDto(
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
    DateTimeOffset UpdatedAt);

public sealed record SearchHitDto(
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
    /// <summary>字段名 → 含 &lt;mark&gt; 标签的片段。前端必须按标签白名单重建，禁止直接 innerHTML。</summary>
    IReadOnlyDictionary<string, string> Highlighted);

public sealed record SearchResultDto(
    IReadOnlyList<SearchHitDto> Hits,
    int TotalHits,
    int Page,
    int PageSize,
    int TotalPages,
    int ProcessingTimeMs,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Facets);

public sealed record FacetDto(string Field, string Value, int Count);

public sealed record CategoryDto(string Id, string Name);

public sealed record IndexStatusDto(
    string IndexUid,
    int NumberOfDocuments,
    bool IsIndexing,
    string EngineVersion,
    bool IsReady);

public sealed record ReindexResultDto(int IndexedDocuments, string Message);

/// <summary>契约 ↔ 领域/应用模型的映射。集中在此，端点里不出现手写字段搬运。</summary>
public static class ProductContracts
{
    public const string SortRelevance = "relevance";
    public const string SortPriceAsc = "price_asc";
    public const string SortPriceDesc = "price_desc";
    public const string SortSalesDesc = "sales_desc";
    public const string SortRatingDesc = "rating_desc";
    public const string SortNewest = "newest";

    public static SearchProductsQuery ToQuery(this SearchProductsRequest request) => new()
    {
        Keyword = string.IsNullOrWhiteSpace(request.Q) ? null : request.Q.Trim(),
        CategoryId = string.IsNullOrWhiteSpace(request.CategoryId) ? null : request.CategoryId.Trim(),
        Brand = string.IsNullOrWhiteSpace(request.Brand) ? null : request.Brand.Trim(),
        PriceMin = request.PriceMin,
        PriceMax = request.PriceMax,
        InStock = request.InStock,
        OnSale = request.OnSale,
        Tags = string.IsNullOrWhiteSpace(request.Tags)
            ? null
            : request.Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        Sort = ParseSort(request.Sort),
        Page = request.Page ?? 1,
        PageSize = request.PageSize ?? 20
    };

    public static ProductSortOption ParseSort(string? sort) => sort?.Trim().ToLowerInvariant() switch
    {
        null or "" or SortRelevance => ProductSortOption.Relevance,
        SortPriceAsc => ProductSortOption.PriceAsc,
        SortPriceDesc => ProductSortOption.PriceDesc,
        SortSalesDesc => ProductSortOption.SalesDesc,
        SortRatingDesc => ProductSortOption.RatingDesc,
        SortNewest => ProductSortOption.Newest,
        _ => throw new BusinessException(
            BizCodes.InvalidSearchParameter,
            $"不支持的排序方式：{sort}（可选：{SortRelevance}/{SortPriceAsc}/{SortPriceDesc}/{SortSalesDesc}/{SortRatingDesc}/{SortNewest}）")
    };

    public static ProductDto ToDto(this Product product) => new(
        product.Id,
        product.Sku,
        product.Name,
        product.Subtitle,
        product.Brand,
        product.CategoryId,
        product.CategoryName,
        product.Price,
        product.Stock,
        product.InStock,
        product.Sales,
        product.Rating,
        product.Tags,
        product.IsOnSale,
        product.CreatedAt,
        product.UpdatedAt);

    public static SearchHitDto ToDto(this ProductSearchHit hit) => new(
        hit.Id,
        hit.Sku,
        hit.Name,
        hit.Subtitle,
        hit.Brand,
        hit.CategoryId,
        hit.CategoryName,
        hit.Price,
        hit.Stock,
        hit.InStock,
        hit.Sales,
        hit.Rating,
        hit.Tags,
        hit.IsOnSale,
        hit.CreatedAt,
        hit.Highlighted);

    public static SearchResultDto ToDto(this SearchOutcome outcome) => new(
        outcome.Hits.Select(h => h.ToDto()).ToList(),
        outcome.TotalHits,
        outcome.Page,
        outcome.PageSize,
        outcome.TotalPages,
        outcome.ProcessingTimeMs,
        outcome.Facets);
}
