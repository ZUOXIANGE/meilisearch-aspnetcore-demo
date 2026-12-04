using MeiliShop.Application.Search;

namespace MeiliShop.Application.Abstractions;

/// <summary>
/// 索引同步作业队列。写主库成功后投递，由后台消费者异步推送到检索索引。
/// 为什么不在请求线程里同步推送：Meilisearch 写入是任务队列模型，
/// 等待 task 完成会让 P99 随索引压力线性劣化；但演示又需要「写完立刻能搜到」，
/// 所以 Api 层提供 sync=true 强制等待，默认异步。
/// </summary>
public interface IIndexSyncQueue
{
    ValueTask EnqueueAsync(IndexSyncJob job, CancellationToken cancellationToken);
}

public abstract record IndexSyncJob;

public sealed record UpsertDocumentsJob(IReadOnlyList<ProductIndexDocument> Documents) : IndexSyncJob;

public sealed record DeleteDocumentsJob(IReadOnlyList<string> ProductIds) : IndexSyncJob;
