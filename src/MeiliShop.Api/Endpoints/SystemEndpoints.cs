using Asp.Versioning;
using Asp.Versioning.Builder;
using MeiliShop.Api.Common;
using MeiliShop.Api.Contracts;
using MeiliShop.Application.Abstractions;

namespace MeiliShop.Api.Endpoints;

public static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder app, ApiVersionSet versionSet)
    {
        var group = app
            .MapGroup("/api/v{version:apiVersion}/system")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(new ApiVersion(1, 0))
            .WithTags("System");

        group.MapGet("/search-status", GetSearchStatusAsync)
            .WithName("GetSearchStatus")
            .WithSummary("检索引擎与索引状态")
            .WithDescription("返回引擎版本、文档数与是否正在建索引，用于排查索引与主库不一致。")
            .Produces<ApiResponse<IndexStatusDto>>();

        return app;
    }

    private static async Task<IResult> GetSearchStatusAsync(
        IProductSearchIndex searchIndex,
        CancellationToken cancellationToken)
    {
        var status = await searchIndex.GetStatusAsync(cancellationToken);

        return Results.Ok(ApiResponse<IndexStatusDto>.Ok(new IndexStatusDto(
            status.IndexUid,
            status.NumberOfDocuments,
            status.IsIndexing,
            status.EngineVersion,
            status.IsReady)));
    }
}
