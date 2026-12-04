using System.Text.Json;
using MeiliShop.Application.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace MeiliShop.Api.Common;

/// <summary>
/// 全局唯一异常收口。
/// <para>
/// 约束：
/// 1) 任何未处理异常只记 Error 级完整日志，响应固定兜底文案，<b>绝不回传堆栈、SQL、内部路径</b>；
/// 2) 业务异常映射为业务码，HTTP 一律 200；
/// 3) 端点内禁止再写 try-catch 返回不同结构。
/// </para>
/// </summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // 客户端已断开时写响应没有意义，且会抛二次异常
        if (httpContext.RequestAborted.IsCancellationRequested)
        {
            return true;
        }

        var (code, message, errors) = Map(exception);

        if (code == BizCodes.Unknown)
        {
            logger.LogError(exception, "未处理异常：{Path}", httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning(
                "业务异常：code={Code}, path={Path}, message={Message}",
                code,
                httpContext.Request.Path,
                exception.Message);
        }

        httpContext.Response.StatusCode = StatusCodes.Status200OK;
        httpContext.Response.ContentType = "application/json; charset=utf-8";

        var payload = new ApiResponse<object?>(code, message, null) { Errors = errors };
        await httpContext.Response.WriteAsJsonAsync(payload, SerializerOptions, cancellationToken);

        return true;
    }

    private static (int Code, string Message, IReadOnlyDictionary<string, string[]>? Errors) Map(Exception exception) =>
        exception switch
        {
            BusinessException business => (business.Code, business.Message, business.Errors),

            // 模型绑定/JSON 反序列化失败：框架层也必须归一化，不能漏成 400
            BadHttpRequestException badRequest => (BizCodes.ValidationFailed, $"请求格式不正确：{badRequest.Message}", null),

            OperationCanceledException => (BizCodes.Unknown, "请求已取消", null),

            _ => (BizCodes.Unknown, "服务暂时不可用，请稍后重试", null)
        };
}
