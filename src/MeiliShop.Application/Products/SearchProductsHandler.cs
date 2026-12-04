using MeiliShop.Application.Abstractions;
using MeiliShop.Application.Common;
using MeiliShop.Application.Search;

namespace MeiliShop.Application.Products;

/// <summary>
/// 搜索用例编排。校验与归一化在此完成，引擎适配器只负责翻译成 Meilisearch 查询。
/// </summary>
public sealed class SearchProductsHandler(IProductSearchIndex searchIndex)
{
    public async Task<SearchOutcome> HandleAsync(SearchProductsQuery query, CancellationToken cancellationToken)
    {
        if (query.PriceMin.HasValue && query.PriceMax.HasValue && query.PriceMin > query.PriceMax)
        {
            throw new BusinessException(BizCodes.InvalidSearchParameter, "价格区间无效：priceMin 不能大于 priceMax");
        }

        if (query.PriceMin is < 0m || query.PriceMax is < 0m)
        {
            throw new BusinessException(BizCodes.InvalidSearchParameter, "价格不能为负数");
        }

        return await searchIndex.SearchAsync(query, cancellationToken);
    }

    public Task<IReadOnlyList<FacetBucket>> HandleFacetsAsync(SearchProductsQuery query, CancellationToken cancellationToken)
        => searchIndex.GetFacetsAsync(query, cancellationToken);
}
