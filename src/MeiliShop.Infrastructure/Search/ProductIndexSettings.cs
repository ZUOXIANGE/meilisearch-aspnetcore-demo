using Meilisearch;
using MeiliIndex = Meilisearch.Index;

namespace MeiliShop.Infrastructure.Search;

/// <summary>
/// 商品索引设置。这些常量直接决定搜索质量，改动需同步更新 README 与演示预期。
/// </summary>
internal static class ProductIndexSettings
{
    /// <summary>
    /// 字段顺序即权重：Meilisearch 的 attribute 排名规则按此顺序打分。
    /// <para>
    /// <b>description 刻意不在其中</b>：把长文本放进 searchableAttributes 会让大量无关商品
    /// 在 attribute 阶段拿到分数，出现「搜手机出来手机壳」的典型翻车。
    /// 需要全文检索时应追加在列表末尾，或单独建一个低权重字段顺序。
    /// </para>
    /// </summary>
    public static readonly string[] SearchableAttributes =
        ["name", "subtitle", "brand", "categoryName", "tags"];

    /// <summary>
    /// 只有列入这里的字段才能用于 filter。运行时动态加字段会触发整索引重建，代价极高，
    /// 因此这份清单应在设计期确定，而不是「先不加，用的时候再补」。
    /// </summary>
    public static readonly string[] FilterableAttributes =
        ["categoryId", "brand", "price", "inStock", "isOnSale", "tags", "rating"];

    public static readonly string[] SortableAttributes =
        ["price", "sales", "rating", "createdAt"];

    /// <summary>
    /// 在默认规则链末尾追加 <c>sales:desc</c> 作为业务兜底排序：
    /// 相关度完全相同时优先推销量高的商品，这是电商搜索的常见诉求。
    /// </summary>
    public static readonly string[] RankingRules =
        ["words", "typo", "proximity", "attribute", "sort", "exactness", "sales:desc"];

    public static readonly Dictionary<string, IEnumerable<string>> Synonyms = new()
    {
        ["手机"] = ["移动电话", "智能机", "智能手机"],
        ["笔记本"] = ["手提电脑", "笔记本电脑", "laptop"],
        ["耳机"] = ["耳麦", "蓝牙耳机", "headphone"],
        ["显示器"] = ["屏幕", "monitor"],
        ["零食"] = ["小吃", "休闲食品"],
        ["茶叶"] = ["茶", "tea"]
    };

    /// <summary>
    /// 应用设置。
    /// <para>
    /// <b>刻意逐项调用而不是一次性 <c>UpdateSettingsAsync(Settings)</c></b>：
    /// 0.20 的 <c>Settings.Pagination.MaxTotalHits</c> 与 <c>Faceting.MaxValuesPerFacet</c>
    /// 是不可空 <c>int</c>，未显式赋值的属性会以 0 序列化出去，把 maxTotalHits 覆盖成 0，
    /// 导致后续所有搜索返回 0 条命中。逐项调用可以精确控制每个字段，不产生空值覆盖。
    /// </para>
    /// </summary>
    public static async Task ApplyAsync(MeiliIndex index, int taskTimeoutMs, CancellationToken cancellationToken)
    {
        // 先并发投递任务（每次 await 只等待拿到 taskUid，不等待任务完成）
        var taskUids = new List<int>
        {
            (await index.UpdateSearchableAttributesAsync(SearchableAttributes, cancellationToken)).TaskUid,
            (await index.UpdateFilterableAttributesAsync(FilterableAttributes, cancellationToken)).TaskUid,
            (await index.UpdateSortableAttributesAsync(SortableAttributes, cancellationToken)).TaskUid,
            (await index.UpdateRankingRulesAsync(RankingRules, cancellationToken)).TaskUid,
            (await index.UpdateSynonymsAsync(Synonyms, cancellationToken)).TaskUid,
            (await index.UpdatePaginationAsync(new Pagination { MaxTotalHits = 1000 }, cancellationToken)).TaskUid,
            (await index.UpdateFacetingAsync(new Faceting { MaxValuesPerFacet = 50 }, cancellationToken)).TaskUid,
            (await index.UpdateTypoToleranceAsync(
                new TypoTolerance
                {
                    Enabled = true,
                    DisableOnNumbers = true,
                    MinWordSizeForTypos = new TypoTolerance.TypoSize { OneTypo = 4, TwoTypos = 8 }
                },
                cancellationToken)).TaskUid
        };

        foreach (var taskUid in taskUids)
        {
            var resource = await index.WaitForTaskAsync(taskUid, taskTimeoutMs, 50, cancellationToken);
            if (resource.Status != TaskInfoStatus.Succeeded)
            {
                throw new InvalidOperationException($"应用索引设置失败，task={taskUid}, status={resource.Status}");
            }
        }
    }
}
