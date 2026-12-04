using System.Text.Json;
using MeiliShop.Domain.Categories;
using MeiliShop.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MeiliShop.Infrastructure.Persistence;

/// <summary>
/// 商品主库（SQLite）。这是唯一事实来源，Meilisearch 只是它的检索投影。
/// </summary>
public sealed class MeiliShopDbContext(DbContextOptions<MeiliShopDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();

    public DbSet<Category> Categories => Set<Category>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(builder =>
        {
            builder.ToTable("products");
            builder.HasKey(p => p.Id);

            builder.Property(p => p.Id).HasMaxLength(32);
            builder.Property(p => p.Sku).HasMaxLength(64).IsRequired();
            builder.HasIndex(p => p.Sku).IsUnique();
            builder.Property(p => p.Name).HasMaxLength(120).IsRequired();
            builder.Property(p => p.Subtitle).HasMaxLength(200);
            builder.Property(p => p.Brand).HasMaxLength(64).IsRequired();
            builder.Property(p => p.CategoryId).HasMaxLength(32).IsRequired();
            builder.Property(p => p.CategoryName).HasMaxLength(64);
            builder.Property(p => p.Description).HasMaxLength(2000);

            // SQLite 无原生 decimal，EF Core 以 TEXT 存储。本示例的价格排序与区间过滤均在
            // Meilisearch 侧完成，主库不做价格比较，因此精度损失不影响正确性。
            builder.Property(p => p.Price).HasPrecision(18, 2);
            builder.Property(p => p.Rating).HasPrecision(3, 1);

            // 标签列表：SQLite 无数组类型，序列化为 JSON 文本列
            var tagsConverter = new ValueConverter<List<string>, string>(
                value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
                json => JsonSerializer.Deserialize<List<string>>(json, (JsonSerializerOptions?)null) ?? new List<string>());

            var tagsComparer = new ValueComparer<List<string>>(
                (left, right) => left != null && right != null && left.SequenceEqual(right),
                value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
                value => value.ToList());

            builder.Property(p => p.Tags)
                .HasConversion(tagsConverter)
                .Metadata.SetValueComparer(tagsComparer);

            // 计算属性不落库
            builder.Ignore(p => p.InStock);

            builder.HasIndex(p => p.CategoryId);
        });

        modelBuilder.Entity<Category>(builder =>
        {
            builder.ToTable("categories");
            builder.HasKey(c => c.Id);
            builder.Property(c => c.Id).HasMaxLength(32);
            builder.Property(c => c.Name).HasMaxLength(64).IsRequired();
        });
    }
}
