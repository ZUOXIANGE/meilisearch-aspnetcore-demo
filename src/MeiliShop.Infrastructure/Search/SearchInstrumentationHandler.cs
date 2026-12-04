using System.Diagnostics;
using MeiliShop.Infrastructure.Diagnostics;

namespace MeiliShop.Infrastructure.Search;

/// <summary>
/// 在 HTTP 层为每次 Meilisearch 调用建 span 并记录 RTT。
/// <para>
/// 为什么在 HTTP 层埋点：Meilisearch SDK 没有官方 OpenTelemetry 集成，
/// 而 SDK 内部所有调用最终都走注入的 <see cref="HttpClient"/>，
/// 在这里挂 DelegatingHandler 可以覆盖全部请求（含 SDK 内部的重试与任务轮询），
/// 不需要在每个业务方法上手写 try/finally。
/// </para>
/// <para>
/// 注意：URL 只记录 path，不记录 query string，避免把搜索词与过滤值带进 trace 存储。
/// </para>
/// </summary>
public sealed class SearchInstrumentationHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var activity = SearchDiagnostics.ActivitySource.StartActivity("meilisearch.request", ActivityKind.Client);

        activity?.SetTag("http.request.method", request.Method.Method);
        activity?.SetTag("url.path", request.RequestUri?.AbsolutePath);

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            stopwatch.Stop();

            var statusCode = (int)response.StatusCode;
            activity?.SetTag("http.response.status_code", statusCode);
            activity?.SetStatus(response.IsSuccessStatusCode ? ActivityStatusCode.Ok : ActivityStatusCode.Error);

            SearchDiagnostics.EngineRequestDuration.Record(
                stopwatch.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("http.status_code", statusCode));

            return response;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
            activity?.AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
            {
                ["exception.type"] = exception.GetType().FullName,
                ["exception.message"] = exception.Message
            }));

            SearchDiagnostics.EngineRequestDuration.Record(
                stopwatch.Elapsed.TotalMilliseconds,
                new KeyValuePair<string, object?>("http.status_code", 0));

            throw;
        }
    }
}
