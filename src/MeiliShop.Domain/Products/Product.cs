namespace MeiliShop.Domain.Products;

/// <summary>
/// 商品聚合根。
/// 不变量全部在 <see cref="Create"/> / <see cref="Update"/> 中强制，
/// 任何绕过这两处入口的赋值路径都不被允许（属性均为 private set）。
/// </summary>
public sealed class Product
{
    private Product() { }

    private Product(
        string id,
        string sku,
        string name,
        string subtitle,
        string brand,
        string categoryId,
        string categoryName,
        decimal price,
        int stock,
        int sales,
        decimal rating,
        string description,
        List<string> tags,
        bool isOnSale,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        Sku = sku;
        Name = name;
        Subtitle = subtitle;
        Brand = brand;
        CategoryId = categoryId;
        CategoryName = categoryName;
        Price = price;
        Stock = stock;
        Sales = sales;
        Rating = rating;
        Description = description;
        Tags = tags;
        IsOnSale = isOnSale;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    /// <summary>Meilisearch 主键。使用 32 位无连字符 GUID string，避免数字主键在序列化层的精度问题。</summary>
    public string Id { get; private set; } = string.Empty;

    public string Sku { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>副标题/卖点，参与搜索但权重低于 <see cref="Name"/>。</summary>
    public string Subtitle { get; private set; } = string.Empty;

    public string Brand { get; private set; } = string.Empty;

    public string CategoryId { get; private set; } = string.Empty;

    /// <summary>类目名称冗余存一份：搜索结果页无需回表，且可直接作为分面展示值。</summary>
    public string CategoryName { get; private set; } = string.Empty;

    public decimal Price { get; private set; }

    public int Stock { get; private set; }

    public int Sales { get; private set; }

    public decimal Rating { get; private set; }

    /// <summary>详情描述。刻意不放入 searchableAttributes，避免长文本污染 attribute 排名阶段。</summary>
    public string Description { get; private set; } = string.Empty;

    public List<string> Tags { get; private set; } = [];

    public bool IsOnSale { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>由库存推导，不落库、不进索引（索引侧用独立的 <c>inStock</c> 布尔字段做过滤）。</summary>
    public bool InStock => Stock > 0;

    public static Product Create(ProductDraft draft)
    {
        Validate(draft);

        var now = DateTimeOffset.UtcNow;
        return new Product(
            id: Guid.NewGuid().ToString("N"),
            sku: draft.Sku.Trim(),
            name: draft.Name.Trim(),
            subtitle: draft.Subtitle?.Trim() ?? string.Empty,
            brand: draft.Brand.Trim(),
            categoryId: draft.CategoryId.Trim(),
            categoryName: draft.CategoryName?.Trim() ?? string.Empty,
            price: decimal.Round(draft.Price, 2),
            stock: draft.Stock,
            sales: draft.Sales,
            rating: decimal.Round(draft.Rating, 1),
            description: draft.Description?.Trim() ?? string.Empty,
            tags: NormalizeTags(draft.Tags),
            isOnSale: draft.IsOnSale,
            createdAt: now,
            updatedAt: now);
    }

    /// <summary>全量覆盖更新（PUT 语义）。<see cref="Id"/>、<see cref="Sku"/> 不可变。</summary>
    public void Update(ProductDraft draft)
    {
        Validate(draft);

        Name = draft.Name.Trim();
        Subtitle = draft.Subtitle?.Trim() ?? string.Empty;
        Brand = draft.Brand.Trim();
        CategoryId = draft.CategoryId.Trim();
        CategoryName = draft.CategoryName?.Trim() ?? string.Empty;
        Price = decimal.Round(draft.Price, 2);
        Stock = draft.Stock;
        Sales = draft.Sales;
        Rating = decimal.Round(draft.Rating, 1);
        Description = draft.Description?.Trim() ?? string.Empty;
        Tags = NormalizeTags(draft.Tags);
        IsOnSale = draft.IsOnSale;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static void Validate(ProductDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (string.IsNullOrWhiteSpace(draft.Sku))
        {
            throw new DomainException("product.sku.required", "SKU 不能为空");
        }

        if (draft.Sku.Length > 64 || draft.Sku.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '_')))
        {
            throw new DomainException("product.sku.invalid", "SKU 最长 64 位，且只能包含字母、数字、- 与 _");
        }

        if (string.IsNullOrWhiteSpace(draft.Name) || draft.Name.Trim().Length < 2)
        {
            throw new DomainException("product.name.too_short", "商品名称至少 2 个字符");
        }

        if (draft.Name.Trim().Length > 120)
        {
            throw new DomainException("product.name.too_long", "商品名称最长 120 个字符");
        }

        if (string.IsNullOrWhiteSpace(draft.Brand))
        {
            throw new DomainException("product.brand.required", "品牌不能为空");
        }

        if (string.IsNullOrWhiteSpace(draft.CategoryId))
        {
            throw new DomainException("product.category.required", "类目不能为空");
        }

        if (draft.Price <= 0m)
        {
            throw new DomainException("product.price.invalid", "价格必须大于 0");
        }

        if (draft.Price > 10_000_000m)
        {
            throw new DomainException("product.price.invalid", "价格超出上限（1000 万）");
        }

        if (draft.Stock < 0)
        {
            throw new DomainException("product.stock.invalid", "库存不能为负数");
        }

        if (draft.Sales < 0)
        {
            throw new DomainException("product.sales.invalid", "销量不能为负数");
        }

        if (draft.Rating is < 0m or > 5m)
        {
            throw new DomainException("product.rating.invalid", "评分必须在 0~5 之间");
        }
    }

    private static List<string> NormalizeTags(IReadOnlyCollection<string>? tags)
    {
        if (tags is null || tags.Count == 0)
        {
            return [];
        }

        var normalized = tags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();

        if (normalized.Any(t => t.Length > 20))
        {
            throw new DomainException("product.tags.too_long", "单个标签最长 20 个字符");
        }

        return normalized;
    }
}
