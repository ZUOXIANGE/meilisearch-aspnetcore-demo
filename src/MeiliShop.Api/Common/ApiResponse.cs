using System.Text.Json.Serialization;
using MeiliShop.Application.Common;

namespace MeiliShop.Api.Common;

/// <summary>
/// 统一响应信封。<b>所有</b>业务响应都是 HTTP 200 + 该结构（含失败、404、参数错误、限流、版本不支持）。
/// <para>
/// 客户端只判断 <see cref="Code"/>，<see cref="Msg"/> 仅用于展示，不可作为协议判断依据。
/// </para>
/// </summary>
/// <typeparam name="T">业务数据类型。失败时恒为 null。</typeparam>
public sealed record ApiResponse<T>(int Code, string Msg, T? Data)
{
    /// <summary>字段级校验错误，仅在参数校验失败时出现；其余场景为 null 且不参与序列化。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    public static ApiResponse<T> Ok(T data) => new(BizCodes.Success, "success", data);

    public static ApiResponse<T> Fail(int code, string msg) => new(code, msg, default);
}

/// <summary>非泛型工厂，供端点与异常收口返回统一的 <c>ApiResponse&lt;object?&gt;</c>。</summary>
public static class ApiResponses
{
    public static ApiResponse<object?> Ok(object? data = null) => new(BizCodes.Success, "success", data);

    public static ApiResponse<object?> Fail(int code, string msg) => new(code, msg, null);
}

/// <summary>
/// 反序列化用的响应模型（前端/集成测试共用）。
/// 与生产端分离定义，避免接收入参时受协变限制。
/// </summary>
public sealed record ApiEnvelope<T>(int Code, string Msg, T? Data, IReadOnlyDictionary<string, string[]>? Errors)
{
    public bool IsSuccess => Code == BizCodes.Success;
}
