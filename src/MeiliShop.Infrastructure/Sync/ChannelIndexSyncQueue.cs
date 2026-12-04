using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using MeiliShop.Application.Abstractions;
using MeiliShop.Application.Common;

namespace MeiliShop.Infrastructure.Sync;

/// <summary>
/// 进程内索引同步队列。
/// <para>
/// 用有界 Channel 而非无界：无界队列在引擎变慢时会吃光内存直到 OOM，
/// 有界 + 拒绝入队 是明确的降级（返回业务码 50002 让调用方重试），比静默堆积更安全。
/// </para>
/// <para>
/// <b>生产注意</b>：进程内队列在应用重启时会丢作业，导致索引与主库不一致。
/// 生产应改为 Outbox 表（同事务写入）+ 后台投递，本示例为保持可读性做了简化。
/// </para>
/// </summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
    Justification = "实现的就是有界 Channel 队列，Queue 后缀是准确的领域命名")]
public sealed class ChannelIndexSyncQueue : IIndexSyncQueue
{
    private readonly Channel<IndexSyncJob> _channel = Channel.CreateBounded<IndexSyncJob>(
        new BoundedChannelOptions(capacity: 10_000)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });

    public ValueTask EnqueueAsync(IndexSyncJob job, CancellationToken cancellationToken)
    {
        if (!_channel.Writer.TryWrite(job))
        {
            throw new BusinessException(BizCodes.IndexSyncFailed, "索引同步队列已满，请稍后重试");
        }

        return ValueTask.CompletedTask;
    }

    internal IAsyncEnumerable<IndexSyncJob> ReadAllAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAllAsync(cancellationToken);
}
