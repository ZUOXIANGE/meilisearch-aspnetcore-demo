using MeiliShop.Application.Abstractions;
using MeiliShop.Domain.Categories;
using MeiliShop.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace MeiliShop.Infrastructure.Persistence;

public sealed class ProductRepository(MeiliShopDbContext dbContext) : IProductRepository
{
    public Task<Product?> FindByIdAsync(string id, CancellationToken cancellationToken)
        => dbContext.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<bool> SkuExistsAsync(string sku, string? excludeProductId, CancellationToken cancellationToken)
        => dbContext.Products.AnyAsync(
            p => p.Sku == sku && (excludeProductId == null || p.Id != excludeProductId),
            cancellationToken);

    public async Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken)
    {
        // SQLite 不支持在 SQL 侧对 DateTimeOffset 列 ORDER BY（EF Core 会抛 NotSupportedException）。
        // 重建索引本来就要全表扫描，这里取回后在内存排序，代价可忽略。
        var products = await dbContext.Products.AsNoTracking().ToListAsync(cancellationToken);
        return products.OrderBy(p => p.CreatedAt).ToList();
    }

    public void Add(Product product) => dbContext.Products.Add(product);

    public void Remove(Product product) => dbContext.Products.Remove(product);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}

public sealed class CategoryRepository(MeiliShopDbContext dbContext) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken)
        => await dbContext.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(cancellationToken);
}
