namespace MeiliShop.Application.Search;

/// <summary>
/// 排序方式。映射到 Meilisearch 的 sort 参数语法 <c>field:asc|desc</c>，
/// 只有出现在索引 sortableAttributes 中的字段才允许排序，否则引擎会直接返回错误。
/// </summary>
public enum ProductSortOption
{
    /// <summary>相关度优先：走 rankingRules，不传 sort。</summary>
    Relevance = 0,
    PriceAsc = 1,
    PriceDesc = 2,
    SalesDesc = 3,
    RatingDesc = 4,
    Newest = 5
}

/// <summary>搜索用例的输入。</summary>
public sealed record SearchProductsQuery
{
    public string? Keyword { get; init; }

    public string? CategoryId { get; init; }

    public string? Brand { get; init; }

    public decimal? PriceMin { get; init; }

    public decimal? PriceMax { get; init; }

    /// <summary>true=仅有货，false=仅无货，null=不限。</summary>
    public bool? InStock { get; init; }

    public bool? OnSale { get; init; }

    public IReadOnlyCollection<string>? Tags { get; init; }

    public ProductSortOption Sort { get; init; } = ProductSortOption.Relevance;

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;

    public const int MaxPageSize = 100;

    public int NormalizedPage => Page < 1 ? 1 : Page;

    public int NormalizedPageSize => PageSize switch
    {
        < 1 => 20,
        > MaxPageSize => MaxPageSize,
        _ => PageSize
    };
}
