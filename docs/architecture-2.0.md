# AgileConfig 2.0 架构与核心改动

本文面向在 `2.0` 分支上继续开发的人：用最短的篇幅说明 2.0 为什么这样设计、改了什么、代码在哪里。面向使用者的说明见 `README_CN.md` 的“关于高可用”“使用服务端”两节；部署示例见 `docker-compose.yml` 和 `deploy/k8s/`。

## 1. 一句话概括

**读写分离的快照节点架构。** 只有管理节点连接数据库并负责管理和发布；它把“客户端读取所需的全部数据”构建成一个不可变的配置快照，保存在内存和磁盘上。服务节点没有数据库，从管理节点同步快照。所有节点对客户端的读取都只读快照。

结果：

- 数据库或管理节点不可用时，客户端仍能读到最后一次发布的配置，节点重启后也能（磁盘快照）。
- 服务节点只需配置管理节点地址和节点令牌，不需要数据库连接。
- 管理节点和数据库仍是**写入**（发布、管理、注册中心）的单点，但不再是**读取**的单点。

2.0.0 是不兼容的大版本：不提供从 1.x 升级的迁移路径，被取代的旧机制直接删除，没有兼容开关。客户端协议和数据库表结构没有变化。

## 2. 演进背景

| 阶段 | 内容 |
|---|---|
| 1.x | 每个节点都直连同一个数据库，节点自行登记到 `agc_server_node` 表，管理端通过 HTTP `/RemoteOP` 代理操作其他节点。数据库故障时所有节点都无法提供配置。 |
| 阶段 0（#262，已合入 master） | 数据库韧性：熔断器（`DatabaseCircuitBreaker` / `DatabaseCircuitRegistry`）、数据库初始化与维护后台服务（`InitService`、`DatabaseMaintenanceService`，失败按 2/4/8/16/30 秒退避）、`DatabaseAvailabilityMiddleware` 在数据库不可用时返回 503 + `Retry-After`、管理端 `DatabaseStatusBanner`。 |
| 2.0 M1（#268） | 快照核心，管理节点的读取路径全部改读快照。 |
| 2.0 M2（#269） | 同步协议与无数据库的服务节点。 |
| 2.0 M3（#270） | 节点通道上的节点可见性与客户端操作，删除旧集群机制。 |
| 2.0 M4（#271） | 文档、部署示例、可观测性。 |
| #272 | 节点 id 可配置、快照文件名带生成时间、节点页精简。 |
| #273–#279、#281、#282 | 管理端 UI 2.0（见第 10 节）。 |
| #280 | 后端有漏洞的依赖包升级。 |

## 3. 设计原则与关键决策

| 主题 | 决策 |
|---|---|
| 总体 | 读写分离。不引入 Raft、Redis 等外部组件。 |
| 角色判定 | 只看 `node:upstream`：没配是管理节点，配了是服务节点。不再有 `adminConsole`、`cluster`。 |
| 连接方向 | 服务节点主动连管理节点，管理节点不需要知道服务节点地址（适合 K8s 扩缩容、NAT 后部署）。 |
| 同步通道 | HTTP(S) 下载整包快照（ETag/304）；WebSocket 只做通知、心跳、上报和管理请求。长连接只是加速，定期核对兜底，读取不依赖长连接。 |
| 快照 | 整包一个版本、不可变、原子切换；版本 = 内容 SHA-256（不含生成时间），内容不变则版本不变。 |
| 存储 | 内存 + 磁盘（gzip、带文件头和校验），保留当前版和上一版。 |
| 加密 | 第一版不加密，文件头已预留 `encryption` 字段。快照目录包含明文配置，文件权限由运维负责。 |
| 管理节点也读快照 | 管理节点和服务节点走同一套读取逻辑，进程内直接交接快照，不连接自己。 |
| 注册中心 | 只在管理节点运行（要写数据库）。服务节点与 1.13.4 的每个节点一样提供完整的注册中心接口：服务列表查询（1.x 和 v2）由内存中的只读副本回答，其余请求转发给管理节点；注册中心变化时管理节点通知服务节点更新副本，服务节点再通知自己的客户端。1.x 注册中心接口 `/api/registercenter` 与读取配置一样要求应用的 appId/secret Basic 认证（1.x 是匿名的）；v2 的 `/api/v2/service-instances` 整组接口（注册、注销、心跳、查询）都由 `Controllers/Client/v2/ServiceInstancesController` 提供并使用应用 Basic 认证，替代 1.13.4 中注册、心跳匿名、注销和查询要管理员的鉴权方式；它与 1.x 注册中心接口一一对应，沿用 1.x 的字段名（外加 `id`），SDK 只需改请求地址和少量状态码处理即可切换（见 `docs/api-v2.md`）。 |
| 老客户端 | 继续支持 1.7.6 及以下（快照加载时计算旧的 MD5 版本号）。 |

