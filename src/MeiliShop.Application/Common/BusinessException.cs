namespace MeiliShop.Application.Common;

/// <summary>
/// 统一业务异常。业务代码任意位置 throw 即可中断流程，由全局唯一的 IExceptionHandler 收口。
/// 不要在业务层为了「返回失败信封」而提前提交事务——异常会触发事务与 outbox 回滚。
/// </summary>
public sealed class BusinessException : Exception
{
    public BusinessException(int code, string message)
        : base(message)
    {
        Code = code;
    }

    public BusinessException(int code, string message, IReadOnlyDictionary<string, string[]> errors)
        : base(message)
    {
        Code = code;
        Errors = errors;
    }

    public int Code { get; }

    /// <summary>字段级错误明细，仅参数校验类错误填充。</summary>
    public IReadOnlyDictionary<string, string[]>? Errors { get; }

    public static BusinessException NotFound(string message)
        => new(BizCodes.ProductNotFound, message);

    public static BusinessException Validation(IReadOnlyDictionary<string, string[]> errors)
        => new(BizCodes.ValidationFailed, "参数校验失败", errors);
}
