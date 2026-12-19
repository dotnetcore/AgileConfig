<p align="center">
    <img height="130" src="https://static.xbaby.xyz/blog/ac.png" style="height: 130px">
</p>
    
<h1 align="center">AgileConfig</h1>

> [!TIP]
> **For AI Agent Read — [AI Agent 请先阅读 AGENTS.md](AGENTS.md)**
>
> 面向 AI 编程助手的快速指南：项目用途、架构、安装运行、构建测试命令和代码导航。

> [!IMPORTANT]
> 🎉 **AgileConfig 2.0.0 正式版已发布！** Docker 镜像 tag：**`v-2.0.0`**
>
> ```shell
> docker pull kklldog/agile_config:v-2.0.0
> # 国内镜像
> docker pull registry.cn-shanghai.aliyuncs.com/kklldog/agile_config:v-2.0.0
> ```
>

> [!WARNING]
> **升级到 2.0 前，务必完整备份数据库并确认备份可恢复！**
>
> 1.13.x 单节点可尝试复用原数据库，多节点不支持原地滚动升级。仍在使用 1.x 的用户请固定当前镜像版本，不要使用 `latest`。详见 [2.0.0 不兼容变更](#200-不兼容变更) 和 [发布说明](https://github.com/dotnetcore/AgileConfig/releases/tag/v-2.0.0)。




[![Member project of .NET Core Community](https://img.shields.io/badge/member%20project%20of-NCC-9e20c9.svg)](https://github.com/dotnetcore)
[![package workflow](https://github.com/dotnetcore/AgileConfig/actions/workflows/release-xxx.yml/badge.svg)](https://github.com/dotnetcore/AgileConfig/actions/workflows/release-xxx.yml)
![GitHub stars](https://img.shields.io/github/stars/dotnetcore/AgileConfig)
![Commit Date](https://img.shields.io/github/last-commit/dotnetcore/AgileConfig/master.svg?logo=github&logoColor=green&label=commit)
![Nuget](https://img.shields.io/nuget/v/agileconfig.client?label=agileconfig.client)
![Nuget](https://img.shields.io/nuget/dt/agileconfig.client?label=client%20download)
![Docker image](https://img.shields.io/docker/v/kklldog/agile_config?label=docker%20image)
![GitHub license](https://img.shields.io/github/license/dotnetcore/AgileConfig)
![build workflow](https://github.com/dotnetcore/AgileConfig/actions/workflows/master-ci.yml/badge.svg)
    
# [English](https://github.com/dotnetcore/AgileConfig/blob/master/README_EN.md) | [中文看这里](https://github.com/dotnetcore/AgileConfig/blob/master/README.md)
    
这是一个基于.net core开发的轻量级配置中心。说起配置中心很容易让人跟微服务联系起来，如果你选择微服务架构，那么几乎逃不了需要一个配置中心。事实上我这里并不是要蹭微服务的热度。这个世界上有很多分布式程序但它并不是微服务。比如有很多传统的SOA的应用他们分布式部署，但并不是完整的微服务架构。这些程序由于分散在多个服务器上所以更改配置很困难。又或者某些程序即使不是分布式部署的，但是他们采用了容器化部署，他们修改配置同样很费劲。所以我开发AgileConfig并不是为了什么微服务，我更多的是为了那些分布式、容器化部署的应用能够更加简单的读取、修改配置。    
AgileConfig秉承轻量化的特点，部署简单、配置简单、使用简单、学习简单，它只提取了必要的一些功能，并没有像Apollo那样复杂且庞大。但是它的功能也已经足够你替换webconfig，appsettings.json这些文件了。如果你不想用微服务全家桶，不想为了部署一个配置中心而需要看N篇教程跟几台服务器那么你可以试试AgileConfig  ：）   
    
国内 Atomgit 托管: [AgileConfig](https://atomgit.com/dotnetcore/AgileConfig)

💖💖 镜像拉不下来的看这：  
由于众所周知的原因，最近在国内很难从 docker hub 上拉取镜像，所以在 aliyun 上做了一个公共的仓库：   
👉docker pull registry.cn-shanghai.aliyuncs.com/kklldog/agile_config:latest   
👉docker pull registry.cn-shanghai.aliyuncs.com/kklldog/agile_config:test


❤️❤️ 演示地址：[AgileConfig Server Demo](https://agileconfig-server.xbaby.xyz)   用户名：admin 密码：123456   
🎥[演示视频](https://www.bilibili.com/video/BV1FwqeYcEy9/?vd_source=767c7a8e20240041358ff961ab0cb9e5)

社区资源：   
.NET 客户端项目：[AgileConfig_Client](https://github.com/kklldog/AgileConfig_Client)   
JAVA 客户端项目：[AgileConfig_JClient](https://github.com/kklldog/agileconfig-jclient)   
GO 客户端项目：[AgileConfig_GoClient](https://github.com/kklldog/agileconfig_client_go)  
Python 客户端项目：[AgileConfig_GoClient](https://github.com/kklldog/agileconfig_client_python)  
GO 客户端项目：[go-agile-config](https://github.com/animacaeli/go-agile-config)  
Python 客户端项目：[py-agile-config](https://github.com/animacaeli/py-agile-config)  
Nodejs 实现的客户端: [node-agile-client](https://github.com/LetTTGACO/node-agile-client)    
Rust 实现的客户端: [agile-config-client](https://crates.io/crates/agile-config-client)  
Blazor 实现的管理界面：[AgileConfigBlazorUI](https://github.com/EzrealJ/AgileConfigBlazorUI)  

示例项目：    
[AgileConfig MVCSample](https://github.com/kklldog/AgileConfig_Client/tree/master/AgileConfigMVCSample)   
[AgileConfig WPFSample](https://github.com/kklldog/AgileConfig_Client/tree/master/AgileConfigWPFSample)    
[AgileConfig ConsoleSample](https://github.com/kklldog/AgileConfig_Client/tree/master/AgileConfigConsoleSample)    
💥💥教程（提问之前请看完以下文章）：   
[教程 - 如何使用AgileConfig.Client读取配置](https://www.cnblogs.com/kklldog/p/how-to-use-agileconfigclient.html)    
[教程- 如何使用服务注册与发现](https://www.cnblogs.com/kklldog/p/agileconfig-160.html)   
[教程 - 如何开启 SSO](https://www.cnblogs.com/kklldog/p/agileconfig-170.html)   
💥[常见问题，必看！！！](https://github.com/kklldog/AgileConfig/wiki/%E5%B8%B8%E8%A7%81%E9%97%AE%E9%A2%98%EF%BC%8C%E5%BF%85%E7%9C%8B%EF%BC%81%EF%BC%81%EF%BC%81)  
[关于多环境的部署说明](https://github.com/dotnetcore/AgileConfig/wiki/%E5%85%B3%E4%BA%8E-1.5-%E7%89%88%E6%9C%AC%E6%94%AF%E6%8C%81%E5%A4%9A%E7%8E%AF%E5%A2%83%E7%9A%84%E8%AF%B4%E6%98%8E)   
[如何对接 OpenTelemetry 查看 log，trace，metric](https://mp.weixin.qq.com/s/QoagvZrCby1jI6g3XzZUAg) 
   
Restful API:   
[✈️ restful api](https://github.com/kklldog/AgileConfig/wiki/Restful-API)
   
## 版本变更
[📝 GitHub Releases](https://github.com/dotnetcore/AgileConfig/releases)

### 2.0.0 不兼容变更

> [!WARNING]
> **先停止所有 1.x 节点，完整备份主数据库和各环境的独立数据库，并验证备份可以恢复。**
> 2.0 启动时会更新内置角色的权限。请先用备份副本试升级；如需回退，停止 2.0，恢复升级前的数据库备份，再启动原版本。

- **1.13.x 单节点**：可尝试直接复用原数据库。保留数据库连接配置，移除 `adminConsole` 和 `cluster`，不设置 `node:upstream`。仅在 SQLite 上验证过从 1.13.4 升级到 2.0.0，无需执行表结构迁移脚本。其他版本和数据库请先在测试环境验证。
- **1.13.x 多节点**：不支持按原拓扑滚动升级。请重新部署为一个连接数据库的管理节点和不直连数据库的服务节点。
- **更早的 1.x 版本**：建议全新安装 2.0.0。

| 2.0.0 删除的内容 | 替代方式 |
| --- | --- |
| 多个节点连接同一个数据库（`adminConsole=false` 的节点） | 一个连接数据库的管理节点，加上不连接数据库的服务节点（`node:upstream`） |
| `adminConsole`、`cluster` 配置项，以及节点启动时自行登记地址 | 角色由 `node:upstream` 决定，管理界面总在管理节点上 |
| 手动添加、删除节点：管理界面、`POST`/`DELETE /api/node`、`POST`/`DELETE /api/v2/nodes`、节点增删权限 | 只读的节点列表，显示管理节点和已连接的服务节点。2.0 不再使用 `agc_server_node` 表，复用旧库时无需手动删表 |
| `/RemoteOP/*` 接口和节点之间的 HTTP 调用 | 带令牌认证的节点通道 `/nodesync/ws` |
| 客户端读取配置时访问数据库，并依赖短时缓存 | 配置快照，见下文 |
| 每个节点都提供服务注册中心 | 服务注册中心在管理节点上，服务节点用内存中的副本回答服务列表查询（1.x 和 v2），其他服务注册请求转发给管理节点 |
| 匿名访问 1.x 服务注册接口 `/api/registercenter`（注册、注销、心跳、服务列表） | 与读取配置一样使用应用的 appId 和 secret 做 Basic 认证，认证失败返回 `403`；需要使用支持该认证的新版 `AgileConfig.Client` |
| 1.13.4 的 v2 服务实例接口（`/api/v2/service-instances`）：注册、心跳匿名，注销和查询要管理员，字段名自成一套 | 与 1.x 注册中心接口一一对应的客户端接口：注册、注销、心跳和查询全部使用应用的 appId 和 secret 做 Basic 认证（认证失败返回 `403`）；实例使用 1.x 的字段名（`serviceId`、`serviceName`、`ip`、`metaData`、`heartBeatMode`、`checkUrl`、数字 `status` 等）外加 `id`，`serviceId` 和 `serviceName` 必填。见 `docs/api-v2.md` |

配置客户端及其通讯协议不变，老版本客户端仍然可以读取配置；但老版本客户端调用 1.x 服务注册接口时不带认证信息，会被拒绝。
   
## 联系作者
[📧 联系](#联系我)
## 打赏
[❤️❤️❤️ 打赏](#如果觉得这个项目对你有帮助可以给作者早餐加个蛋)
## 特点
1. 部署简单，最少只需要一个数据节点，支持docker部署
2. 支持多节点分布式部署来保证高可用
3. 配置支持按应用隔离，应用内配置支持分组隔离
4. 支持多环境
5. 应用支持继承，可以把公共配置提取到一个应用然后其它应用继承它
6. 使用长连接技术，配置信息实时推送至客户端
7. 支持IConfiguration，IOptions模式读取配置，原程序几乎可以不用改造
8. 配置修改支持版本记录，随时回滚配置
9. 如果所有节点都故障，客户端支持从本地缓存读取配置
10. 支持Restful API维护配置
11. v-1.6.0 以上已支持服务注册与发现
12. v-1.7.0 以上已支持 SSO/OIDC
13. v-1.9.0 以上已支持 mongodb 作为存储
14. v-1.9.4 以上支持 OpenTelemetry🍭🍭🍭

    
## 💥 务必在使用 AgileConfig 之前仔细阅读以下文档
## 架构
```mermaid
flowchart TB
    Admin["浏览器 / REST API<br/>管理界面、管理接口"]
    DB[("数据库<br/>SQL Server · MySQL · SQLite<br/>PostgreSQL · Oracle · MongoDB")]
    M["管理节点<br/>（不配置 node:upstream）<br/>管理界面 · 管理接口<br/>服务注册中心 · 配置快照"]
    S1["服务节点<br/>（node:upstream + node:token）<br/>配置快照 · 服务列表副本"]
    S2["服务节点<br/>（node:upstream + node:token）<br/>配置快照 · 服务列表副本"]
    C1["应用 + AgileConfig.Client"]
    C2["应用 + AgileConfig.Client"]
    C3["应用 + AgileConfig.Client"]

    Admin --> M
    M <--> DB
    M == "快照同步<br/>/nodesync/ws · /nodesync/snapshot" ==> S1
    M == "快照同步" ==> S2
    S1 -. "转发服务注册请求" .-> M
    S2 -. "转发服务注册请求" .-> M
    C1 -- "WebSocket /ws · REST" --> M
    C2 -- "WebSocket /ws · REST" --> S1
    C3 -- "WebSocket /ws · REST" --> S2
```
AgileConfig的架构比较简单，主要是分3块：
### 客户端
客户端程序是使用netstandard2.0开发的一个类库，方便.net core程序接入，nuget搜 agileconfig.client 就可以安装。可以在启动客户端的时候配置多个节点的地址，客户端会随机挑选一个进行连接，连接成功后会维持一个websocket长连接。如果连接的节点发生故障导致连接中断，客户端会继续随机一个节点进行连接，直到连接成功。
### 节点、管理程序
节点是使用asp.net core开发的一个服务，分为两种角色：没有配置 `node:upstream` 的是管理节点，连接数据库，同时提供管理程序、服务注册中心和客户端配置读取；配置了 `node:upstream` 的是服务节点，不连接数据库，从管理节点同步配置快照，为客户端提供配置读取，并把服务注册请求转发给管理节点。详见下文的[管理节点与服务节点](#管理节点与服务节点)。
### 数据库
使用数据库来存储数据，目前支持 `Sqlserver`, `Mysql`, `Sqlite`, `PostgreSql`, `Oracle` 五种关系型数据库以及 `mongodb` 非关系型数据库。最新版本已经切换为Freesql为数据访问组件。Freesql对多数据库的支持更加强劲，特别是对国产数据库的支持。但是因为没有国产数据库的测试环境，本项目并未支持，如果有需要我可是开分支尝试支持，但是测试工作就要靠用户啦。
### 关于高可用
服务节点不连接数据库，可以横向部署多个来防止单点故障。在客户端配置多个节点地址后，客户端会随机连接至某个节点。
| 问题 | 影响 | 说明 |   
| ---- | ---- | ---- |   
| 数据库不可用 | 不能修改和发布配置，客户端无影响 | 所有节点继续用快照提供读取，重启后只要快照目录还在也能继续读取；管理接口和服务注册接口返回 `503`（服务节点上的服务列表查询仍由副本回答），管理界面显示只读提示 |
| 管理节点下线 | 无法维护配置，服务注册不可用，客户端无影响 | 连接在管理节点上的客户端重连至其他节点；服务节点继续用最后一次同步的快照提供读取，重启后从快照目录恢复，管理节点恢复后自动同步。配置了 `node:snapshotMaxStaleSeconds` 时，超时后服务节点停止提供读取。服务节点上的服务列表查询用最后一份副本回答，其他服务注册请求返回 `503` |
| 某个服务节点下线 | 客户端重连至其他节点 | 无任何影响 |    
| 所有节点下线 | 客户端从内存读取配置 | 启动的客户端会从内存读取配置，未启动的客户端会再尝试连接到节点多次失败后，尝试从本地文件缓存读取配置，保证应用可以启动 |    
   
数据库只由管理节点访问。管理节点和数据库仍是写入、管理和服务注册的单点，但不再是读取的单点；生产环境应同时配置数据库自身的高可用、备份和故障切换。服务节点与管理节点失联期间发布的变更，包括修改应用密钥和禁用应用，要等它重新同步后才在该节点生效，可用 `node:snapshotMaxStaleSeconds` 限制旧快照的使用时间。

#### 数据库故障与恢复

节点在数据库初始化失败时保留进程并自动重试，重试间隔从 2 秒递增到最多 30 秒。初始化完成前，管理接口和服务注册接口返回 `503` 和 `Retry-After`，不会使用虚构的默认环境或绕过鉴权。数据库恢复并完成初始化后自动恢复服务。客户端读取配置不受此限制，见下文的配置快照。`GET /health/live` 不依赖数据库，可用于容器存活探测；返回 `200` 仅表示进程存活，不表示配置服务可用。

注册中心健康检查由宿主管理，失败后会退避重试，停止时取消 HTTP 检查并等待本轮任务结束，不会因为一次数据库异常永久退出。启动和数据库恢复后的心跳宽限期内，暂停根据旧心跳判定不健康或删除服务；主动 HTTP 健康检查仍会运行。宽限期应覆盖客户端的重连及心跳时间。

仓储访问按数据库连接配置独立熔断，共用连接配置的环境共用熔断状态。默认连续 3 次连接、超时等可恢复数据库故障后熔断 10 秒，期间快速失败；到期只放行一次仓储探测，成功后恢复。查询语法、约束和请求取消不作为数据库不可用处理。熔断异常通过 HTTP 返回 `503`，数据库写入不会被自动重试。

| 配置项 | 默认值 | 说明 |
| --- | --- | --- |
| `databaseResilience:failureThreshold` | `3` | 连续数据库连接故障阈值，必须大于 0 |
| `databaseResilience:breakSeconds` | `10` | 熔断等待秒数，必须大于 0 |
| `serviceHealthCheckRecoveryGraceSeconds` | `60` | 启动和恢复后暂停心跳过期处理的秒数，必须大于 0 |
| `node:snapshotDir` | `data/snapshot` | 配置快照目录，相对路径相对于程序的工作目录 |
| `node:syncIntervalSeconds` | `30` | 快照核对间隔秒数：管理节点与数据库核对，服务节点与管理节点核对，必须大于 0 |

Docker 环境变量示例：`databaseResilience__breakSeconds=10`。已在执行的数据库调用仍受数据库驱动的连接/命令超时控制，请合理设置连接串中的超时。

#### 配置快照

节点把已发布的配置、启用的应用及其密钥保存为一份快照，放在内存和本地目录中。客户端读取配置、客户端鉴权和版本检查都只读快照，不访问数据库，所以数据库不可用时客户端仍能读到最后一次发布的配置。节点在数据库不可用时重启，只要快照目录还在，也能继续提供读取。

- 发布、回滚和应用变更完成后，节点立即更新快照，并通知受影响的客户端重新加载。此外每隔 `node:syncIntervalSeconds` 秒与数据库核对一次。
- 数据库不可用期间不能发布配置，管理接口和服务注册接口返回 `503`。
- `GET /health/ready` 在快照已加载时返回 `200`，可用于就绪探测。
- 快照目录以明文保存已发布的配置和应用密钥，应按数据库文件同等级别保护。容器部署时请把它挂载到持久卷，否则容器重建后要等数据库可用才能提供读取。
- 快照目录保留当前快照和上一份快照。快照文件名为 `snapshot-<生成时间>-<版本>`：生成时间是管理节点生成该快照的时间，UTC，格式 `yyyyMMddHHmmss`；版本是快照内容的哈希。`CURRENT` 文件记录正在使用的快照文件名。

#### 管理节点与服务节点

- **管理节点**：没有配置 `node:upstream` 的节点。连接数据库，提供管理界面、管理接口和服务注册中心，同时为客户端提供配置。管理界面总是开启，`adminConsole` 配置项已删除；`cluster` 配置项和节点启动时自行登记地址的功能也已删除。
- **服务节点**：配置了 `node:upstream` 的节点，不需要任何数据库配置。它从管理节点同步配置快照，为配置客户端提供服务：WebSocket 连接 `/ws`、`GET /api/config/app/{appId}`、`GET /api/v2/applications/{appId}/environments/{env}/published-configurations`，以及 `/health/live`、`/health/ready`、`/health/status`，并转发服务注册请求（见下一条）。管理界面和其他管理接口返回 `404`。
- **服务节点上的服务注册**：注册中心在管理节点上。服务节点与 1.13.4 的每个节点一样提供完整的服务注册接口：`/api/registercenter` 和 `/api/v2/service-instances` 下的所有请求连同应用凭据转发给管理节点；客户端通过 WebSocket 发送的心跳也会转发。v2 服务实例接口的注册、注销、心跳和查询都使用应用的 Basic 认证。例外是服务列表查询：1.x 的 `GET /api/registercenter/services`、`/services/online`、`/services/offline`，以及 v2 的 `GET /api/v2/service-instances`（可带 `?status=healthy` 或 `?status=unhealthy`）。服务节点在内存中保存一份服务列表副本，注册中心一变化就更新，按本节点快照校验应用的 Basic 认证后用它回答查询，内容（v2 还有 `ETag`）与管理节点相同；拿到第一份副本之前也转发。注册中心发生变化时，服务节点先更新副本，再通知连接在本节点上的客户端重新加载服务列表。管理节点不可达期间，服务列表仍从最后一份副本读取；其他请求返回 `503` 和 `Retry-After`，WebSocket 心跳不回复（与管理节点数据库不可用时一致），连接保持，配置读取不受影响。

| 配置项 | 默认值 | 说明 |
| --- | --- | --- |
| `node:upstream` | 空 | 管理节点的 http/https 地址。配置后本节点是服务节点 |
| `node:token` | 空 | 管理节点与服务节点共用的同步令牌。服务节点必须配置；管理节点没有配置时不提供同步接口 |
| `node:id` | 空 | 节点标识，显示在节点列表中。1 到 253 个 ASCII 字母、数字、`.`、`-` 或 `_`，必须以字母或数字开头和结尾，Kubernetes Pod 名、主机名都符合；首尾空白会被忽略，其他取值会导致节点启动失败。为空时首次启动自动生成，并保存在快照目录的 `node-id` 文件中 |
| `node:snapshotMaxStaleSeconds` | `0` | 仅服务节点。快照超过该秒数没有和管理节点确认时，客户端读取和 `GET /health/ready` 返回 `503`；`0` 表示不限制 |

同步过程：

- 管理节点配置了 `node:token` 后提供同步接口 `GET /nodesync/snapshot` 和 WebSocket 通道 `/nodesync/ws`，请求头 `X-AgileConfig-Node-Token` 与令牌不一致时返回 `401`。令牌请使用足够长的随机值；服务节点经过不可信网络访问管理节点时，`node:upstream` 请使用 `https://`（Kestrel 或反向代理提供 HTTPS），因为令牌和快照都通过这条连接传输。
- 服务节点启动时先加载快照目录中的快照，再从管理节点下载最新快照。新快照先写入快照目录再替换内存中的快照，然后通知配置有变化的客户端重新加载。
- 服务节点与管理节点保持一条 WebSocket 通道，管理节点的快照变化后立即通知服务节点同步。通道之外，服务节点每隔 `node:syncIntervalSeconds` 秒核对一次，失败后按退避间隔重试。
- 管理节点不可用时，服务节点继续用最后一次同步的快照提供读取，重启后从快照目录恢复。配置了 `node:snapshotMaxStaleSeconds` 时，超时后停止提供读取，与管理节点重新同步后自动恢复。
- 服务节点拿到第一份快照之前，`GET /health/ready` 和客户端读取返回 `503`。
- 管理界面的节点页面是只读列表，显示管理节点自身和当前通过 `/nodesync/ws` 连接的服务节点：节点标识（管理节点带“管理”标记）、快照版本和在线状态（快照同步情况见首页的节点拓扑）。节点接口（`GET /api/node`、`GET /api/v2/nodes`）还返回连接时间、最后心跳时间、来源地址、客户端数量和最后上报时间。服务节点断开后从列表中消失，节点不能手动添加或删除。
- 每个节点的标识（`node:id` 或自动生成的标识）必须不同。服务节点使用管理节点的标识，或使用另一个仍在连接的服务节点的标识时，管理节点在节点通道上拒绝它：两端都记录错误日志，被拒绝的节点继续同步快照、为客户端提供服务，但不出现在节点列表中，并按退避间隔重试。服务节点进程启动时生成一个实例标识随上报发送，同一进程重连时新连接替换旧连接；占用该标识的连接 90 秒没有任何消息后，其他进程才能使用这个标识，所以崩溃后以同一标识重启的服务节点最多 90 秒后重新出现在列表中。
- 服务节点在连接时、每次同步后、每隔 `node:syncIntervalSeconds` 秒以及至少每 30 秒上报一次快照版本和客户端数量，所以接口返回的数量可能稍有滞后。
- 客户端页面通过节点通道查询服务节点上的客户端，并下发刷新和下线操作；管理节点自身的客户端在进程内处理。目标节点不在线或没有响应时，操作直接返回失败。

#### 管理公网入口与客户端内网端口隔离

默认管理和客户端共用 `5000`。`admin_port`、`client_port` 都不配置（或为空）时，完全保留现有 `urls` 配置（含自定义地址、HTTPS）和单端口行为。

配置任意一项后，启用监听所有网卡的独立 HTTP 端口，另一项未配置时默认为 `5000`；端口必须是 `1`–`65535` 的整数。显式端口优先于 `urls`；两个端口相同时只监听一次，不隔离流量。不能同时配置 `Kestrel:Endpoints` 或 `preferHostingUrls=true`，否则启动报错，避免意外开放其他监听入口。双端口隔离请使用独立 Kestrel（可配合反向代理），不要使用 IIS 进程内托管。

| 管理节点监听端口 | 两个端口不同时可访问的内容 |
| --- | --- |
| `admin_port`（如 `5000`） | `/ui`、静态资源、管理控制器、`/health/status`；Swagger 仍仅在原有 `preview_mode` 开启时提供 |
| `client_port`（如 `5001`） | `/ws`；**全部**客户端控制器（v1/v2 已发布配置读取、服务注册、注销、心跳、发现）；`/nodesync/snapshot`、`/nodesync/registry`、`/nodesync/ws`；`/health/live`、`/health/ready` |

请求发往错误端口时，在认证、数据库可用性检查、WebSocket 升级之前返回 `404`。控制器接口按匹配到的控制器归类，不按整个 URL 前缀分流，例如 `/api/config` 仍是管理接口，`/api/config/app/{appId}` 才是内网客户端接口。判断依据是连接的实际本地端口，伪造 `Host` 或转发端口头不能绕过隔离；原有认证仍然生效。

服务节点**只监听 `client_port`**，即使同时配置 `admin_port` 也不监听管理端口；不提供管理页面、管理接口或 `/nodesync/*` 服务端。现有客户端接口、注册转发和健康接口（包括仅报告状态的 `/health/status`）仍在客户端端口可用。`node:upstream` 要指向管理节点的**内网客户端地址**，使用 `pathBase` 时也要包含该路径。

环境变量示例（请使用从当前源码构建的镜像，或包含本功能的发行版本）：

```shell
# 管理节点
admin_port=5000
client_port=5001
# 服务节点
client_port=5000
node__upstream=http://management.internal:5001/
```

**只有 admin 入口可映射公网**。管理节点的客户端端口和所有服务节点必须通过防火墙、Docker 内网 IP 绑定或 Kubernetes 内部 Service 保持内网访问。公网 HTTPS 反向代理的**全部**流量只能转发到 `admin_port`，不要再按客户端路径转发到内网端口；内网客户端和服务节点使用独立内网入口，并开启 WebSocket 转发。这两个配置项创建 HTTP 监听，HTTPS 请在对应反向代理终止，公网管理连接及经过不可信网络的客户端/同步连接都应使用 HTTPS；端口分离本身不等于防火墙。

Docker 管理容器增加 `-e admin_port=5000 -e client_port=5001`，管理端口可通过 `-p 127.0.0.1:5000:5000` 提供给本机 HTTPS 代理；只有 Docker 网络以外的内网客户端需要时，才将 `5001` **绑定到宿主机内网 IP**。同一 Docker 网络里的服务节点直接使用 `http://admin:5001/`，无需发布这个端口。无需修改 SDK，只需把客户端节点 URL 改为内网客户端端口，不能填写 admin 地址。存活/就绪探针使用客户端端口，管理页面仍在自身来源读取 `/health/status`。

#### 健康检查、状态和指标

| 接口 | 结果 |
| --- | --- |
| `GET /health/live` | 进程运行时总是返回 `200 ok`，不检查数据库和管理节点，用于存活探测 |
| `GET /health/ready` | 快照已加载、且在服务节点上没有超过 `node:snapshotMaxStaleSeconds` 时返回 `200 ok`，否则返回 `503` 和 `Retry-After`，用于就绪探测和负载均衡 |
| `GET /health/status` | 返回 JSON，例如 `{"role":"management","database":"unavailable","snapshotReady":true}`。`role` 为 `management` 或 `service`；`database` 在管理节点上为 `available`、`initializing` 或 `unavailable`，在服务节点上为 `null`。匿名访问，只返回状态，不访问数据库 |

管理界面每 15 秒读取一次 `/health/status`，请求返回 `503` 时也会立即读取。数据库初始化中或不可用时，界面顶部显示提示：不能修改和发布配置，以及客户端是否仍由快照提供读取。管理节点重新连上数据库后提示自动消失：每隔 `node:syncIntervalSeconds` 秒的快照核对（失败后最长 30 秒重试一次）或任意一次成功的管理请求都会恢复状态。

配置了 `otlp:metrics:endpoint` 时，`AgileConfigMeter` 还会导出以下快照指标：

| 指标 | 值 |
| --- | --- |
| `SnapshotInfo` | 总是 `1`，标签 `version` 是本节点正在使用的快照版本（版本是哈希值，所以放在标签里而不是作为数值） |
| `SnapshotGeneratedTime` | 该快照的生成时间，Unix 秒 |
| `SnapshotLastSyncTime` | 最近一次更新快照的结束时间，Unix 秒：服务节点是从管理节点同步，管理节点是从数据库构建 |
| `SnapshotLastSyncSuccess` | 最近一次更新成功为 `1`，失败为 `0` |
| `SnapshotLastSuccessfulSyncTime` | 最近一次成功更新或确认快照的时间，Unix 秒。服务节点重启后仍保留 |

快照切换、同步失败、超过 `node:snapshotMaxStaleSeconds` 及其恢复都会记录日志，快照版本和时间以结构化属性输出。
## 部署服务端
## 初始化数据库
用户只需要手工建一个空库，所有的表在第一次启动的时候都会自动生成。目前支持sqlserver，mysql，sqlite, PostgreSql，Oracle，MongoDB 六种数据库。
provider对照：   
sqlserver = SqlServer   
mysql = MySql   
sqlite = Sqlite   
npgsql = PostgreSql   
oracle = Oracle   
mongodb = mongodb
## 使用服务端
### 运行服务端
最小部署是一个管理节点，使用 docker 运行：
``` shell
sudo docker run \
--name agile_config \
-e TZ=Asia/Shanghai \
-e db__provider=sqlite \
-e db__conn="Data Source=/app/db/agile_config.db" \
-p 5000:5000 \
-v /your_host_dir/db:/app/db \
-v /your_host_dir/snapshot:/app/data/snapshot \
-d kklldog/agile_config:latest
```
通过docker建立一个agile_config实例（管理节点），其中有2个环境变量需要配置:    
1. db__provider 配置程序的数据库类型。目前程序支持：sqlserver，mysql，sqlite, PostgreSql，Oracle，MongoDB 六种数据库。
2. db__conn 配置数据库连接串    

快照目录挂载到宿主机后，节点在数据库不可用时重启也能继续为客户端提供配置。快照目录以明文保存配置，请按数据库文件同等级别保护。

需要横向扩展，或者希望管理节点下线时客户端仍能读取配置，可以增加服务节点。服务节点不需要数据库配置，只需要管理节点地址和同步令牌，管理节点也要配置同一个 `node__token`；服务节点会把服务注册转发给管理节点：
``` shell
sudo docker run \
--name agile_config_node1 \
-e TZ=Asia/Shanghai \
-e node__upstream=http://<管理节点地址>:5000 \
-e node__token=<与管理节点相同的长随机令牌> \
-p 5001:5000 \
-v /your_host_dir/node1-snapshot:/app/data/snapshot \
-d kklldog/agile_config:latest
```
客户端的节点地址配置中填写所有节点。
   
> 💥注意：如果通过IIS或者别的方式部署，请自行从主页上的[releases](https://github.com/dotnetcore/AgileConfig/releases)页面下载最新的部署包。如果自己使用源码编译，请先编译react-ui-antd项目把dist内的产物复制到apisite项目的wwwroot/ui目录下。调试的时候需要复制到bin目录下。

完整的部署示例：

- [docker-compose.yml](docker-compose.yml)：一个使用 MySQL 的双端口管理节点和两个服务节点，快照目录挂载数据卷。管理节点客户端端口只在 Docker 网络内可达，体验用宿主机端口均仅绑定回环地址。运行 `docker compose up -d`，控制台地址 http://localhost:15000/ui（admin / 123456）；本机 SDK 使用 15001/15002，不能使用 15000。正式部署前请修改密码和节点 token，只有 admin 入口可映射公网。
- [deploy/k8s](deploy/k8s/README.md)：Kubernetes 示例。节点令牌放在 Secret 中，存活和就绪探针分别指向 `/health/live` 和 `/health/ready`，管理节点的快照目录使用 PVC，并说明服务节点使用 `emptyDir` 或持久卷的取舍。
### 连接启用 TLS 的 MongoDB（私有 CA / 自签证书）
已移至 wiki：[连接启用 TLS 的 MongoDB（私有 CA）](https://github.com/dotnetcore/AgileConfig/wiki/MongoDB-TLS-with-private-CA)。

### 初始化管理员密码
第一次运行程序需要初始化超级管理员密码，超管用户名固定为 admin    
![](https://static.xbaby.xyz/%E5%BE%AE%E4%BF%A1%E6%88%AA%E5%9B%BE_20220821020958.png)
### 首页与主题
首页展示应用、配置、节点和客户端的统计，节点拓扑与当前快照，以及“最近发布”和“最近访问”。“最近发布”跨应用、跨环境列出最近的发布记录（应用、环境、版本、发布说明、操作人、时间），数据来自 `GET /config/recentPublishes?top=10`（`top` 取 1–50），只包含当前用户有权查看的应用。“最近访问”保存在浏览器本地。  
右上角可以切换主题：浅色、暗色或跟随系统。选择保存在浏览器本地，默认跟随系统。
### 节点
AgileConfig的管理界面总是由管理节点提供，不需要再通过 adminConsole 开启。节点页面只读，列出管理节点自身和已连接的服务节点，不需要手动添加节点。服务节点通过 `node:upstream` 自动连接管理节点并出现在列表中，见[管理节点与服务节点](#管理节点与服务节点)。
    
![](https://static.xbaby.xyz/QQ%E6%88%AA%E5%9B%BE20220821021055.png)
### 应用
AgileConfig支持多应用程序接入。需要为每个应用程序配置名称、ID、秘钥等信息。    
每个应用可以设置是否可以被继承，可以被继承的应用类似apollo的公共 namespace 的概念。公共的配置可以提取到可继承应用中，其它应用只要继承它就可以获得所有配置。   
如果子应用跟被继承应用之间的配置键发生重复，子应用的配置会覆盖被继承的应用的配置。子应用可以继承多个应用，如果多个应用之间发生重复键，按照继承的顺序，后继承的应用的配置覆盖前面的应用。
应用页默认以卡片展示（名称、应用 ID、公共/私有、应用组、关联的公共应用、启用开关），右上角可切换为列表视图，选择保存在浏览器中；勾选“分组聚合”后卡片按应用组分段显示。
    
![](https://static.xbaby.xyz/QQ%E6%88%AA%E5%9B%BE20220821021222.png)
![](https://static.xbaby.xyz/QQ%E6%88%AA%E5%9B%BE20220821023033.png)
### 配置项
配置完应用信息后可以为每个应用配置配置项。配置项支持分组。新添加的配置并不会被客户端感知到，需要手工点击“发布”才会推送给客户端。已上线的配置如果发生修改、删除、回滚操作，会实时推送给客户端。版本历史记录了配置的历史信息，可以回滚至任意版本。
    
![](https://static.xbaby.xyz/QQ%E6%88%AA%E5%9B%BE20220821021255.png)   
![](https://static.xbaby.xyz/QQ%E6%88%AA%E5%9B%BE20220821022636.png)   
![](https://static.xbaby.xyz/QQ%E6%88%AA%E5%9B%BE20220821022649.png)
### 客户端
控制台可以查看已连接的客户端。
    
![](https://static.xbaby.xyz/QQ%E6%88%AA%E5%9B%BE20220821021353.png)

## 使用客户端
客户端[AgileConfig_Client](https://github.com/kklldog/AgileConfig_Client)是使用.net core standard2.0编写的一个类库，已发布到nuget，方便用户集成。
### 使用nuget安装客户端类库
```
Install-Package AgileConfig.Client
```
### 初始化客户端
## 以 asp.net core 项目为例  
在appsettings.json文件配置agileconfig的配置信息。
``` json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft": "Warning",
      "Microsoft.Hosting.Lifetime": "Information"
    }
  },
  "AllowedHosts": "*",

  //agile_config
  "AgileConfig": {
    "appId": "app",
    "secret": "xxx",
    "nodes": "http://localhost:5000,http://localhost:5001"//多个节点使用逗号分隔,
    "name": "client_name",
    "tag": "tag1",
    "env": "DEV"
  }
}

```
在 Main 里面启用 AgileConfig
``` c#
     public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .UseAgileConfig()
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>();
                });
```

> 💥注意：如果你的程序是Framework的程序请使用[AgileConfig.Client4FR](https://github.com/kklldog/AgileConfig.Client4FR)这个专门为Framework打造的client。使用当前版本有可能死锁造成cpu100% 的风险。

> 💥注意：如果节点使用nginx反代的话，需要对nginx进行配置，使其支持websocket协议，不然客户端跟节点的长连接没法建立。

## 读取配置
AgileConfig支持asp.net core 标准的IConfiguration，跟IOptions模式读取配置。
``` c#
public class HomeController : Controller
{
    private readonly IConfiguration _IConfiguration;
    private readonly IOptions<DbConfigOptions> _dbOptions;

    public HomeController(IConfiguration configuration, IOptions<DbConfigOptions> dbOptions)
    {
        _IConfiguration = configuration;
        _dbOptions = dbOptions;
    }

}
```

也可以通过IConfigClient来获取这个实例

``` c#
public class HomeController : Controller
{
    private readonly IConfigClient _configClient

    public HomeController(IConfigClient configClient)
    {
        _configClient = configClient;
    }

    public IActionResult ByIConfigClient()
    {
        var userId = _configClient["userId"];
        var dbConn = _configClient["db:connection"];

        foreach (var item in _configClient.Data)
        {
            Console.WriteLine($"{item.Key} = {item.Value}");
        }

        ViewBag.userId = userId;
        ViewBag.dbConn = dbConn;

        return View();
    }
}
```
还可以直接使用一个静态实例来读取配置，这样就不用先注入了
``` C#
var userid = ConfigClient.Instance["userid"]
```

## 联系我
有什么问题可以mail我：minj.zhou@gmail.com   
也可以加qq群：1022985150
## 如果觉得这个项目对你有帮助可以给作者早餐加个蛋🍳🍳🍳
 <img src="https://static.xbaby.xyz/alipay_qr.jpg|w30" width="300">
     
 <img src="https://static.xbaby.xyz/wechatpay_qr.jpg|w30" width="300">


        
### 感谢💖💖💖
UnitySir ￥100 , 大鹏￥66.66 , 瘦草￥6.66 + 88 , ziana￥10.0 , Nullable￥9.99 , *三 ￥6.66 , HHM ￥6.66 , 微笑刺客 ￥6.66 , 飞鸟与鱼 ￥38.88, *航 ￥9.9, *啦 ￥6.66, *海 ￥6.66, Dyx 邓杨喜 ￥30 ...
    
还有很多同学的赞助，我就不一一列举了。当然你也可以自己修改这个文件 PR 给我。