不做的事：数据库不可用时仍能发布；多个管理节点 / 管理节点高可用；服务节点之间互相同步；用户密码和应用密钥改存哈希。

## 4. 角色与拓扑

```mermaid
flowchart LR
    DB[(数据库)]
    M["管理节点<br/>无 node:upstream<br/>管理端 / 管理 API / 注册中心<br/>构建快照 + 客户端读取"]
    S1["服务节点 A<br/>node:upstream + node:token<br/>客户端读取 + 注册中心转发"]
    S2["服务节点 B"]
    C1([客户端]) --> M
    C2([客户端]) --> S1
    C3([客户端]) --> S2
    M --- DB
    S1 -- "GET /nodesync/snapshot (ETag)<br/>WS /nodesync/ws" --> M
    S2 -- "同上" --> M
```

| | 管理节点 | 服务节点 |
|---|---|---|
| 判定 | 没有 `node:upstream` | 有 `node:upstream`（必须同时有 `node:token`） |
| 数据库 | 需要 | 不需要 |
| 快照来源 | `NodeSnapshotService` 从数据库构建 | `NodeSyncClient` 从管理节点下载 |
| 对外 | 管理端 UI、管理 API、注册中心、客户端读取、`/nodesync/*` | 客户端读取（`ClientConfigController`、`PublishedConfigurationsController`、`/ws`），以及转发到管理节点的注册中心请求 |

单节点部署就是一个管理节点；需要扩容或读容灾时再加服务节点。

### 4.1 配置项（`NodeSyncOptions`）

| 配置项 | 用在 | 默认 | 说明 |
|---|---|---|---|
| `node:upstream` | 服务节点 | 无 | 管理节点绝对地址（http/https），自动补尾部 `/` 以保留 path base。WS 地址由它推导（ws/wss）。 |
| `node:token` | 两者 | 无 | 节点令牌。管理节点没配时 `/nodesync/*` 返回 404（不开放同步）；服务节点必须配。 |
| `node:id` | 两者 | 自动生成 | 节点标识，字母数字开头结尾，中间可含 `.` `_` `-`，最长 253。不配时生成 GUID 写入快照目录的 `node-id` 文件，之后保持不变。 |
| `node:snapshotDir` | 两者 | `data/snapshot` | 相对 ContentRootPath。包含明文配置。 |
| `node:syncIntervalSeconds` | 两者 | 30 | 管理节点核对数据库 / 服务节点核对管理节点的间隔，必须 > 0。 |
| `node:snapshotMaxStaleSeconds` | 服务节点 | 0（不限） | 与管理节点失联超过此时长后，快照视为过期：`/health/ready` 和客户端读取返回 503。 |

### 4.2 管理端口与客户端端口（`ListenerPorts`）

`admin_port` / `client_port` 都为空时沿用 `urls`，默认共用 5000。配置任一项后覆盖 `urls`，另一项缺省为 5000；相同端口共用监听，不同端口双向隔离。端口范围 1–65535；显式端口不能与 `Kestrel:Endpoints` 或 `preferHostingUrls=true` 混用。显式模式使用独立 Kestrel HTTP 监听，HTTPS 由对应反向代理提供。

`PortIsolationMiddleware` 在 `UsePathBase`、`UseRouting` 之后、所有可短路响应的业务中间件之前，按 `Connection.LocalPort` 和匹配到的 `ControllerActionDescriptor` 判断：`Controllers.Client` 及其子命名空间属于客户端，其余控制器属于管理。`/ws`、`/nodesync/*`、`/health/live`、`/health/ready` 也属于客户端；管理 UI 使用的 `/health/status` 属于管理。错误端口返回 404，不依赖可伪造的 Host/转发头。客户端端口不会执行 UI、静态文件、Swagger 中间件；CORS 预检也经过同样隔离。

