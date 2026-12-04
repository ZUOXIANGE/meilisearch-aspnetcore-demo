namespace MeiliShop.Domain.Products;

/// <summary>
/// 创建/更新商品的输入载体。放在领域层而非 Api 层，
/// 避免领域实体依赖传输模型（DTO 属于契约，Draft 属于领域入口）。
/// </summary>
public sealed record ProductDraft(
    string Sku,
    string Name,
    string? Subtitle,
    string Brand,
    string CategoryId,
    string? CategoryName,
    decimal Price,
    int Stock,
    int Sales,
    decimal Rating,
    string? Description,
    IReadOnlyCollection<string>? Tags,
    bool IsOnSale);
