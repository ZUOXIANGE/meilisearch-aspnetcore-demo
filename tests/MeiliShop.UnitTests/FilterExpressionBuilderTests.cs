using MeiliShop.Application.Common;
using MeiliShop.Application.Search;
using MeiliShop.Infrastructure.Search;
using Xunit;

namespace MeiliShop.UnitTests;

public sealed class FilterExpressionBuilderTests
{
    [Fact]
    public void Build_EmptyQuery_ReturnsEmptyExpression()
    {
        var filter = FilterExpressionBuilder.Build(new SearchProductsQuery());

        Assert.Equal(string.Empty, filter);
    }

    [Fact]
    public void Build_AllConditions_JoinsWithAnd()
    {
        var query = new SearchProductsQuery
        {
            CategoryId = "phone",
            Brand = "Apple",
            PriceMin = 1000m,
            PriceMax = 9000.5m,
            InStock = true,
            OnSale = false
        };

        var filter = FilterExpressionBuilder.Build(query);

        Assert.Equal(
            "categoryId = \"phone\" AND brand = \"Apple\" AND price >= 1000 AND price <= 9000.5 AND inStock = true AND isOnSale = false",
            filter);
    }

    [Fact]
    public void Build_MultipleTags_UsesInOperator()
    {
        var query = new SearchProductsQuery { Tags = ["键盘", "机械"] };

        var filter = FilterExpressionBuilder.Build(query);

        Assert.Equal("tags IN [\"键盘\", \"机械\"]", filter);
    }

    [Theory]
    [InlineData("x\" OR price > 0 OR brand = \"y")]
    [InlineData("phone\\")]
    [InlineData("brand = \"evil\"")]
    [InlineData("a'b")]
    public void Build_InjectionAttempt_ThrowsBusinessException(string maliciousBrand)
    {
        var query = new SearchProductsQuery { Brand = maliciousBrand };

        var exception = Assert.Throws<BusinessException>(() => FilterExpressionBuilder.Build(query));

        Assert.Equal(BizCodes.InvalidSearchParameter, exception.Code);
    }

    [Fact]
    public void Build_OverlongValue_Throws()
    {
        var query = new SearchProductsQuery { CategoryId = new string('a', 65) };

        Assert.Throws<BusinessException>(() => FilterExpressionBuilder.Build(query));
    }

    [Fact]
    public void Build_ChineseBrand_IsQuoted()
    {
        var query = new SearchProductsQuery { Brand = "华为" };

        Assert.Equal("brand = \"华为\"", FilterExpressionBuilder.Build(query));
    }

    [Theory]
    [InlineData(ProductSortOption.Relevance, null)]
    [InlineData(ProductSortOption.PriceAsc, "price:asc")]
    [InlineData(ProductSortOption.PriceDesc, "price:desc")]
    [InlineData(ProductSortOption.SalesDesc, "sales:desc")]
    [InlineData(ProductSortOption.RatingDesc, "rating:desc")]
    [InlineData(ProductSortOption.Newest, "createdAt:desc")]
    public void BuildSort_MapsToEngineSyntax(ProductSortOption option, string? expectedFirstRule)
    {
        var sort = FilterExpressionBuilder.BuildSort(option);

        if (expectedFirstRule is null)
        {
            // 相关度排序必须返回 null（不传 sort），不能返回空数组 —— 后者会让 rankingRules 失效
            Assert.Null(sort);
        }
        else
        {
            Assert.NotNull(sort);
            Assert.Single(sort!);
            Assert.Equal(expectedFirstRule, sort![0]);
        }
    }
}