服务节点只监听客户端端口，保留客户端控制器、注册转发、WebSocket 和健康接口（含 `/health/status`），不提供 `/nodesync/*` 服务端。`node:upstream` 指向管理节点的私网客户端端口，节点同步、注册转发共用它。认证、快照和角色边界不变。部署时只有 admin 入口可映射公网；客户端端口仍须由防火墙/内网 Service 保护，公网代理不能将客户端路径转发到该内网端口。

## 5. 配置快照

代码：`src/AgileConfig.Server.Snapshot/`（独立项目，不依赖数据层）。

### 5.1 内容（`NodeSnapshot`）

- 环境列表。
- 启用的应用：应用 id 和密钥（禁用 / 删除的应用不进快照，鉴权结果与 1.x 一致）。
- 每个（应用, 环境）的已发布配置：继承合并后的结果 + 发布时间线 id（客户端看到的版本号含义不变），配置按 `group:key` 排序。
- `Version`：内容规范化 JSON 的 SHA-256；`GeneratedAt` 不参与计算。
- `LegacyMd5`：给 1.7.6 及以下客户端用，加载时计算，不写入文件。
- `ChangedSince(previous)`：比较条目，得到有变化的（应用, 环境），只给这些客户端发 Reload。环境名不区分大小写。

`INodeSnapshotStore`（`NodeSnapshotStore`，单例实例）持有当前快照，`Swap` 原子切换并返回变化集合，`IsReady` 表示已有快照。

### 5.2 文件格式（`NodeSnapshotSerializer`）

```text
第 1 行：{"format":1,"compression":"gzip","encryption":"none","sha256":"..."}
其后：gzip({ version, generatedAt, content })
```

读取时校验 sha256 和 version；未知的 format 或 encryption 直接拒绝。

### 5.3 磁盘存储（`NodeSnapshotFileStore`）

```text
{node:snapshotDir}/
  node-id                                   节点标识（未配置 node:id 时生成）
  CURRENT                                   当前快照文件名
  snapshot-<UTC yyyyMMddHHmmss>-<version>   当前版
  snapshot-<UTC yyyyMMddHHmmss>-<version>   上一版
```

写入：写临时文件 → 校验 → 改名 → 原子替换 `CURRENT` → 清理，只保留当前和上一版。加载：`CURRENT` 指向的文件不可用就回退到其他文件并告警；都不可用视为没有快照。

### 5.4 管理节点上的构建与刷新

- `NodeSnapshotBuilder`（`AgileConfig.Server.Service`）：增量构建。`NodeSnapshotBuildState` 缓存每个（应用, 环境）已读的发布内容和每个环境的“发布记录数 + 最新一条”指纹；只重读有变化的部分。应用多于 8 个时按环境批量读取。某个环境读取失败时保留该环境的旧内容。
- `NodeSnapshotRefresher`（`Apisite/NodeSnapshotService.cs`）：
  - 服务层在数据提交后直接调用 `INodeSnapshotRefresher.RefreshAsync`：`ConfigService`（发布、回滚，带 appId/env）和 `AppService`（应用增删改、启用禁用，全量）。请求返回时快照已是新的。
  - 用信号量串行化，待处理的（应用, 环境）集合合并，短时间多次变更合并构建。
  - 切换：版本没变直接返回；先写盘（失败只记日志，数据库才是真相源）→ `Swap` → 给受影响客户端发 Reload → `NodeSyncHub.NotifyAsync` 通知服务节点。
- `NodeSnapshotService`（后台服务）：启动时先加载磁盘快照（在第一个请求之前），等数据库就绪后每 `node:syncIntervalSeconds` 做一次带 `verify` 的构建，兜住直接改库等绕过服务层的变更；失败按 2–30 秒退避。

## 6. 节点同步协议

代码：`src/AgileConfig.Server.Apisite/NodeSync/`。

### 6.1 端点（管理节点，`NodeSyncMiddleware`）

这些端点都要求请求头 `X-AgileConfig-Node-Token`，用 SHA-256 后固定时间比较；错误返回 401。它位于 `DatabaseAvailabilityMiddleware` 之前，所以数据库故障时服务节点仍能同步。

