using MeiliShop.Application.Abstractions;
using MeiliShop.Infrastructure.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MeiliShop.Infrastructure.Sync;

/// <summary>
/// 索引同步后台消费者。
/// <para>
/// 重试策略：3 次指数退避（200ms / 600ms / 1800ms）。
/// 为什么不是无限重试：没有 outbox 持久化时，无限重试只会在内存里堆积失败作业；
/// 明确失败并打点，让告警去触发人工或补偿任务，比「看起来还在重试」更诚实。
/// </para>
/// </summary>
public sealed class IndexSyncWorker(
    ChannelIndexSyncQueue queue,
    IProductSearchIndex searchIndex,
    ILogger<IndexSyncWorker> logger) : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("索引同步消费者已启动");

        try
        {
            await foreach (var job in queue.ReadAllAsync(stoppingToken))
            {
                await ProcessAsync(job, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 正常停机：Channel 读取被取消，不是故障。
            // 不捕获会以未处理异常冒到 Host，触发 BackgroundServiceExceptionBehavior.StopHost 拖停整个进程。
            logger.LogInformation("索引同步消费者已停止");
        }
    }

    private async Task ProcessAsync(IndexSyncJob job, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                switch (job)
                {
                    case UpsertDocumentsJob upsert:
                        await searchIndex.IndexDocumentsAsync(upsert.Documents, cancellationToken);
                        break;

                    case DeleteDocumentsJob delete:
                        await searchIndex.DeleteDocumentsAsync(delete.ProductIds, cancellationToken);
                        break;

                    default:
                        logger.LogWarning("未知的索引同步作业类型：{Type}", job.GetType().Name);
                        return;
                }

                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                if (attempt == MaxAttempts)
                {
                    SearchDiagnostics.IndexSyncFailed.Add(1);
                    logger.LogError(
                        exception,
                        "索引同步最终失败（已重试 {Attempts} 次），作业类型 {Type}。生产环境此处应落 outbox 待补偿",
                        MaxAttempts,
                        job.GetType().Name);
                    return;
                }

                var delay = TimeSpan.FromMilliseconds(200 * Math.Pow(3, attempt - 1));
                logger.LogWarning(
                    exception,
                    "索引同步第 {Attempt} 次失败，{Delay}ms 后重试",
                    attempt,
                    delay.TotalMilliseconds);

                await Task.Delay(delay, cancellationToken);
            }
        }
    }
}
