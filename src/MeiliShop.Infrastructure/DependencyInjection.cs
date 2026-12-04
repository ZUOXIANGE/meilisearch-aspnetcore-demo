using MeiliShop.Application.Abstractions;
using MeiliShop.Infrastructure.Persistence;
using MeiliShop.Infrastructure.Search;
using MeiliShop.Infrastructure.Sync;
using Meilisearch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MeiliShop.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<MeilisearchOptions>(configuration.GetSection(MeilisearchOptions.SectionName));

        // ===== 主库 =====
        var connectionString = configuration.GetConnectionString("Main") ?? "Data Source=meilishop.db";
        services.AddDbContext<MeiliShopDbContext>(options => options.UseSqlite(connectionString));
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();

        // ===== 检索 =====
        // 用 IHttpClientFactory 而非 new HttpClient：连接池复用 + 统一挂载 OTel DelegatingHandler。
        services.AddTransient<SearchInstrumentationHandler>();

        services.AddHttpClient(MeilisearchHttp.ClientName, (sp, http) =>
            {
                var options = sp.GetRequiredService<IOptions<MeilisearchOptions>>().Value;
                http.BaseAddress = new Uri(options.Host);
                http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            })
            .AddHttpMessageHandler<SearchInstrumentationHandler>();

        services.AddSingleton<MeilisearchClient>(sp =>
        {
            var factory = sp.GetRequiredService<IHttpClientFactory>();
            var httpClient = factory.CreateClient(MeilisearchHttp.ClientName);
            var options = sp.GetRequiredService<IOptions<MeilisearchOptions>>().Value;

            // SDK 0.20 支持注入自定义 HttpClient（第二个参数仍是 apiKey，由 SDK 负责加 Authorization 头）
            return new MeilisearchClient(httpClient, options.ApiKey);
        });

        services.AddSingleton<IProductSearchIndex, MeilisearchProductIndex>();

        // ===== 索引同步 =====
        services.AddSingleton<ChannelIndexSyncQueue>();
        services.AddSingleton<IIndexSyncQueue>(sp => sp.GetRequiredService<ChannelIndexSyncQueue>());
        services.AddHostedService<IndexSyncWorker>();

        // ===== 启动引导（建库、种子、索引对齐） =====
        services.AddHostedService<SearchBootstrapService>();

        return services;
    }
}