| 端点 | 作用 |
|---|---|
| `GET /nodesync/snapshot` | 返回序列化后的当前快照，`ETag` = 版本；`If-None-Match` 命中返回 304；还没有快照返回 503。序列化结果按版本缓存。 |
| `GET /nodesync/registry` | 返回服务列表：v2 列表项（`id` 加 1.x 列表的字段），按管理节点数据库的顺序；`ETag` 与 `GET /api/v2/service-instances` 的 `ETag` 相同（覆盖实例 id，与顺序无关）；`If-None-Match` 命中返回 304；数据库初始化中或不可用返回 503。每次请求读一次数据库，不缓存。 |
| `GET /nodesync/ws` | 节点通道（WebSocket）。连上后先推一次当前版本。 |

### 6.2 节点通道消息（`NodeSyncMessage`，单条上限 64KB）

| 类型 | 方向 | 用途 |
|---|---|---|
| `snapshot` | 管理 → 服务 | 快照版本已变化，服务节点立即同步。 |
| `registry` | 管理 → 服务 | 注册中心已变化，服务节点立即拉取服务列表副本。 |
| `report` | 服务 → 管理 | 心跳（30 秒）与上报：节点 id、`InstanceId`、快照版本、客户端数量等。 |
| `refused` | 管理 → 服务 | 拒绝该连接（节点 id 冲突），两端都记错误日志。 |
| `request` / `response` | 管理 ⇄ 服务 | 管理节点向服务节点发起的请求：`clients`（分页列出客户端，`After`/`Next`）和 `action`（对单个客户端、某应用/环境的客户端或全部客户端发 Reload / 下线等）。 |

节点身份规则（`NodeSyncHub`）：

- `InstanceId` 是每个进程的 GUID，用来区分“同一节点重连”和“另一个节点用了相同 id”。
- 拒绝：与管理节点 id 相同；或该 id 被另一个 `InstanceId` 占用且对方在 `StaleAfter`（3 个心跳周期）内还有心跳。
- 同一 `InstanceId` 重连时替换旧连接。

### 6.3 服务节点流程（`NodeSyncClient`）

1. 启动：加载磁盘快照，恢复 `NodeSyncStatus`（上次确认时间）。
2. 两个并行循环：
   - 轮询：每 `node:syncIntervalSeconds` 用 `If-None-Match` 请求快照；304 视为“已确认”。失败按退避重试，**始终保留已在提供的快照**。
   - 通道：连接 `/nodesync/ws`，收到 `snapshot` 就立即同步，处理 `request`，定期 `report`；断开后退避重连。
   - 服务列表副本（`ServiceRegistryReplica`）：连上通道、收到 `registry` 以及每次轮询时，用 `If-None-Match` 请求 `/nodesync/registry`；只保存在内存，失败时保留旧副本。拿到新列表就替换副本，并由它生成 1.x 和 v2 列表的回复；1.x 服务列表版本（与心跳回复、客户端 SDK 计算的 MD5 相同）变化时，再通知本节点客户端重新加载服务列表。
3. 新快照：反序列化校验 → **先写盘**（写不了盘的节点重启会丢快照）→ `Swap` → 给受影响客户端发 Reload → 上报。
4. `401` / `404` 给出明确的错误信息（令牌错误 / 管理节点没配令牌）。

## 7. 读取路径

所有节点上，以下位置只读 `INodeSnapshotStore`，1.x 的数据库查询和 5 秒 / 60 秒缓存已删除：

| 位置 | 用途 |
|---|---|
| `AppBasicAuthService` | 客户端应用鉴权 |
| `Controllers/Client/ClientConfigController` | 1.x 客户端 REST 读取 `api/config/app/...` |
| `PublishedConfigurationQueryService`（Application） | v2 `published-configurations`（`Controllers/Client/v2/PublishedConfigurationsController`） |
| `WebsocketHandlerMiddleware` 握手、`MessageHandler` / `OldMessageHandler` | `/ws` 鉴权与版本检查 |
| `V2EnvironmentFilterAttribute`、`EnvQueryStringBinder` | 环境校验 |

管理端 / 管理 API 仍然读写数据库（经过熔断器）。

## 8. 健康检查、降级与可观测性

`DatabaseAvailabilityMiddleware`：

