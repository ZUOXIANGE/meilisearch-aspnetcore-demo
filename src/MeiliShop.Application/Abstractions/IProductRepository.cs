using MeiliShop.Domain.Categories;
using MeiliShop.Domain.Products;

namespace MeiliShop.Application.Abstractions;

/// <summary>商品主库仓储（SQLite）。搜索索引不是主数据源，一切以这里为准。</summary>
public interface IProductRepository
{
    Task<Product?> FindByIdAsync(string id, CancellationToken cancellationToken);

    Task<bool> SkuExistsAsync(string sku, string? excludeProductId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken);

    void Add(Product product);

    void Remove(Product product);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken);
}
