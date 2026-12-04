namespace MeiliShop.Domain;

/// <summary>
/// 领域规则被违反时抛出。由应用层翻译为 <c>BusinessException</c> 并映射到对应业务码，
/// 领域层不感知 HTTP、不感知业务码表。
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string rule, string message) : base(message)
    {
        Rule = rule;
    }

    /// <summary>领域规则标识，例如 <c>product.price.invalid</c>。</summary>
    public string Rule { get; }
}