| 端点 / 请求 | 行为 |
|---|---|
| `GET /health/live` | 始终 `ok`。 |
| `GET /health/ready` | 有快照且未过期才 `ok`，否则 503。 |
| `GET /health/status` | 匿名，`{ role, database, snapshotReady }`，`database` 为 `initializing` / `unavailable` / `available`，服务节点为 null。不暴露 provider 和错误细节。管理端 `DatabaseStatusBanner` 读它。 |
| 客户端读取（`/ws`、`GET api/config/app/{id}`、v2 published-configurations） | 只看快照：没有快照或已过期返回 503，不等数据库。 |
| 其他请求（管理节点） | 数据库初始化中返回 503；执行中抛 `DatabaseUnavailableException`（熔断打开）也转成 503 + `Retry-After`。 |

服务节点上 `ServiceNodeRegistryMiddleware` 把 `/api/registercenter`、`/api/v2/service-instances` 下的所有请求交给 `RegistryForwarder`，经 `INodeSyncTransport` 原样转发到管理节点（保留 `Authorization` 由管理节点鉴权，去掉逐跳头和节点令牌，追加 `X-Forwarded-For`，10 秒超时；管理节点按自己地址生成的 `Location` 改写为本节点地址），管理节点不可达时返回 503 + `Retry-After: 2`。所有 v2 服务实例接口（注册、注销、心跳、查询）均使用应用 Basic 认证。例外是服务列表查询：1.x 的 `GET /api/registercenter/services`、`/services/online`、`/services/offline`，以及 v2 的 `GET /api/v2/service-instances`（不带 `status` 或带一个有效的 `status`）。拿到第一份副本后由 `ServiceRegistryReplica` 直接回答（先按本节点快照校验应用 Basic 认证，失败返回 403；还没有快照时转发），内容与管理节点相同（v2 还有相同的 `ETag`，支持 `If-None-Match` 返回 304），管理节点不可达时也能回答（副本不设过期时间）；拿到副本之前仍转发。无效的 `status` 和其他 v2 服务实例请求转发，管理节点不可达时返回 503。WebSocket 的 `s:ping:{id}` 心跳由 `MessageHandler` 经 `RegistryForwarder.HeartbeatAsync` 带上客户端连接时的 `Authorization` 转发，成功时回服务列表版本；实例不存在或管理节点不可达时不回（与 1.13.4 以及管理节点数据库不可用时一致），连接保持；其他无法处理的消息与 1.13.4 一样回 `0`。管理节点的 `IClientBroadcaster` 是 `NodeClientBroadcaster`：除本节点客户端外，还经 `NodeSyncHub.NotifyRegistryAsync` 发 `registry` 消息，各服务节点更新副本后再通知自己的客户端重新加载服务列表。`ServiceNodeControllerFeatureProvider` 移除其他控制器，其余路由 404。

指标（`Metrics/MeterService.cs`，meter `AgileConfigMeter`，配置 `otlp:metrics:endpoint` 后导出）：原有 App/Config/Service/Client/Node 计数、CPU、内存、拉取计数，2.0 新增 `SnapshotInfo`、`SnapshotGeneratedTime`、`SnapshotLastSyncTime`、`SnapshotLastSyncSuccess`、`SnapshotLastSuccessfulSyncTime`，数据来自 `NodeSnapshotSyncState`。

## 9. 2.0 删除了什么

| 删除 | 取代 |
|---|---|
| 直连数据库的普通节点、`adminConsole` / `cluster` 配置、节点启动自行登记 | 角色由 `node:upstream` 决定 |
| `agc_server_node` 表的使用（表仍在，不再读写）、`ServerNodeService` / `ServerNodeRepository` | 管理节点内存中的已连接节点列表 |
| 手动增删节点（UI、`api/node`、`api/v2/nodes` 的写操作） | 节点页只读 |
| `/RemoteOP/*`、`RemoteServerNodeProxy` 的 HTTP 调用（原本无认证） | 节点通道 `request` / `response` |
| `NodeMonitorService` 节点探测 | 通道连接状态与心跳 |
| `ConfigStatusUpdateEventHandlers` 等事件驱动的通知 | 服务层提交后直接刷新快照 |
| 读取路径上的 5 秒 / 60 秒缓存和数据库查询 | 快照 |

节点列表、客户端列表和客户端操作统一走 `INodeDirectory`（`Apisite/NodeSync/NodeDirectory.cs`）：本节点的客户端在进程内处理，服务节点的客户端经 `NodeSyncHub.RequestAsync` 发请求。

