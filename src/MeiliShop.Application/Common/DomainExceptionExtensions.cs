using MeiliShop.Domain;

namespace MeiliShop.Application.Common;

internal static class DomainExceptionExtensions
{
    /// <summary>
    /// 领域规则违反 → 参数业务码。
    /// 统一在此翻译，避免每个用例各写一遍 try/catch 并各自决定用哪个码。
    /// </summary>
    public static BusinessException ToBusinessException(this DomainException exception)
        => new(BizCodes.ValidationFailed, exception.Message);
}
