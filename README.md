# MeiliShop · ASP.NET Core + Meilisearch 商品检索示例

[![CI](https://github.com/ZUOXIANGE/meilisearch-aspnetcore-demo/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/ZUOXIANGE/meilisearch-aspnetcore-demo/actions/workflows/ci.yml)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Meilisearch](https://img.shields.io/badge/Meilisearch-1.59.0-FF5CAA)](https://www.meilisearch.com/)
[![xUnit](https://img.shields.io/badge/xUnit-v3-512BD4)](https://xunit.net/)
[![Tests](https://img.shields.io/badge/tests-44%20passed-2ea44f)](https://github.com/ZUOXIANGE/meilisearch-aspnetcore-demo/actions/workflows/ci.yml)

一个可直接运行的电商商品检索服务：ASP.NET Core Minimal API 承接业务与契约，Meilisearch 承担检索，SQLite 作为主库，附带一个单文件 HTML 演示页（含请求调试台）。

## 界面

![演示页](docs/demo.png)

三栏分别是：

- **左**：类目下拉、品牌分面（按命中数排序，计数来自引擎 `facetDistribution`）、价格区间、有货/促销开关。
- **中**：结果卡片，命中词用 `<mark>` 高亮；顶部实时显示命中总数、引擎耗时与前端耗时，底部翻页。
- **右**：请求调试台（完整 URL、可直接复制的 cURL、业务码、原始 JSON）与写入表单（勾选 `sync=true` 可对比同步/异步的索引语义）。

## 快速开始

前置：**.NET 10 SDK**、**Docker**。

```bash
# 1. 起检索引擎
docker compose up -d

# 2. 起服务
dotnet run --project src/MeiliShop.Api

# 3. 打开演示页
#    http://localhost:5080
#    OpenAPI 文档：http://localhost:5080/scalar/v1
```

首次启动会自动：建 SQLite 库 → 灌 44 条中文种子商品 → 建索引并应用设置 → `swap` 全量重建。启动完成后页面直接可搜。

> 演示页必须通过服务访问（`http://localhost:5080`），直接双击 `index.html` 会因跨域与相对路径失败。

## 演示路线

| 想看什么 | 操作 |
|---|---|
| 检索基本能力 | 空关键词看全量目录；搜「耳机」「坚果」 |
| typo 容错 | 搜 `AirPds`（英文）、`蓝牙耳几`（中文，需 4 字以上） |
| 过滤 + 分面 | 左侧勾品牌、填价格区间、勾「仅看有货」；分面计数来自引擎 `facetDistribution` |
| 排序 | 切「价格从低到高」等，注意 `相关度优先` 时不传 `sort`，让 `rankingRules` 生效 |
| 写入即搜 | 右栏「写入商品」填表提交，勾选 `sync=true` 时接口会等待索引任务完成 |
| 请求细节 | 右栏实时显示完整 URL、cURL、业务码与原始 JSON |
| 重建不中断 | `POST /api/v1/products/reindex`，走影子索引 + 原子 swap |

## 接口

统一响应：`HTTP 200` + `{ "code": 200, "msg": "success", "data": ... }`。失败时 `code` 为非 200 业务码、`data` 为 `null`，参数校验失败额外带 `errors`。

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/v1/products/search` | 搜索：`q`、`categoryId`、`brand`、`priceMin`、`priceMax`、`inStock`、`onSale`、`tags`、`sort`、`page`、`pageSize` |
| GET | `/api/v1/products/suggest` | 搜索建议（固定 5 条） |
| GET | `/api/v1/products/facets` | 类目/品牌分面计数 |
| GET | `/api/v1/products/categories` | 类目列表 |
| GET | `/api/v1/products/{id}` | 详情（读主库，非索引） |
| POST | `/api/v1/products?sync=true` | 创建商品 |
| PUT | `/api/v1/products/{id}?sync=true` | 全量更新 |
| DELETE | `/api/v1/products/{id}?sync=true` | 删除 |
| POST | `/api/v1/products/reindex` | 全量重建索引 |
| GET | `/api/v1/system/search-status` | 引擎版本、文档数、是否在建索引 |
| GET | `/health` | 探针（白名单，不套信封） |

```bash
# 搜索
curl -s -G "http://localhost:5080/api/v1/products/search" \
  --data-urlencode "q=耳机" --data-urlencode "sort=price_asc"

# 写入并等待索引就绪
curl -s -X POST "http://localhost:5080/api/v1/products?sync=true" \
  -H "Content-Type: application/json" \
  -d '{"sku":"DEMO-1","name":"示例商品","subtitle":"","brand":"Demo","categoryId":"phone","price":99,"stock":10,"sales":0,"rating":4.5,"description":"","tags":["示例"],"isOnSale":false}'
```

业务码分段：`400xx` 入参/资源、`500xx` 检索侧、`900xx` 系统兜底。完整定义见 `src/MeiliShop.Application/Common/BizCodes.cs`。

## 架构

```
Api (端点/契约/信封/异常收口)
 ├─► Application (用例 + 端口)
 │     └─► Domain (实体与不变量，零依赖)
 └─► Infrastructure (EF Core / Meilisearch / Channel / 后台同步)
```

**写入链路**：

```
POST /products
  → FluentValidation 校验 → 写 SQLite（提交）
  → sync=true ?  直接 upsert + WaitForTaskAsync
              :  投递 Channel → IndexSyncWorker（3 次指数退避）→ upsert
```

**为什么主库与索引分离**：Meilisearch 是检索投影，不是事实来源。索引被误删能重建，详情页读主库才不会被脏索引骗。

**为什么重建用 swap**：`DeleteAllDocuments` 会让重建窗口内搜索为空。影子索引写完 → 原子 `swap` → 删影子，全程线上索引可查。

## 索引配置要点

```csharp
SearchableAttributes = ["name", "subtitle", "brand", "categoryName", "tags"]  // 顺序即权重
FilterableAttributes = ["categoryId", "brand", "price", "inStock", "isOnSale", "tags", "rating"]
SortableAttributes   = ["price", "sales", "rating", "createdAt"]
RankingRules         = ["words","typo","proximity","attribute","sort","exactness","sales:desc"]
```

- **`description` 不进 searchableAttributes**：长文本会把无关商品拉进 attribute 排名阶段，典型症状是「搜手机出来手机壳」。
- **`inStock` 是冗余布尔字段**：引擎无法对 `stock > 0` 建过滤，必须预先物化。
- **设置逐项调用**而非批量 `UpdateSettings`：SDK 0.20 的 `MaxTotalHits`/`MaxValuesPerFacet` 是不可空 `int`，批量提交会把未赋值项写成 0。

## 可观测性

- traces / metrics 走 OpenTelemetry，OTLP 端点由 `OTEL_EXPORTER_OTLP_ENDPOINT` 控制（未配置时不挂 exporter，避免本地刷错误日志）。
- Meilisearch 无官方 instrumentation：`SearchInstrumentationHandler` 在 HTTP 层建 span 并记录 RTT，`SearchDiagnostics` 提供 `product.search.count` / `product.search.duration` / `product.index.sync.*`。
- 全 200 契约下**不能**用 HTTP 状态判断成败，`business.code` 与 `outcome` 标签是指标维度的唯一依据。
- URL 只记 path 不记 query，避免搜索词进 trace 存储。

## 测试

```bash
dotnet test MeiliShop.slnx -c Debug
```

44 个测试：

- `MeiliShop.UnitTests`：过滤表达式构建与注入防护、排序解析、领域不变量、契约映射；**6 个端到端测试用 Testcontainers 起真实 Meilisearch**（不 mock 引擎）。
- `MeiliShop.ArchTests`：6 条分层规则（Domain 零依赖、Application 不碰 SDK、Api 不碰 EF Core / Meilisearch SDK）。

架构测试必须 Debug 运行（依赖 PDB）。

## CI

`.github/workflows/ci.yml` 在 `push`（main）、`pull_request` 与手动触发时执行，单 job 串行：

| 步骤 | 命令 | 目的 |
|---|---|---|
| Restore | `dotnet restore MeiliShop.slnx` | 还原依赖，NuGet 包缓存按 `Directory.Packages.props` 哈希 |
| 格式校验 | `dotnet format whitespace --verify-no-changes` | 拦住换行与空白污染，避免格式 diff 混入功能提交 |
| Build | `dotnet build -warnaserror` | 警告即错误；IDE0005（多余 using）也在其中生效 |
| Test | `dotnet test -c Debug -- --report-trx` | 44 个测试，含 Testcontainers 拉起的真实 Meilisearch 容器；TRX 作为产物上传 |

两个刻意的选择：

- **必须 Debug**：ArchUnitNET 靠 PDB 解析程序集依赖，Release 下规则会静默失真。
- **不 mock 检索引擎**：端到端测试真的起 `getmeili/meilisearch:v1.59.0` 容器。GitHub 托管 runner 自带 Docker，这是能跑通的；换到无 Docker 的 runner 需要给这批测试打 trait 并单独分流。

### 依赖维护

`.github/dependabot.yml` 每周一 09:00（Asia/Shanghai）检查一次，NuGet 与 GitHub Actions 分别成组：

- 小版本与补丁按家族合并（`testing` / `opentelemetry` / `serilog` / `microsoft` / `other`），一次最多开 5 个 PR，避免刷屏。
- 主版本不进组，单独提 PR 由人评估后再合。
- `Microsoft.EntityFrameworkCore*` 与 `Microsoft.AspNetCore*` 的 `>= 11.0.0` 被显式忽略：项目锁定 `net10.0`，升到 11 必须先迁 TFM，否则开出来的 PR 必然编译失败。迁移时记得一并删掉这条规则。
- `Microsoft.Testing.Extensions.TrxReport` 不跟随独立升级：它的版本必须与 xunit.v3 拉起的 `Microsoft.Testing.Platform` 主版本对齐。

版本集中在 `Directory.Packages.props`，所以 Dependabot 只改一个文件，不会让 6 个 csproj 各自漂移。

> 安全更新（Dependabot security updates）不由此文件控制，需要在仓库 **Settings → Code security** 里单独开启。


## 已知限制（诚实说明）

1. **中文 typo 容错只对 4 字以上的词有效**。`minWordSizeForTypos.oneTypo=4` 是全局设置，2 字词（「手几」）不会容错。要放开就得接受「耳机」误匹配「手机」这类噪音。
2. **中文同义词效果有限**。charabia 先切词再匹配 `synonyms`，`智能机 → 手机` 这类跨粒度映射不一定命中，且单字「机」会带来噪音。生产环境应配合词典、`separatorTokens` 或专门的召回层。
3. **`localizedAttributes` 未配置**。SDK 0.20 的 `Settings` 没有该属性，需走原始 HTTP 才能设置；当前依赖 charabia 自动语言检测。
4. **`sync=true/false` 在本地 44 条数据下几乎无耗时差异**。异步语义的价值只在批量写入或引擎繁忙时显现，不要用本地表现推断生产。
5. **索引同步队列是进程内 Channel**。应用重启会丢未处理作业。生产应改为 Outbox 表（同事务写入）+ 后台投递。
6. **SQLite 存 decimal 为 TEXT**，主库不做价格比较；所有价格过滤与排序都在 Meilisearch 侧完成。
7. **`ApiKey` 明文写在 `appsettings.json`**，仅限本地演示。生产用环境变量 `Meilisearch__ApiKey` 或密钥管理注入，并改用受限的 search key 给前端。

## 目录

```
src/MeiliShop.Domain          实体、不变量
src/MeiliShop.Application     用例、端口、业务码、业务异常
src/MeiliShop.Infrastructure  EF Core、Meilisearch 适配器、同步队列、启动引导、OTel 埋点
src/MeiliShop.Api             端点、DTO、校验、信封、异常收口、wwwroot 演示页
tests/MeiliShop.UnitTests     单元 + Testcontainers 端到端
tests/MeiliShop.ArchTests     ArchUnitNET 分层规则
```
