using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace MeiliShop.Infrastructure.Diagnostics;

/// <summary>
/// 检索链路的 OTel 埋点。
/// Meilisearch 没有官方 OpenTelemetry instrumentation，因此 ActivitySource 与 Meter 均由我们自己定义，
/// 通过 <see cref="MeiliShop.Infrastructure.Search.SearchInstrumentationHandler"/>（HTTP 层）与适配器（语义层）两处打点。
/// </summary>
public static class SearchDiagnostics
{
    public const string ServiceName = "meilishop-api";

    public static readonly ActivitySource ActivitySource = new("MeiliShop.Search", "1.0.0");

    public static readonly Meter Meter = new("MeiliShop.Search", "1.0.0");

    /// <summary>按业务码计数的搜索请求量。全 200 模式下这是判断成败的唯一可靠指标。</summary>
    public static readonly Counter<long> SearchRequests =
        Meter.CreateCounter<long>("product.search.count", unit: "{request}", description: "搜索请求数，按 outcome/业务码打标");

    /// <summary>搜索端到端耗时（含引擎处理时间）。</summary>
    public static readonly Histogram<double> SearchDuration =
        Meter.CreateHistogram<double>("product.search.duration", unit: "ms", description: "搜索端到端耗时");

    /// <summary>引擎 RTT，与端到端耗时对比可区分「引擎慢」与「我方编排慢」。</summary>
    public static readonly Histogram<double> EngineRequestDuration =
        Meter.CreateHistogram<double>("product.engine.request.duration", unit: "ms", description: "对 Meilisearch 的 HTTP 往返耗时");

    public static readonly Counter<long> IndexSyncTotal =
        Meter.CreateCounter<long>("product.index.sync.count", unit: "{job}", description: "索引同步作业数");

    public static readonly Counter<long> IndexSyncFailed =
        Meter.CreateCounter<long>("product.index.sync.failure", unit: "{job}", description: "索引同步失败数（含重试耗尽）");
}