## 10. 管理端 UI 2.0

代码：`src/AgileConfig.Server.UI/react-ui-antd`（UmiJS + antd v6 / ProComponents，不在 sln 中，用 npm 单独构建测试；hash 路由，挂在 `/ui#/`）。只考虑桌面端。

- **视觉**：紫色主色（亮 `#722ed1`，暗 `#9a5ce6`）；环境色 DEV `#0e9f9f`、TEST `#2f54eb`、STAGING `#d46b08`、PROD `#e5484d`（`utils/envColor.ts`，含暗色和自定义环境 fallback）；技术字段（id、appId、地址、哈希）用等宽字体。侧边菜单分组。
- **主题**：浅色 / 暗色 / 跟随系统三态（`utils/theme.ts`，localStorage `agileconfig.theme`），`app.tsx` 两套 token + `theme.darkAlgorithm`。顶栏下拉切换。
- **共享组件**（`src/components/`）：`PageHeader`、`KpiCard`、`StatusBadge`、`HashChip`、`EnvTag`、`EnvSegmented`、`NodeTopology`、`DatabaseStatusBanner`、`GlobalHeader/TopBar`；列表页共享样式 `src/styles/listPage.less`。
- **首页**：问候 + KPI 卡片；节点拓扑（`NodeTopology`：数据库 → 管理节点 → 服务节点，按状态着色，节点多时紧凑模式；宽度 780–1200 自适应，超过 1200 居中；sqlite 时不画数据库框，在管理节点上显示 `● sqlite` 标签，provider 来自登录后的 `Home/sys` 返回的 `dbProvider`）；当前快照卡片；最近发布（`GET /config/recentPublishes?top=N`，按权限过滤）；最近访问（localStorage）。
- **节点页**：只读，管理节点带“管理”标记，显示快照版本和在线 / 离线（快照同步状态在首页拓扑上看）。
- **配置项页**：环境 `EnvSegmented`、待发布提示条、发布前差异抽屉（`PendingDiff`）、版本历史。
- **应用页**：默认卡片视图（`AppCards`，按应用组分段），可切回列表（localStorage `agileconfig.apps.view`），两种视图共用同一个 ProTable 的查询和分页。
- **其他页**（客户端、服务、用户、角色、日志）：统一 PageHeader + `cardBordered` ProTable。

前端注意事项：

- 颜色一律用 antd token 或 `var(--ant-*)`，不要用 less 颜色变量（暗色会失效）。
- antd v6 的 `Tag` 不再自带右边距，多个 Tag 需要 `Space` 并设间距。
- Jest 不带 jsdom，组件逻辑尽量抽成纯函数（如 `NodeTopology/layout.ts`）再测。
- 文案中英文同步：`src/locales/zh-CN`、`src/locales/en-US`。

## 11. 代码地图

| 关注点 | 位置 |
|---|---|
| 角色装配、中间件顺序 | `src/AgileConfig.Server.Apisite/Startup.cs` |
| 快照模型、序列化、文件存储、Store | `src/AgileConfig.Server.Snapshot/` |
| 快照构建 | `src/AgileConfig.Server.Service/NodeSnapshotBuilder.cs` |
| 快照刷新与后台核对 | `src/AgileConfig.Server.Apisite/NodeSnapshotService.cs` |
| 节点同步（Options、Middleware、Hub、Client、Transport、Status、Directory、注册中心转发） | `src/AgileConfig.Server.Apisite/NodeSync/` |
| 健康检查与 503 | `src/AgileConfig.Server.Apisite/DatabaseAvailabilityMiddleware.cs` |
| 数据库初始化 / 维护 / 熔断 | `Apisite/DatabaseMaintenanceService.cs`、`InitService`、`Data.Abstraction/DatabaseCircuitBreaker.cs`、`Data.Repository.Selector/DatabaseCircuitRegistry.cs` |
| 客户端读取 | `Controllers/Client/ClientConfigController.cs`、`Controllers/Client/v2/PublishedConfigurationsController.cs`、`Application/Configurations/PublishedConfigurationQueryService.cs`、`Websocket/` |
| 指标 | `Apisite/Metrics/MeterService.cs` |
| 应用层 / v2 API | `docs/application-layer.md`、`docs/api-v2.md` |
| 部署示例 | `docker-compose.yml`（MySQL + 管理节点 `admin` + 服务节点 `node1`、`node2`）、`deploy/k8s/`（management.yaml、service-node.yaml、secret 示例） |

