using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeiliShop.Application.Search;

/// <summary>
/// 写入 Meilisearch 的索引文档。
/// <para>
/// 所有字段都显式标注 <see cref="JsonPropertyNameAttribute"/>：Meilisearch .NET 客户端的
/// 序列化配置不由我们控制，一旦它切换到 camelCase（或反之）而字段名不匹配，
/// 索引设置里的 searchableAttributes / filterableAttributes 会静默失效——
/// 表现为「能搜到但筛选无效」，极难排查。显式标注消除这个不确定性。
/// </para>
/// <para>
/// 该类型是「搜索契约」：由应用层定义，基础设施层只负责序列化与推送。
/// </para>
/// </summary>
public sealed class ProductIndexDocument
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("sku")]
    public string Sku { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("subtitle")]
    public string Subtitle { get; init; } = string.Empty;

    [JsonPropertyName("brand")]
    public string Brand { get; init; } = string.Empty;

    [JsonPropertyName("categoryId")]
    public string CategoryId { get; init; } = string.Empty;

    [JsonPropertyName("categoryName")]
    public string CategoryName { get; init; } = string.Empty;

    [JsonPropertyName("price")]
    public decimal Price { get; init; }

    [JsonPropertyName("stock")]
    public int Stock { get; init; }

    /// <summary>冗余布尔字段：Meilisearch 无法直接对 <c>stock &gt; 0</c> 建过滤，必须预先物化。</summary>
    [JsonPropertyName("inStock")]
    public bool InStock { get; init; }

    [JsonPropertyName("sales")]
    public int Sales { get; init; }

    [JsonPropertyName("rating")]
    public decimal Rating { get; init; }

    [JsonPropertyName("tags")]
    public string[] Tags { get; init; } = [];

    [JsonPropertyName("isOnSale")]
    public bool IsOnSale { get; init; }

    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>命中高亮，仅出现在搜索结果中（Meilisearch 下划线元字段）。</summary>
    [JsonPropertyName("_formatted")]
    public Dictionary<string, JsonElement>? Formatted { get; init; }
}
