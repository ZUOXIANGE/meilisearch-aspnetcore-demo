# AGENTS.md

本文件面向在此仓库工作的 AI 代理与新人。**先读这里再改代码**，尤其是「硬约束」与「已知坑」两节。

## 项目定位

一个可运行的电商商品检索示例：ASP.NET Core Minimal API 作为业务服务，Meilisearch 作为检索层，SQLite 作为主库，`wwwroot/index.html` 作为请求演示页面。

目标是**展示正确的接线方式**（统一契约、索引同步、重建不中断、可观测性），而不是堆功能。

## 分层与依赖（机器校验，不可绕过）

```
MeiliShop.Api  ──►  MeiliShop.Application  ──►  MeiliShop.Domain
       │                    ▲
       └──►  MeiliShop.Infrastructure ──┘
```

- `Domain`：零依赖。不引用 EF Core、不引用 Meilisearch SDK、不引用 ASP.NET Core。
- `Application`：定义端口（`IProductRepository`、`IProductSearchIndex`、`IIndexSyncQueue`）与用例。**不得**引用 Infrastructure / Api / Meilisearch SDK。
- `Infrastructure`：实现端口（EF Core、Meilisearch、Channel、BackgroundService）。
- `Api`：端点、DTO、校验、信封、异常收口。**不得**直接引用 `Meilisearch` 命名空间，也不得碰 `DbContext`。

以上约束由 `tests/MeiliShop.ArchTests` 用 ArchUnitNET 断言。**必须在 Debug 配置下跑**：

```bash
dotnet test MeiliShop.slnx -c Debug
```

Release 构建会丢 PDB，ArchUnitNET 会静默失真。

## 硬约束

1. **响应契约**：所有业务响应 `HTTP 200` + `{ code, msg, data, errors? }`。失败 = 非 200 的 `code` + `data: null`。禁止用 4xx/5xx 表达业务失败。
2. **业务码**：只能来自 `MeiliShop.Application/Common/BizCodes.cs`，禁止硬编码数字，只能新增不能改含义。
3. **异常**：业务代码任意位置 `throw new BusinessException(code, msg)`；由 `GlobalExceptionHandler`（唯一 `IExceptionHandler`）收口。端点内不要再写 try-catch 返回不同结构。
4. **框架层也要归一化**：404/405/415、模型绑定失败、版本不支持，全部由 `UseStatusCodePages` / `IExceptionHandler` 转成 200 + 业务码。探针 `/health`、`/scalar`、`/openapi`、静态资源走白名单。
5. **全 200 的代价必须补偿**：网关按响应体 `code` 或 `X-Biz-Code` 判定；APM 用 `product.search.count{outcome}` 与 span 状态；前端统一拦截器判 `code`。
6. **xunit 只用 v3**（`xunit.v3`）。测试项目是**可执行项目**。`dotnet test` 走 Microsoft.Testing.Platform，由 `global.json` 的 `test.runner` 启用。
7. **默认接入 OpenTelemetry** 三信号，`service.name=meilishop-api`。Meilisearch 无官方 instrumentation，检索链路由 `SearchInstrumentationHandler` + `SearchDiagnostics` 手工埋点。

## 已知坑（都踩过）

| 坑 | 现象 | 处理 |
|---|---|---|
| `MeiliSearch` 包名大小写 | `dotnet add package Meilisearch` 装到的是另一个包 | 正确包 id 是 **`MeiliSearch`**（0.20.0） |
| `SearchAsync<T>` 返回 `ISearchable<T>` | 直接当 `SearchResult<T>` 用会编译失败 | 必须 `is SearchResult<T>` 模式匹配后使用（Limit/Offset 模式） |
| `Settings.Pagination.MaxTotalHits` / `Faceting.MaxValuesPerFacet` 是非空 `int` | 一次性 `UpdateSettingsAsync` 会把未赋值项写成 0，导致**所有搜索返回 0 条** | 逐项调用 `Update*Async`，见 `ProductIndexSettings.ApplyAsync` |
| `[AsParameters]` 不认 init 属性默认值 | `int Page { get; init; } = 1` 会强制客户端必须传 `page` | 声明为 `int?`，在 `ToQuery()` 里补默认值 |
| `Index` 与 `System.Index` 歧义 | `CS0104` | `using MeiliIndex = Meilisearch.Index;` |
| 中文 typo 容错 | `oneTypo=4` 意味着 2 字词（如「手几」）**不会**容错 | 演示用 4 字以上的词，如「蓝牙耳几」「AirPds」 |
| 中文同义词粒度 | charabia 会切词，`synonyms` 的 key 未必命中；单字匹配会带来噪音 | 同义词只作辅助；精确召回靠 tags/品牌字段 |
| `UseExceptionHandler()` 无参会启动失败 | 缺 `IProblemDetailsService` | 先 `AddProblemDetails()`，实际仍由 `IExceptionHandler` 收口 |
| `BackgroundService` 停机即崩 | `ReadAllAsync` 取消抛 `OperationCanceledException`，触发 `StopHost` | 在 `ExecuteAsync` 内捕获该取消异常 |
| SQLite 连接池锁文件 | 测试里 `File.Delete` 抛 `IOException` | 先 `SqliteConnection.ClearAllPools()` |
| Testcontainers 4.x | `Build()` 返回 `IContainer`；`UntilHttpRequestSucceeded` 不可用 | 字段用 `IContainer`；就绪判定交给应用侧重试 |
| EF Core 版本 | 11.0.0 需要 net11.0 运行时 | 本仓库锁 `10.0.15` |
| SQLite 不支持 `DateTimeOffset` 排序 | `OrderBy(p => p.CreatedAt)` 抛 `NotSupportedException: SQLite does not support expressions of type 'DateTimeOffset' in ORDER BY` | 取回内存再排（`ProductRepository.GetAllAsync`），或把列改为 `DateTime` / `long` |

## 常用命令

```bash
docker compose up -d                                   # 起 Meilisearch 1.59.0
dotnet run --project src/MeiliShop.Api                 # 起服务（http://localhost:5080）
dotnet test MeiliShop.slnx -c Debug                    # 全部测试（含真实容器集成测试）
dotnet build MeiliShop.slnx -warnaserror               # 严格构建
```

## 改动时的检查清单

- 新增端点：是否返回 `ApiResponse<T>`？是否有业务码？失败路径是否 throw 而不是返回错误对象？
- 新增过滤字段：是否同时加入 `ProductIndexSettings.FilterableAttributes` 与 `FilterExpressionBuilder`？值是否经过 `Quote()` 白名单校验？
- 新增索引字段：`ProductIndexDocument` 是否加了 `[JsonPropertyName]`？是否加了 `ProductIndexDocumentMapper` 映射？
- 改分层依赖：同一次提交内更新 `LayeringRules` 并说明原因，不要靠 `#pragma` 绕过。
- 改契约：这是 breaking change，需评估前端、网关、监控影响并更新 README 与 OpenAPI 说明。
