namespace MeiliShop.Domain.Categories;

/// <summary>商品类目。演示用固定类目表，支持作为分面（facet）聚合。</summary>
public sealed class Category
{
    private Category() { }

    private Category(string id, string name, int sortOrder)
    {
        Id = id;
        Name = name;
        SortOrder = sortOrder;
    }

    public string Id { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }

    public static Category Create(string id, string name, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new DomainException("category.id.required", "类目 Id 不能为空");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("category.name.required", "类目名称不能为空");
        }

        return new Category(id.Trim(), name.Trim(), sortOrder);
    }
}
