using MeiliShop.Application.Common;
using MeiliShop.Application.Search;
using MeiliShop.Domain;
using MeiliShop.Domain.Products;
using Xunit;

namespace MeiliShop.UnitTests;

public sealed class ProductDomainTests
{
    private static ProductDraft ValidDraft(decimal price = 99m, int stock = 5) => new(
        Sku: "SKU-001",
        Name: "测试商品",
        Subtitle: "副标题",
        Brand: "测试品牌",
        CategoryId: "phone",
        CategoryName: "手机数码",
        Price: price,
        Stock: stock,
        Sales: 0,
        Rating: 4.5m,
        Description: "描述",
        Tags: ["标签A", "标签A", " 标签B "],
        IsOnSale: false);

    [Fact]
    public void Create_ValidDraft_NormalizesTags()
    {
        var product = Product.Create(ValidDraft());

        // 去重（忽略大小写）+ 去空白 + 保留顺序
        Assert.Equal(["标签A", "标签B"], product.Tags);
        Assert.False(string.IsNullOrWhiteSpace(product.Id));
        Assert.Equal(32, product.Id.Length);
    }

    [Fact]
    public void Create_ZeroPrice_Throws()
    {
        var exception = Assert.Throws<DomainException>(() => Product.Create(ValidDraft(price: 0m)));
        Assert.Equal("product.price.invalid", exception.Rule);
    }

    [Fact]
    public void Create_NegativeStock_Throws()
    {
        var exception = Assert.Throws<DomainException>(() => Product.Create(ValidDraft(stock: -1)));
        Assert.Equal("product.stock.invalid", exception.Rule);
    }

    [Fact]
    public void Create_InvalidSku_Throws()
    {
        var draft = ValidDraft() with { Sku = "SKU 001#" };
        Assert.Throws<DomainException>(() => Product.Create(draft));
    }

    [Fact]
    public void Update_ChangesFieldsAndTimestamp()
    {
        var product = Product.Create(ValidDraft());
        var createdAt = product.CreatedAt;

        product.Update(ValidDraft(price: 199m, stock: 0));

        Assert.Equal(199m, product.Price);
        Assert.False(product.InStock);
        Assert.Equal(createdAt, product.CreatedAt);
        Assert.True(product.UpdatedAt >= createdAt);
    }

    [Fact]
    public void InStock_DerivedFromStock()
    {
        Assert.True(Product.Create(ValidDraft(stock: 1)).InStock);
        Assert.False(Product.Create(ValidDraft(stock: 0)).InStock);
    }
}

public sealed class ProductContractsTests
{
    [Theory]
    [InlineData(null, ProductSortOption.Relevance)]
    [InlineData("", ProductSortOption.Relevance)]
    [InlineData("relevance", ProductSortOption.Relevance)]
    [InlineData("PRICE_ASC", ProductSortOption.PriceAsc)]
    [InlineData("price_desc", ProductSortOption.PriceDesc)]
    [InlineData("sales_desc", ProductSortOption.SalesDesc)]
    [InlineData("rating_desc", ProductSortOption.RatingDesc)]
    [InlineData("newest", ProductSortOption.Newest)]
    public void ParseSort_AcceptsKnownValues(string? input, ProductSortOption expected)
    {
        Assert.Equal(expected, MeiliShop.Api.Contracts.ProductContracts.ParseSort(input));
    }

    [Theory]
    [InlineData("price_hack")]
    [InlineData("; DROP TABLE products")]
    [InlineData("asc")]
    public void ParseSort_RejectsUnknownValues(string input)
    {
        var exception = Assert.Throws<BusinessException>(
            () => MeiliShop.Api.Contracts.ProductContracts.ParseSort(input));

        Assert.Equal(BizCodes.InvalidSearchParameter, exception.Code);
    }
}
