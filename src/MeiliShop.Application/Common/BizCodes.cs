namespace MeiliShop.Application.Common;

/// <summary>
/// 全局业务码表。唯一来源，禁止在端点或服务中硬编码数字。
/// 约定：只能新增，不复用、不改变已有码的含义。
/// 与 HTTP 状态码完全解耦——所有响应 HTTP 都是 200。
/// </summary>
public static class BizCodes
{
    public const int Success = 200;

    // ===== 400xx 入参 / 资源 =====
    public const int ValidationFailed = 40001;
    public const int ProductNotFound = 40002;
    public const int SkuDuplicated = 40003;
    public const int InvalidSearchParameter = 40004;
    public const int RouteNotFound = 40005;
    public const int MethodNotAllowed = 40006;
    public const int UnsupportedMediaType = 40007;

    // ===== 500xx 检索侧 =====
    public const int SearchUnavailable = 50001;
    public const int IndexSyncFailed = 50002;
    public const int IndexNotReady = 50003;

    // ===== 900xx 系统兜底 =====
    public const int Unknown = 90000;
}