中间件顺序：

- 管理节点：ReactUi → CORS → 静态文件 → WebSockets → `NodeSyncMiddleware` → `DatabaseAvailabilityMiddleware` → `WebsocketHandlerMiddleware` → 路由 / 认证 → MVC。
- 服务节点：CORS → `DatabaseAvailabilityMiddleware` → `ServiceNodeRegistryMiddleware` → WebSockets → `WebsocketHandlerMiddleware` → MapControllers。

DI 注意：`NodeSnapshotStore`、`WebsocketCollection`、`NodeSyncHub`、`NodeClientBroadcaster` 以**实例**注册为单例，因为事件总线会构建自己的容器，必须共享同一个对象。`TinyEventBus` 的处理器表是静态的，`Register` 按类型去重，同一进程内多个宿主（如测试）不会让处理器重复执行。

## 12. 测试

| 范围 | 位置 / 命令 |
|---|---|
| 快照、同步、节点可见性、服务节点、数据库韧性的集成测试 | `test/ApiSiteTests/`：`NodeSnapshotTests`、`NodeSnapshotIntegrationTests`、`ServiceNodeIntegrationTests`（`ServiceNodeTestHost` 在进程内起管理节点 + 服务节点）、`NodeVisibilityIntegrationTests`、`DatabaseResilienceTests`、`DatabaseMaintenanceTests`、`RecentPublishesIntegrationTests`、`HomeControllerSysTests` |
| 多数据库仓储 | `test/AgileConfig.Server.ServiceTests`（Testcontainers，需要 Docker） |
| 后端全部 | `dotnet test` |
| 前端单测 | `react-ui-antd` 下 `npm test`；类型检查 `npx tsc --noEmit` |
| 端到端 | `react-ui-antd` 下 `npm run build` 后 `E2E_SKIP_UI_BUILD=1 npx playwright test`；多节点 Docker 场景见 `e2e/docker/` 和 `.github/workflows/e2e-docker.yml` |

## 13. 已知限制与后续方向

| 限制 / 风险 | 现状与可选方向 |
|---|---|
| 管理节点和数据库是写入单点 | 只影响发布、管理和注册中心；读取不受影响。多管理节点不在 2.0 范围。 |
| 每次发布服务节点都下载整包快照 | 已压缩、合并变更、ETag/304。不够时可改为按应用分包增量同步。 |
| 服务节点失联期间，密钥修改和应用禁用不生效 | `node:snapshotMaxStaleSeconds` 可限制；节点页显示各节点快照版本。 |
| 所有已发布配置都在每个节点内存中 | 大数据量时注意内存。 |
| 快照明文落盘 | 文件头已预留加密字段，可做成可选加密（密钥不能与快照同卷才有意义）。 |
| 注册中心只在管理节点 | 服务节点转发注册、心跳等请求，管理节点不可达时返回 503；服务列表查询（1.x 和 v2）由服务节点的只读副本回答，管理节点下线时仍可读取（可能不是最新）。 |
| 没有快照的新服务节点依赖管理节点 | 可选：从其他服务节点获取快照。 |

## 14. 后续任务从哪里看起

- 改快照内容或格式：先看 `NodeSnapshot.cs`、`NodeSnapshotSerializer.cs`；改格式要升 `format` 并保证旧文件被拒绝或兼容；跑 `NodeSnapshotTests`。
- 新增会影响客户端读取的写操作：在服务层提交后调用 `INodeSnapshotRefresher.RefreshAsync`（参考 `ConfigService`、`AppService`），并确认 `NodeSnapshotBuilder` 会读到它。
- 新增客户端读取接口：只读 `INodeSnapshotStore`；需要在服务节点可用的话，加入 `ServiceNodeControllerFeatureProvider` 白名单，并考虑 `DatabaseAvailabilityMiddleware.IsClientRead`。
- 新增管理节点对服务节点的操作：扩展 `NodeSyncMessage` 的 `request` 命令，在 `NodeDirectory` 发起、`NodeSyncClient` 处理；注意 64KB 消息上限。
- 改管理端页面：先看第 10 节的共享组件和注意事项，颜色用 token，文案中英同步。
