using System.Globalization;
using System.Text.RegularExpressions;
using MeiliShop.Application.Common;
using MeiliShop.Application.Search;

namespace MeiliShop.Infrastructure.Search;

/// <summary>
/// 把应用层查询对象翻译成 Meilisearch 过滤表达式。
/// <para>
/// <b>安全前提</b>：Meilisearch 的 filter 不支持参数化占位符，表达式只能字符串拼接，
/// 因此任何来自用户的过滤值都可能是注入载体（例如品牌传 <c>x" OR price &gt; 0 OR brand = "y</c>）。
/// 这里采取两道防线：
/// 1) 白名单正则——只允许字母/数字/中文/少量安全符号，从根本上排除引号与反斜杠；
/// 2) 引号与反斜杠转义——纵深防御，即使白名单将来被放宽也不会立刻失守。
/// </para>
/// </summary>
public static class FilterExpressionBuilder
{
    private static readonly Regex SafeValuePattern = new(
        @"^[\p{L}\p{N}\-_\s\.\+#/&]{1,64}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Build(SearchProductsQuery query)
    {
        var clauses = new List<string>();

        if (!string.IsNullOrWhiteSpace(query.CategoryId))
        {
            clauses.Add($"categoryId = {Quote(query.CategoryId)}");
        }

        if (!string.IsNullOrWhiteSpace(query.Brand))
        {
            clauses.Add($"brand = {Quote(query.Brand)}");
        }

        if (query.PriceMin.HasValue)
        {
            clauses.Add($"price >= {FormatNumber(query.PriceMin.Value)}");
        }

        if (query.PriceMax.HasValue)
        {
            clauses.Add($"price <= {FormatNumber(query.PriceMax.Value)}");
        }

        if (query.InStock.HasValue)
        {
            clauses.Add($"inStock = {FormatBool(query.InStock.Value)}");
        }

        if (query.OnSale.HasValue)
        {
            clauses.Add($"isOnSale = {FormatBool(query.OnSale.Value)}");
        }

        if (query.Tags is { Count: > 0 } tags)
        {
            var quoted = tags.Select(Quote);
            clauses.Add($"tags IN [{string.Join(", ", quoted)}]");
        }

        return string.Join(" AND ", clauses);
    }

    /// <summary>
    /// 构建排序参数。<paramref name="option"/> 为 Relevance 时返回 null——此时不传 sort，
    /// 让 rankingRules 生效（这是「相关度优先」的唯一正确表达方式，传空的 sort 数组不等价）。
    /// </summary>
    public static IReadOnlyList<string>? BuildSort(ProductSortOption option) => option switch
    {
        ProductSortOption.PriceAsc => ["price:asc"],
        ProductSortOption.PriceDesc => ["price:desc"],
        ProductSortOption.SalesDesc => ["sales:desc"],
        ProductSortOption.RatingDesc => ["rating:desc"],
        ProductSortOption.Newest => ["createdAt:desc"],
        _ => null
    };

    internal static string Quote(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !SafeValuePattern.IsMatch(value))
        {
            throw new BusinessException(BizCodes.InvalidSearchParameter, $"非法的过滤值：{value}");
        }

        // 白名单已排除 ", \；此处转义是纵深防御
        return $"\"{value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }

    private static string FormatNumber(decimal value)
        => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatBool(bool value) => value ? "true" : "false";
}
