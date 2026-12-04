namespace MeiliShop.Infrastructure.Search;

public sealed class MeilisearchOptions
{
    public const string SectionName = "Meilisearch";

    public string Host { get; set; } = "http://localhost:7700";

    /// <summary>开发用 master key。生产必须从密钥管理注入，绝不能进仓库。</summary>
    public string ApiKey { get; set; } = "masterKey";

    public string IndexUid { get; set; } = "products";

    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>等待索引任务完成的上限。超过则判定写入失败，避免请求无限挂起。</summary>
    public int TaskTimeoutMs { get; set; } = 30_000;

    /// <summary>启动时等待引擎就绪的上限（容器冷启动通常 1~3 秒）。</summary>
    public int ReadyTimeoutSeconds { get; set; } = 60;

    public bool BootstrapOnStartup { get; set; } = true;
}

internal static class MeilisearchHttp
{
    /// <summary>命名 HttpClient：由 IHttpClientFactory 管理连接池，并挂载 OTel 埋点 Handler。</summary>
    public const string ClientName = "meilisearch";
}
