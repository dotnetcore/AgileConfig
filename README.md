<p align="center">
    <img height="130" src="https://static.xbaby.xyz/blog/ac.png" style="height: 130px">
</p>
    
<h1 align="center">AgileConfig</h1>

> [!TIP]
> **For AI Agent Read — [Start with AGENTS.md](AGENTS.md)**
>
> AI coding agents: read this guide first for the project overview, architecture, installation, build/test commands, and code map.

> [!IMPORTANT]
> 🎉 **AgileConfig 2.0.0 is now stable!** Docker image tag: **`v-2.0.0`**
>
> ```shell
> docker pull kklldog/agile_config:v-2.0.0
> # mirror in China
> docker pull registry.cn-shanghai.aliyuncs.com/kklldog/agile_config:v-2.0.0
> ```
>

> [!WARNING]
> **Before upgrading to 2.0, take a full database backup and verify that you can restore it.**
>
> Single-node 1.13.x deployments may be able to reuse the existing database. Multi-node deployments do not support in-place rolling upgrades. If you stay on 1.x, pin your current image version instead of using `latest`. See [2.0.0 breaking changes](#200-breaking-changes) and the [release notes](https://github.com/dotnetcore/AgileConfig/releases/tag/v-2.0.0).



[![Member project of .NET Core Community](https://img.shields.io/badge/member%20project%20of-NCC-9e20c9.svg)](https://github.com/dotnetcore)
![GitHub stars](https://img.shields.io/github/stars/dotnetcore/AgileConfig)
![Nuget](https://img.shields.io/nuget/v/agileconfig.client?label=agileconfig.client)
![Nuget](https://img.shields.io/nuget/dt/agileconfig.client?label=client%20download)
![Docker image](https://img.shields.io/docker/v/kklldog/agile_config?label=docker%20image)
![GitHub license](https://img.shields.io/github/license/dotnetcore/AgileConfig)
![build workflow](https://github.com/dotnetcore/AgileConfig/actions/workflows/master-ci.yml/badge.svg)
[![codecov](https://codecov.io/gh/dotnetcore/AgileConfig/graph/badge.svg)](https://codecov.io/gh/dotnetcore/AgileConfig)
[![package workflow](https://github.com/dotnetcore/AgileConfig/actions/workflows/release-xxx.yml/badge.svg)](https://github.com/dotnetcore/AgileConfig/actions/workflows/release-xxx.yml)
![Commit Date](https://img.shields.io/github/last-commit/dotnetcore/AgileConfig/master.svg?logo=github&logoColor=green&label=commit)
    


# [English](https://github.com/dotnetcore/AgileConfig/blob/master/README_EN.md) | [中文看这里](https://github.com/dotnetcore/AgileConfig/blob/master/README_CN.md)

This is a lightweight configuration center based on .net core . It is easy to deploy , easy to learn , easy to use .

CN Atomgit Mirror site: [AgileConfig](https://atomgit.com/dotnetcore/AgileConfig)

## 😍Features
1. easy to deploy (docker or IIS)
2. support distributed deploy
3. multiple environments support
4. configuration changes takes effect in real time
5. support IConfiguration , IOptions patten to read configurations
6. restful api
7. version management and easy to rollback
8. client fault tolerance
9. support OIDC/SSO
10. support OpenTelemetry
11. also can be use as a simple service register center
12. role base user permission control
    
🔆🔆🔆Demo Project ：[AgileConfig Server Demo](http://agileconfig_server.xbaby.xyz)   name.pwd= admin/123456🔆🔆🔆   

Community Resource：   
.NET Client：[AgileConfig_Client](https://github.com/kklldog/AgileConfig_Client)   
JAVA Client：[AgileConfig_JClient](https://github.com/kklldog/agileconfig-jclient)   
GO Client：[agileconfig_client_go](https://github.com/kklldog/agileconfig_client_go)  
Python Client：[agileconfig_client_python](https://github.com/kklldog/agileconfig_client_python)  
GO Client：[go-agile-config](https://github.com/animacaeli/go-agile-config)  
Python Client：[py-agile-config](https://github.com/animacaeli/py-agile-config)   
Nodejs Client: [node-agile-client](https://github.com/LetTTGACO/node-agile-client)  
Rust Client: [agile-config-client](https://crates.io/crates/agile-config-client)  
Blazor UI：[AgileConfigBlazorUI](https://github.com/EzrealJ/AgileConfigBlazorUI)    

samples ：    
[AgileConfigMVCSample](https://github.com/kklldog/AgileConfig_Client/tree/master/AgileConfigMVCSample)   
[AgileConfig WPFSample](https://github.com/kklldog/AgileConfig_Client/tree/master/AgileConfigWPFSample)    
[AgileConfig ConsoleSample](https://github.com/kklldog/AgileConfig_Client/tree/master/AgileConfigConsoleSample)    

Q&A:   
https://github.com/dotnetcore/AgileConfig/wiki
 
API:   
[restful api](https://github.com/dotnetcore/AgileConfig/wiki/Restful-API)
## Release notes
[GitHub Releases](https://github.com/dotnetcore/AgileConfig/releases)

### 2.0.0 breaking changes

> [!WARNING]
> **Stop all 1.x nodes, take full backups of the main database and any separate environment databases, and verify that you can restore them.**
> Version 2.0 updates built-in role permissions at startup. Test the upgrade on a restored copy first. To roll back, stop 2.0, restore the pre-upgrade backups, then restart the previous version.

- **Single-node 1.13.x**: You can try reusing the existing database. Keep your database settings, remove `adminConsole` and `cluster`, and leave `node:upstream` unset. Only the 1.13.4 to 2.0.0 upgrade on SQLite has been verified without a schema migration script. Test other versions and database providers in a non-production environment first.
- **Multi-node 1.13.x**: Rolling upgrades are not supported with the old topology. Redeploy with one management node connected to the database and service nodes without direct database access.
- **Earlier 1.x versions**: We recommend a fresh installation of 2.0.0.

| Removed in 2.0.0 | Replaced by |
| --- | --- |
| Several nodes connected to the same database (`adminConsole=false` nodes) | One management node with the database, plus service nodes without a database (`node:upstream`) |
| The `adminConsole` and `cluster` settings, and nodes registering their own address at startup | The role is decided by `node:upstream`; the admin console is always on the management node |
| Adding and removing nodes by hand: console, `POST`/`DELETE /api/node`, `POST`/`DELETE /api/v2/nodes`, the node add/delete permissions | A read-only list of the management node and connected service nodes. Version 2.0 no longer uses `agc_server_node`. You do not need to drop this table when reusing a database |
| The `/RemoteOP/*` endpoints and the HTTP calls between nodes | The authenticated node channel `/nodesync/ws` |
| Reading configuration from the database for clients, with short-lived caches | The configuration snapshot |
| The service registry on every node | The service registry on the management node; service nodes answer service-list reads (1.x and v2) from an in-memory copy and forward the other registry requests to it |
| Anonymous access to the 1.x registry API `/api/registercenter` (register, unregister, heartbeat, service lists) | HTTP Basic authentication with the appId and secret of an application, like the configuration read; failures get `403`. Requires an `AgileConfig.Client` version that sends these credentials |
| The v2 service instance API (`/api/v2/service-instances`) of 1.13.4: anonymous register and heartbeat, administrator unregister and queries, its own field names | The client API matching the 1.x registry API: register, unregister, heartbeat, and query endpoints all use HTTP Basic authentication with the appId and secret of an application (failures get `403`), and instances use the 1.x field names (`serviceId`, `serviceName`, `ip`, `metaData`, `heartBeatMode`, `checkUrl`, numeric `status`, ...) plus `id`; `serviceId` and `serviceName` are required. See `docs/api-v2.md` |

Configuration clients and their protocol are unchanged, and old clients can still read configuration; but old clients call the 1.x registry API without credentials and are rejected.

## architecture
```mermaid
flowchart TB
    Admin["Browser / REST API<br/>admin console, management API"]
    DB[("Database<br/>SQL Server · MySQL · SQLite<br/>PostgreSQL · Oracle · MongoDB")]
    M["Management node<br/>(no node:upstream)<br/>admin console · management API<br/>service registry · config snapshot"]
    S1["Service node<br/>(node:upstream + node:token)<br/>config snapshot · registry copy"]
    S2["Service node<br/>(node:upstream + node:token)<br/>config snapshot · registry copy"]
    C1["App + AgileConfig.Client"]
    C2["App + AgileConfig.Client"]
    C3["App + AgileConfig.Client"]

    Admin --> M
    M <--> DB
    M == "snapshot sync<br/>/nodesync/ws · /nodesync/snapshot" ==> S1
    M == "snapshot sync" ==> S2
    S1 -. "forward registry requests" .-> M
    S2 -. "forward registry requests" .-> M
    C1 -- "WebSocket /ws · REST" --> M
    C2 -- "WebSocket /ws · REST" --> S1
    C3 -- "WebSocket /ws · REST" --> S2
```
### client
A .net client to read configurations from server node .

### node
Node is just a .net core app . Client connect to the node in real time over websocket . There are two roles:

| Role | How | Database | Serves |
| --- | --- | --- | --- |
| Management node | no `node:upstream` | yes, the only node that uses it | admin console, management API, service registry, configuration clients |
| Service node | `node:upstream` and `node:token` | no | configuration clients, from a snapshot synced from the management node; service registry, from a copy of the service list and by forwarding to the management node |

| Setting | Nodes | Default | Description |
| --- | --- | --- | --- |
| `node:upstream` | service | empty | http/https address of the management node; makes the node a service node |
| `node:token` | both | empty | Token shared by the management node and its service nodes. Without it the management node does not expose the sync endpoints |
| `node:id` | both | empty | Node id: 1 to 253 ASCII letters, digits, `.`, `-` or `_`, starting and ending with a letter or digit (a Kubernetes pod name fits). Must differ between nodes. Empty: generated on first start and kept in the `node-id` file of the snapshot directory |
| `node:snapshotDir` | both | `data/snapshot` | Snapshot directory (`/app/data/snapshot` in Docker), also holds the generated `node-id` file |
| `node:syncIntervalSeconds` | both | `30` | Snapshot check interval: against the database, or against the management node |
| `node:snapshotMaxStaleSeconds` | service | `0` (no limit) | How long a service node may serve a snapshot it could not confirm with the management node |

- Every node serves clients from its configuration snapshot, in memory and in `node:snapshotDir`. When the database is unavailable, clients keep reading the last published configuration but nothing can be published, and the admin console shows a read-only banner. When the management node is unavailable, service nodes keep serving, also after their own restart.
- The snapshot directory holds published configuration and application secrets **in plain text**. Protect it like the database files, and mount it on a persistent volume in containers.
- `GET /health/live` reports that the process runs, `GET /health/ready` that a usable snapshot is loaded, `GET /health/status` the role and database state.
- The service registry runs on the management node. Service nodes serve the same registry API as every node of 1.13.4: they answer service-list reads (1.x and v2) from an in-memory copy kept in sync with the management node, which keeps answering while it cannot be reached, and forward the other requests to it, answering `503` while it cannot be reached.

Details: [English guide](README_EN.md#management-node-and-service-nodes), [behavior during outages](README_EN.md#behavior-during-outages), [health checks, status and metrics](README_EN.md#health-checks-status-and-metrics), [Chinese guide](README_CN.md#管理节点与服务节点).
### database
AgileConfig support most popular databases.    

Database outage handling and recovery settings are documented in the [English guide](README_EN.md#database-outage-recovery) and [Chinese guide](README_CN.md#数据库故障与恢复).
dbprovider :   
sqlserver = SqlServer   
mysql = MySql   
sqlite = Sqlite   
npgsql = PostgreSql   
oracle = Oracle  
mongodb = Mongodb

## ✅️How to use ? 
🎥[See video](https://www.bilibili.com/video/BV1FwqeYcEy9/?vd_source=767c7a8e20240041358ff961ab0cb9e5)
### run node on docker
The smallest deployment is a single management node:
``` shell
sudo docker run \
--name agile_config \
-e TZ=Asia/Shanghai \
-e db__provider=sqlite \
-e db__conn="Data Source=/app/db/agile_config.db" \
-p 5000:5000 \
-v /etc/localtime:/etc/localtime \
-v /your_host_dir/db:/app/db \
-v /your_host_dir/snapshot:/app/data/snapshot \
-d kklldog/agile_config:latest
```

After the docker instance has successfully started you can visit http://localhost:5000 . 

To scale out, add service nodes with `node__upstream` and the same `node__token` as the management node:
``` shell
sudo docker run \
--name agile_config_node1 \
-e TZ=Asia/Shanghai \
-e node__upstream=http://<management-node-host>:5000 \
-e node__token=<the same long random token> \
-p 5001:5000 \
-v /your_host_dir/node1-snapshot:/app/data/snapshot \
-d kklldog/agile_config:latest
```

Complete samples: [docker-compose.yml](docker-compose.yml) (a management node with MySQL and two service nodes) and [Kubernetes manifests](deploy/k8s/README.md).

#### Connect to MongoDB with a private CA (self-signed certificate)

Moved to the wiki: [Connect to MongoDB with a private CA](https://github.com/dotnetcore/AgileConfig/wiki/MongoDB-TLS-with-private-CA).

## use client
install client lib from nuget：
```
Install-Package AgileConfig.Client
```
add a section in appsettings.json of you application：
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
    "nodes": "http://localhost:5000,http://localhost:5001",
    "name": "client_name",
    "tag": "tag1",
    "env": "dev"
  }
}

```
in Main function add agileconfig client services:
``` c#
   public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .UseAgileConfig()
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>();
                });
```

## read configuration
You can still use `IConfiguration` or `IOption` patten to get the specific configuration value.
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

Or you can use `IConfigClient` interface to get the specific configuration value.

``` c#
public class HomeController : Controller
{
    private readonly IConfigClient _configClient

    public HomeController(IConfigClient configClient)
    {
        _configClient = configClient;
    }

    /// <summary>
    /// By IConfigClient
    /// </summary>
    /// <returns></returns>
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
Or you can use a signleton instance without any injection.
``` c#
var userid = ConfigClient.Instance["userid"]
```

## donate
If this project is helpful to you, please scan the QR code below for a cup of coffee.    
 ![](https://static.xbaby.xyz/alipay_qr.jpg|w30)
     
![](https://static.xbaby.xyz/wechatpay_qr.jpg|w30)
   
## thanks 💖💖💖    
大鹏￥66.66 , 瘦草￥6.66 + 88 , ziana￥10.0 , Nullable￥9.99 , *三 ￥6.66 , HHM ￥6.66 , *。 ￥6.66 , 微笑刺客 ￥6.66 ,飞鸟与鱼 ￥38.88,  *航 ￥9.9, *啦 ￥6.66, *海 ￥6.66, Dyx 邓杨喜 ￥30 And more ...
## contact me
mail：minj.zhou@gmail.com   
🐧 group：1022985150

