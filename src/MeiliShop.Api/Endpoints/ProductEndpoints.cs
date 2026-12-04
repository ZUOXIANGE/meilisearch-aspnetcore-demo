using Asp.Versioning;
using Asp.Versioning.Builder;
using FluentValidation;
using MeiliShop.Api.Common;
using MeiliShop.Api.Contracts;
using MeiliShop.Api.Validators;
using MeiliShop.Application.Abstractions;
using MeiliShop.Application.Common;
using MeiliShop.Application.Products;
using MeiliShop.Domain.Products;
using Microsoft.AspNetCore.Mvc;

namespace MeiliShop.Api.Endpoints;

public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app, ApiVersionSet versionSet)
    {
        var group = app
            .MapGroup("/api/v{version:apiVersion}/products")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(new ApiVersion(1, 0))
            .WithTags("Products");

        group.MapGet("/search", SearchAsync)
            .WithName("SearchProducts")
            .WithSummary("商品搜索")
            .WithDescription("支持关键词、类目/品牌/价格/库存/标签过滤与多字段排序，返回命中高亮、分面分布与引擎耗时。")
            .Produces<ApiResponse<SearchResultDto>>();

        group.MapGet("/suggest", SuggestAsync)
            .WithName("SuggestProducts")
            .WithSummary("搜索建议")
            .Produces<ApiResponse<IReadOnlyList<SearchHitDto>>>();

        group.MapGet("/facets", FacetsAsync)
            .WithName("ProductFacets")
            .WithSummary("分面聚合")
            .WithDescription("返回类目与品牌的计数分布，用于筛选面板。")
            .Produces<ApiResponse<IReadOnlyList<FacetDto>>>();

        group.MapGet("/categories", CategoriesAsync)
            .WithName("ListCategories")
            .Produces<ApiResponse<IReadOnlyList<CategoryDto>>>();

        group.MapGet("/{id}", GetByIdAsync)
            .WithName("GetProduct")
            .WithSummary("商品详情")
            .WithDescription("走主库而非索引：索引是最终一致的投影，详情页必须读权威数据。")
            .Produces<ApiResponse<ProductDto>>();

        group.MapPost("", CreateAsync)
            .WithName("CreateProduct")
            .WithSummary("创建商品")
            .WithDescription("默认写主库后异步同步索引；带 ?sync=true 时等待索引任务完成再返回，用于演示强一致语义。")
            .Produces<ApiResponse<ProductDto>>();

        group.MapPut("/{id}", UpdateAsync)
            .WithName("UpdateProduct")
            .Produces<ApiResponse<ProductDto>>();

        group.MapDelete("/{id}", DeleteAsync)
            .WithName("DeleteProduct")
            .Produces<ApiResponse<object>>();

        group.MapPost("/reindex", ReindexAsync)
            .WithName("ReindexProducts")
            .WithSummary("全量重建索引")
            .WithDescription("写影子索引 → 原子 swap → 删旧索引，重建期间搜索不中断。")
            .Produces<ApiResponse<ReindexResultDto>>();

        return app;
    }

    private static async Task<IResult> SearchAsync(
        [AsParameters] SearchProductsRequest request,
        SearchProductsHandler handler,
        CancellationToken cancellationToken)
    {
        var outcome = await handler.HandleAsync(request.ToQuery(), cancellationToken);
        return Results.Ok(ApiResponse<SearchResultDto>.Ok(outcome.ToDto()));
    }

    private static async Task<IResult> SuggestAsync(
        [AsParameters] SearchProductsRequest request,
        SearchProductsHandler handler,
        CancellationToken cancellationToken)
    {
        // 建议接口固定返回 5 条，其余过滤条件沿用，便于「输入即搜」场景复用同一套参数
        var query = request.ToQuery() with { Page = 1, PageSize = 5 };
        var outcome = await handler.HandleAsync(query, cancellationToken);

        return Results.Ok(ApiResponse<IReadOnlyList<SearchHitDto>>.Ok(
            outcome.Hits.Select(hit => hit.ToDto()).ToList()));
    }

    private static async Task<IResult> FacetsAsync(
        [AsParameters] SearchProductsRequest request,
        SearchProductsHandler handler,
        CancellationToken cancellationToken)
    {
        var buckets = await handler.HandleFacetsAsync(request.ToQuery(), cancellationToken);

        return Results.Ok(ApiResponse<IReadOnlyList<FacetDto>>.Ok(
            buckets.Select(b => new FacetDto(b.Field, b.Value, b.Count)).ToList()));
    }

    private static async Task<IResult> CategoriesAsync(
        ICategoryRepository categoryRepository,
        CancellationToken cancellationToken)
    {
        var categories = await categoryRepository.GetAllAsync(cancellationToken);

        return Results.Ok(ApiResponse<IReadOnlyList<CategoryDto>>.Ok(
            categories.Select(c => new CategoryDto(c.Id, c.Name)).ToList()));
    }

    private static async Task<IResult> GetByIdAsync(
        string id,
        IProductRepository repository,
        CancellationToken cancellationToken)
    {
        var product = await repository.FindByIdAsync(id, cancellationToken)
                      ?? throw BusinessException.NotFound($"商品不存在：{id}");

        return Results.Ok(ApiResponse<ProductDto>.Ok(product.ToDto()));
    }

    private static async Task<IResult> CreateAsync(
        [FromBody] CreateProductRequest request,
        [FromQuery] bool? sync,
        IValidator<CreateProductRequest> validator,
        ICategoryRepository categoryRepository,
        CreateProductHandler handler,
        CancellationToken cancellationToken)
    {
        await validator.ValidateOrThrowAsync(request, cancellationToken);

        var categoryName = await ResolveCategoryNameAsync(categoryRepository, request.CategoryId, cancellationToken);

        var draft = new ProductDraft(
            Sku: request.Sku,
            Name: request.Name,
            Subtitle: request.Subtitle,
            Brand: request.Brand,
            CategoryId: request.CategoryId,
            CategoryName: categoryName,
            Price: request.Price,
            Stock: request.Stock,
            Sales: request.Sales,
            Rating: request.Rating,
            Description: request.Description,
            Tags: request.Tags,
            IsOnSale: request.IsOnSale);

        var product = await handler.HandleAsync(new CreateProductCommand(draft), sync ?? false, cancellationToken);

        return Results.Ok(ApiResponse<ProductDto>.Ok(product.ToDto()));
    }

    private static async Task<IResult> UpdateAsync(
        string id,
        [FromBody] UpdateProductRequest request,
        [FromQuery] bool? sync,
        IValidator<UpdateProductRequest> validator,
        ICategoryRepository categoryRepository,
        UpdateProductHandler handler,
        CancellationToken cancellationToken)
    {
        await validator.ValidateOrThrowAsync(request, cancellationToken);

        var categoryName = await ResolveCategoryNameAsync(categoryRepository, request.CategoryId, cancellationToken);

        var draft = new ProductDraft(
            Sku: request.Sku,
            Name: request.Name,
            Subtitle: request.Subtitle,
            Brand: request.Brand,
            CategoryId: request.CategoryId,
            CategoryName: categoryName,
            Price: request.Price,
            Stock: request.Stock,
            Sales: request.Sales,
            Rating: request.Rating,
            Description: request.Description,
            Tags: request.Tags,
            IsOnSale: request.IsOnSale);

        var product = await handler.HandleAsync(new UpdateProductCommand(id, draft), sync ?? false, cancellationToken);

        return Results.Ok(ApiResponse<ProductDto>.Ok(product.ToDto()));
    }

    private static async Task<IResult> DeleteAsync(
        string id,
        [FromQuery] bool? sync,
        DeleteProductHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new DeleteProductCommand(id), sync ?? false, cancellationToken);

        return Results.Ok(ApiResponses.Ok(new { id, deleted = true }));
    }

    private static async Task<IResult> ReindexAsync(
        ReindexProductsHandler handler,
        CancellationToken cancellationToken)
    {
        var count = await handler.HandleAsync(cancellationToken);

        return Results.Ok(ApiResponse<ReindexResultDto>.Ok(
            new ReindexResultDto(count, $"已重建索引，写入 {count} 条文档")));
    }

    /// <summary>
    /// 类目名由服务端解析，不接受客户端传入：避免 categoryId 与 categoryName 不一致，
    /// 那会让分面统计出现两个「手机数码」。
    /// </summary>
    private static async Task<string> ResolveCategoryNameAsync(
        ICategoryRepository categoryRepository,
        string categoryId,
        CancellationToken cancellationToken)
    {
        var categories = await categoryRepository.GetAllAsync(cancellationToken);
        var category = categories.FirstOrDefault(c => string.Equals(c.Id, categoryId, StringComparison.Ordinal));

        if (category is null)
        {
            throw new BusinessException(BizCodes.ValidationFailed, $"类目不存在：{categoryId}");
        }

        return category.Name;
    }
}
