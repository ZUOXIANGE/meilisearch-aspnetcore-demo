using Asp.Versioning;
using Asp.Versioning.Builder;
using FluentValidation;
using MeiliShop.Api.Common;
using MeiliShop.Api.Endpoints;
using MeiliShop.Api.Validators;
using MeiliShop.Application.Common;
using MeiliShop.Application.Products;
using MeiliShop.Infrastructure;
using MeiliShop.Infrastructure.Diagnostics;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;
using Serilog.Sinks.OpenTelemetry;

var builder = WebApplication.CreateBuilder(args);

// ===================== 日志：Serilog =====================
builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("service.name", SearchDiagnostics.ServiceName)
        .Enrich.WithProperty("deployment.environment", context.HostingEnvironment.EnvironmentName.ToLowerInvariant())
        .WriteTo.Console(
            outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}");

    // 未配置 OTLP 端点时不挂 OTel sink，避免本地无 Collector 时刷导出失败日志
    var otlpEndpoint = context.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
    if (!string.IsNullOrWhiteSpace(otlpEndpoint))
    {
        configuration.WriteTo.OpenTelemetry(options =>
        {
            options.Endpoint = otlpEndpoint;
            options.Protocol = OtlpProtocol.Grpc;
            options.ResourceAttributes = new Dictionary<string, object>
            {
                ["service.name"] = SearchDiagnostics.ServiceName,
                ["deployment.environment"] = context.HostingEnvironment.EnvironmentName.ToLowerInvariant()
            };
        });
    }
});

// ===================== 可观测性：traces + metrics =====================
var otlpEndpointForOtel = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
var observability = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource
        .AddService(SearchDiagnostics.ServiceName, serviceVersion: "1.0.0")
        .AddAttributes(new Dictionary<string, object>
        {
            ["deployment.environment"] = builder.Environment.EnvironmentName.ToLowerInvariant()
        }));

observability.WithTracing(tracing =>
{
    tracing
        .AddSource(SearchDiagnostics.ActivitySource.Name)
        .AddAspNetCoreInstrumentation(options =>
        {
            // 探针与静态资源不进 trace，避免噪声
            options.Filter = context => !context.Request.Path.StartsWithSegments("/health");
        })
        .AddHttpClientInstrumentation();

    if (!string.IsNullOrWhiteSpace(otlpEndpointForOtel))
    {
        tracing.AddOtlpExporter();
    }
});

observability.WithMetrics(metrics =>
{
    metrics
        .AddMeter(SearchDiagnostics.Meter.Name)
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation();

    if (!string.IsNullOrWhiteSpace(otlpEndpointForOtel))
    {
        metrics.AddOtlpExporter();
    }
});

// ===================== 统一契约 =====================
// ProblemDetails 仅用于满足 UseExceptionHandler 的构造要求（无参重载需要 IProblemDetailsService）。
// 实际异常都由 GlobalExceptionHandler（IExceptionHandler）先收口并返回 200 + 业务码；
// ProblemDetails 只有在所有 IExceptionHandler 都返回 false 时才作为最后兜底，正常路径不会触发。
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// ===================== 基础设施与应用用例 =====================
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<SearchProductsHandler>();
builder.Services.AddScoped<CreateProductHandler>();
builder.Services.AddScoped<UpdateProductHandler>();
builder.Services.AddScoped<DeleteProductHandler>();
builder.Services.AddScoped<ReindexProductsHandler>();

builder.Services.AddValidatorsFromAssemblyContaining<CreateProductRequestValidator>();

// ===================== API 版本与文档 =====================
builder.Services
    .AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = new UrlSegmentApiVersionReader();
    })
    .AddApiExplorer(options =>
    {
        // 文档分组名形如 v1，并把 URL 模板里的 {version} 替换为实际版本，
        // 否则 Scalar 里会看到 /api/v{version}/products 这种不可直接调用的路径
        options.GroupNameFormat = "'v'V";
        options.SubstituteApiVersionInUrl = true;
    })
    // 用 API 版本感知的 AddOpenApi（等价于 AddOpenApi + 版本分组注册）
    .AddOpenApi();

var app = builder.Build();

// 顺序要求：异常收口在最外层，才能兜住后续中间件抛出的异常
app.UseExceptionHandler();

// 框架层的 404/405/415 也归一化成 200 + 业务码，不能让它们漏出标准状态码
app.UseStatusCodePages(async context =>
{
    var httpContext = context.HttpContext;
    var response = httpContext.Response;

    if (response.HasStarted)
    {
        return;
    }

    var (code, message) = response.StatusCode switch
    {
        StatusCodes.Status404NotFound => (BizCodes.RouteNotFound, "请求的接口不存在"),
        StatusCodes.Status405MethodNotAllowed => (BizCodes.MethodNotAllowed, "请求方法不被允许"),
        StatusCodes.Status415UnsupportedMediaType => (BizCodes.UnsupportedMediaType, "不支持的 Content-Type，请使用 application/json"),
        _ => (BizCodes.Unknown, $"请求无法处理（HTTP {response.StatusCode}）")
    };

    response.StatusCode = StatusCodes.Status200OK;
    response.ContentType = "application/json; charset=utf-8";

    await response.WriteAsJsonAsync(new ApiResponse<object?>(code, message, null));
});

app.UseSerilogRequestLogging();

app.UseDefaultFiles();
app.UseStaticFiles();

// 每个 API 版本生成一份独立文档（当前只有 v1），Scalar 可按版本切换
app.MapOpenApi().WithDocumentPerVersion();
app.MapScalarApiReference();

// 探针：白名单，不套业务信封，保持 K8s/负载均衡可直接判定
app.MapGet("/health", () => Results.Text("healthy", "text/plain"));

var apiVersionSet = app.NewApiVersionSet()
    .HasApiVersion(new ApiVersion(1, 0))
    .ReportApiVersions()
    .Build();

app.MapProductEndpoints(apiVersionSet);
app.MapSystemEndpoints(apiVersionSet);

app.Run();

/// <summary>供 WebApplicationFactory 在集成测试中引用宿主程序集的锚点。</summary>
public partial class Program;
