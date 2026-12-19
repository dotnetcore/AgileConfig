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
[![package workflow](https://github.com/dotnetcore/AgileConfig/actions/workflows/release-xxx.yml/badge.svg)](https://github.com/dotnetcore/AgileConfig/actions/workflows/release-xxx.yml)
![GitHub stars](https://img.shields.io/github/stars/dotnetcore/AgileConfig)
![Commit Date](https://img.shields.io/github/last-commit/kklldog/AgileConfig/master.svg?logo=github&logoColor=green&label=commit)
![Nuget](https://img.shields.io/nuget/v/agileconfig.client?label=agileconfig.client)
![Nuget](https://img.shields.io/nuget/dt/agileconfig.client?label=client%20download)
![Docker image](https://img.shields.io/docker/v/kklldog/agile_config?label=docker%20image)
![GitHub license](https://img.shields.io/github/license/kklldog/AgileConfig)
![build workflow](https://github.com/dotnetcore/AgileConfig/actions/workflows/master-ci.yml/badge.svg)
    


# [English](https://github.com/kklldog/AgileConfig/blob/master/README_EN.md) | [中文看这里](https://github.com/kklldog/AgileConfig/blob/master/README_CN.md)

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
    
🔆🔆🔆Demo Project ：[AgileConfig Server Demo](http://agileconfig_server.xbaby.xyz)   name.pwd= admin/123456🔆🔆🔆   

Community Resource：   
.NET Client：[AgileConfig_Client](https://github.com/kklldog/AgileConfig_Client)   
JAVA Client：[AgileConfig_JClient](https://github.com/kklldog/agileconfig-jclient)   
GO Client：[AgileConfig_GoClient](https://github.com/kklldog/agileconfig_client_go)  
Python Client：[AgileConfig_GoClient](https://github.com/kklldog/agileconfig_client_python)  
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
https://github.com/kklldog/AgileConfig/wiki
 
API:   
[restful api](https://github.com/kklldog/AgileConfig/wiki/Restful-API)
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
| Reading configuration from the database for clients, with short-lived caches | The configuration snapshot (see below) |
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
Node is just a .net core app . Client connect to the node in real time over websocket . A node without `node:upstream` is the management node: it uses the database and hosts the admin console, the management API and the service registry. A node with `node:upstream` is a service node: it needs no database, serves configuration clients from a snapshot synced from the management node and forwards service registry requests to the management node. See [Management node and service nodes](#management-node-and-service-nodes).
### database
AgileConfig support most popular databases.    

#### Database outage recovery

Database initialization retries with exponential backoff (2 to 30 seconds). Until initialization succeeds, management and service registry endpoints return HTTP `503` with `Retry-After`; the node does not invent environment settings or bypass authentication. Configuration clients are not held back by this, see the configuration snapshot below. `GET /health/live` is database-independent and suitable for container liveness checks; HTTP `200` does not imply configuration availability. Registry monitoring is a hosted background service: failed rounds are retried, and shutdown cancels HTTP checks and waits for outstanding work.

Repository calls share a circuit per database connection, including environments using that same connection. After 3 consecutive connectivity failures, the circuit rejects calls for 10 seconds, then admits one recovery probe. Syntax/constraint errors and request cancellation do not trip it. Database writes are never automatically retried.

Configure `databaseResilience:failureThreshold` (default `3`), `databaseResilience:breakSeconds` (default `10`), and `serviceHealthCheckRecoveryGraceSeconds` (default `60`); all must be positive. For Docker, replace `:` with `__`. During the startup/recovery grace period, heartbeat expiry cannot mark services unhealthy or remove them; active HTTP health checks still run. Allow enough time for clients to reconnect and send heartbeats.

In-flight database calls remain subject to provider connection/command timeouts. Use database HA as well: nothing can be published while the database is down.

#### Configuration snapshot

A node keeps the published configuration, the enabled applications and their secrets as one snapshot, in memory and in a local directory. Reading configuration, authenticating clients and checking versions use only the snapshot and never the database, so clients keep receiving the last published configuration while the database is unavailable. A node restarted during an outage serves the same data as long as its snapshot directory is still there.

- After a release, a rollback or an application change the node updates the snapshot at once and tells the affected clients to reload. It also compares the snapshot with the database every `node:syncIntervalSeconds` seconds (default `30`, must be positive).
- While the database is unavailable, management and service registry endpoints return HTTP `503`.
- `GET /health/ready` returns HTTP `200` once a snapshot is loaded and is suitable for readiness checks.
- `node:snapshotDir` (default `data/snapshot`, relative to the working directory) holds published configuration and application secrets in plain text. Protect it like the database file. In containers, mount it on a persistent volume; otherwise a recreated container cannot serve clients until the database is reachable.
- The directory keeps the current snapshot and the one before it. Snapshot files are named `snapshot-<generated at>-<version>`, where the time is when the management node generated the snapshot, in UTC as `yyyyMMddHHmmss`, and the version is the hash of the snapshot content. The `CURRENT` file names the snapshot in use.

#### Management node and service nodes

- **Management node**: a node without `node:upstream`. It uses the database and hosts the admin console, the management API and the service registry, and it also serves configuration clients. The admin console is always enabled: the `adminConsole` setting is removed, and so are the `cluster` setting and the self-registration of nodes at startup.
- **Service node**: a node with `node:upstream`. It needs no database settings. It syncs the configuration snapshot from the management node and serves configuration clients: the WebSocket connection `/ws`, `GET /api/config/app/{appId}`, `GET /api/v2/applications/{appId}/environments/{env}/published-configurations`, `/health/live`, `/health/ready` and `/health/status`; it also forwards service registry requests (see below). The admin console and the other management endpoints return `404`.
- **Service registry on a service node**: the registry runs on the management node. As every node of 1.13.4 did, a service node serves the whole registry API: it forwards every request under `/api/registercenter` and `/api/v2/service-instances` to the management node with application credentials, and it forwards the heartbeats that clients send over the WebSocket connection. All v2 service instance operations (register, unregister, heartbeat and queries) use application Basic authentication. The service-list reads are the exception: the 1.x reads (`GET /api/registercenter/services`, `/services/online` and `/services/offline`) and the v2 list (`GET /api/v2/service-instances`, optionally `?status=healthy` or `?status=unhealthy`). The service node keeps an in-memory copy of the service list, updated as soon as the registry changes, and answers them from it with the same content (and, for v2, the same `ETag`) as the management node, after checking the application's Basic credentials against its snapshot; until the first copy arrives they are forwarded too. When the registry changes, the clients connected to service nodes are told to reload their service list once the copy is updated. While the management node cannot be reached, the service list is still read from the last copy; other requests get `503` with `Retry-After` and WebSocket heartbeats are not answered, as on the management node while its database is unavailable; the connection stays open and configuration keeps being served.

| Setting | Default | Description |
| --- | --- | --- |
| `node:upstream` | empty | http/https address of the management node. When set, this node is a service node |
| `node:token` | empty | Sync token shared by the management node and its service nodes. Required on a service node; without it the management node does not expose the sync endpoints |
| `node:id` | empty | Node id, shown in the node list. 1 to 253 ASCII letters, digits, `.`, `-` or `_`, starting and ending with a letter or digit, so a Kubernetes pod name or a host name fits; surrounding whitespace is ignored and any other value stops the node from starting. Empty: an id is generated on first start and kept in the `node-id` file of the snapshot directory |
| `node:snapshotDir` | `data/snapshot` | Snapshot directory, relative to the working directory (`/app/data/snapshot` in the Docker image). Also holds the generated `node-id` file |
| `node:syncIntervalSeconds` | `30` | Snapshot check interval in seconds: against the database on the management node, against the management node on a service node. Must be positive |
| `node:snapshotMaxStaleSeconds` | `0` | Service node only. When the snapshot was not confirmed with the management node for longer than this, client reads and `GET /health/ready` return `503`. `0` means no limit |

How a service node syncs:

- With `node:token` set, the management node exposes `GET /nodesync/snapshot` and the WebSocket channel `/nodesync/ws`. A request whose `X-AgileConfig-Node-Token` header does not match the token gets `401`. Use a long random token, and use `https://` for `node:upstream` (HTTPS in Kestrel or a reverse proxy) whenever service nodes reach the management node over an untrusted network: the token and the snapshot travel over this connection.
- On startup a service node loads the snapshot from its snapshot directory, then downloads the latest snapshot from the management node. A new snapshot is written to the snapshot directory before it replaces the one in memory; clients whose configuration changed are then told to reload.
- The service node keeps a WebSocket channel to the management node, which tells it to sync as soon as its snapshot changes. Independently of the channel the service node checks every `node:syncIntervalSeconds` seconds and retries failures with backoff.
- While the management node is unavailable, a service node keeps serving the last synced snapshot, also after a restart. With `node:snapshotMaxStaleSeconds` set it stops serving once that time has passed, and resumes after it has synced with the management node again.
- Until a service node has its first snapshot, `GET /health/ready` and client reads return `503`.
- The node page of the admin console is a read-only list of the management node and the service nodes currently connected over `/nodesync/ws`: node id (the management node carries a "Management" tag), snapshot version and online status (the snapshot sync state is shown by the node topology on the home page). The node APIs (`GET /api/node`, `GET /api/v2/nodes`) also return the connection time, the last heartbeat time, the source address, the client count and the last report time. A service node disappears from the list when it disconnects; nodes cannot be added or removed by hand.
- Every node needs its own id (`node:id`, or the generated one). The management node refuses a service node on the node channel when it uses the management node's id, or an id held by another service node that is still connected. Both nodes log an error; the refused node keeps syncing the snapshot and serving its clients, but is not listed, and retries with backoff. Each service node process sends an instance id generated at startup, so a reconnect of the same process replaces its earlier connection. Another process gets an id once the connection holding it has been silent for 90 seconds, so a service node that crashed and restarted under the same id is listed again within that time.
- A service node reports its snapshot version and client count when it connects, after each sync, every `node:syncIntervalSeconds` seconds and at least every 30 seconds, so counts in the API may lag slightly.
- The clients page lists the clients of service nodes and sends reload and offline actions to them over the node channel; clients of the management node are handled in process. If the target node is not connected or does not answer, the action fails at once.

#### Separate public administration and private client traffic

By default both use port `5000`. Leave `admin_port` and `client_port` empty to keep the existing `urls` configuration (including custom addresses/HTTPS) and single-port behavior unchanged.

Set either option to enable explicit HTTP listeners on all interfaces; the omitted port defaults to `5000`. Values must be integers from `1` to `65535`. Explicit ports override `urls`; equal ports share one listener without traffic isolation. They cannot be combined with `Kestrel:Endpoints` or `preferHostingUrls=true` (startup fails rather than opening unintended listeners). For two-port isolation use standalone Kestrel, optionally behind a reverse proxy, not IIS in-process hosting.

| Management node listener | Available routes when ports differ |
| --- | --- |
| `admin_port` (e.g. `5000`) | `/ui`, static assets, management controllers, `/health/status`, Swagger only when `preview_mode` already enables it |
| `client_port` (e.g. `5001`) | `/ws`; **all** client controllers (v1/v2 published configuration, service registration, unregistration, heartbeat and discovery); `/nodesync/snapshot`, `/nodesync/registry`, `/nodesync/ws`; `/health/live`, `/health/ready` |

Requests on the wrong listener return `404`, before authentication, database checks or WebSocket upgrades. Controller endpoints are classified by the matched controller, not by broad URL prefixes: for example, `/api/config` stays administrative while `/api/config/app/{appId}` is private. Isolation uses the connection's actual local port, never `Host` or forwarded-port headers. Existing authentication is still required.

A service node opens **only** `client_port`, even if `admin_port` is also set. It never hosts the console, management APIs or `/nodesync/*`. Its existing client APIs, registry forwarding and health endpoints (including its status-only `/health/status`) remain available on its client listener. Set `node:upstream` to the management node's **private client address**, including `pathBase` if used.

Example environment variables (use an image built from source or a release containing this feature):

```shell
# Management node
admin_port=5000
client_port=5001
# Service node
client_port=5000
node__upstream=http://management.internal:5001/
```

Only the **admin** entry point may be mapped to the public network. Keep the management node's client listener and every service node private using firewall rules, private Docker bindings or internal Kubernetes Services. A public HTTPS reverse proxy must forward **all** its traffic only to `admin_port`; do not route client paths to the private listener on that public proxy. Private clients and service nodes use a separate internal entry point, with WebSocket forwarding enabled. Terminate HTTPS at the appropriate proxy when using these HTTP port options; protect both the public administration connection and any untrusted client/sync connection. Port separation alone is not a firewall.

For Docker, add `-e admin_port=5000 -e client_port=5001` to the management container, map its admin port to a local HTTPS proxy (e.g. `-p 127.0.0.1:5000:5000`), and publish `5001` **only on a private host IP** if clients outside the Docker network need it. Service containers on the same Docker network can use `http://admin:5001/` without publishing that port. SDK changes are unnecessary: configure their node URLs with the private client ports, never the admin URLs. Point liveness/readiness probes to client ports; the admin UI continues reading `/health/status` from its own origin.

#### Behavior during outages

| Unavailable | Configuration clients | Admin console and management API | Service registry |
| --- | --- | --- | --- |
| Database | Every node keeps serving its snapshot, also after a restart as long as the snapshot directory is kept | `503`; nothing can be published; the console shows a read-only banner | `503`; service nodes still answer service-list reads from their copy |
| Management node | Service nodes keep serving their last snapshot, also after their own restart as long as the snapshot directory is kept. With `node:snapshotMaxStaleSeconds` set they stop (`503`) once that time has passed | Unavailable | Unavailable; service nodes answer service-list reads from their copy and other forwarded requests with `503` |
| A service node | Clients reconnect to another node from their node list | Not affected | Not affected |

The management node and its database remain the single point for writes, not for reads. Changes published while a service node cannot reach the management node, including changed application secrets and disabled applications, take effect on that node only after it syncs again; `node:snapshotMaxStaleSeconds` limits how long it may serve an older snapshot.

#### Health checks, status and metrics

| Endpoint | Result |
| --- | --- |
| `GET /health/live` | Always `200 ok` while the process runs. Never checks the database or the management node. Use it for liveness probes |
| `GET /health/ready` | `200 ok` when a snapshot is loaded and, on a service node, not older than `node:snapshotMaxStaleSeconds`; otherwise `503` with `Retry-After`. Use it for readiness probes and load balancers |
| `GET /health/status` | JSON such as `{"role":"management","database":"unavailable","snapshotReady":true}`. `role` is `management` or `service`; `database` is `available`, `initializing` or `unavailable` on the management node and `null` on a service node. Anonymous, reports states only and never touches the database |

The admin console reads `/health/status` every 15 seconds, and at once after a request fails with `503`. While the database is initializing or unavailable it shows a banner: configurations cannot be changed or published, and whether clients are still served from the snapshot. The banner disappears by itself once the management node has reached the database again: its periodic snapshot check (every `node:syncIntervalSeconds` seconds, retried at most 30 seconds apart after a failure) or any successful management request is enough.

With `otlp:metrics:endpoint` set, the meter `AgileConfigMeter` also exports these snapshot gauges:

| Metric | Value |
| --- | --- |
| `SnapshotInfo` | Always `1`; the `version` tag is the snapshot version this node serves (the version is a hash, so it is a tag rather than a value) |
| `SnapshotGeneratedTime` | When that snapshot was generated, Unix seconds |
| `SnapshotLastSyncTime` | When the node last finished updating its snapshot, Unix seconds: a sync from the management node on a service node, a build from the database on the management node |
| `SnapshotLastSyncSuccess` | `1` when that last attempt succeeded, `0` when it failed |
| `SnapshotLastSuccessfulSyncTime` | When the snapshot was last updated or confirmed successfully, Unix seconds. On a service node it survives restarts |

Snapshot switches, sync failures, an expired `node:snapshotMaxStaleSeconds` and its recovery are logged with the snapshot version and times as structured properties.

dbprovider :   
sqlserver = SqlServer   
mysql = MySql   
sqlite = Sqlite   
npgsql = PostgreSql   
oracle = Oracle  
mongodb = Mongodb

## ✅️How to use ? 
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

After the docker instance has successfully started you can visit http://localhost:5000 . The snapshot volume lets the node serve clients after a restart even while the database is unavailable; it contains configuration in plain text, so protect it like the database.

To scale out or keep serving while the management node is down, add service nodes. A service node needs no database settings, only the address of the management node and the sync token. Set the same `node__token` on the management node as well; service nodes forward service registration to the management node:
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

List all nodes in the clients' node setting. Complete samples:

- [docker-compose.yml](docker-compose.yml): a split-port management node with MySQL and two service nodes, with snapshot volumes. The management client port is Docker-internal; trial host mappings bind only to loopback. Run `docker compose up -d` and open http://localhost:15000/ui (admin / 123456); local SDK clients use ports 15001/15002, not 15000. Change passwords and the node token before any real deployment; only publish the admin entry point publicly.
- [deploy/k8s](deploy/k8s/README.md): Kubernetes manifests with the token in a Secret, liveness and readiness probes, a PVC for the management node and the choice between `emptyDir` and persistent volumes for service nodes.

#### Connect to MongoDB with a private CA (self-signed certificate)

Moved to the wiki: [Connect to MongoDB with a private CA](https://github.com/dotnetcore/AgileConfig/wiki/MongoDB-TLS-with-private-CA).

### admin console
The home page shows counts of apps, configurations, nodes and clients, the node topology and the current snapshot, plus **Recent publishes** and **Recently visited**. Recent publishes lists the latest publish records across apps and environments (app, environment, version, publish note, operator, time) from `GET /config/recentPublishes?top=10` (`top` is 1–50), limited to the apps the current user may read. Recently visited is kept in the browser.  
The top-right menu switches the theme between light, dark and system. The choice is stored in the browser and defaults to the system setting.  
The Apps page shows apps as cards by default (name, app ID, public/private, app group, linked public apps, enable switch). The toggle at the top right switches to the list view, and the choice is stored in the browser. With **Group Aggregation** checked, cards are shown in one section per app group.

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
 <img src="https://static.xbaby.xyz/alipay_qr.jpg|w30" width="300">
     
 <img src="https://static.xbaby.xyz/wechatpay_qr.jpg|w30" width="300">
   
## thanks 💖💖💖    
大鹏￥66.66 , 瘦草￥6.66 + 88 , ziana￥10.0 , Nullable￥9.99 , *三 ￥6.66 , HHM ￥6.66 , *。 ￥6.66 , 微笑刺客 ￥6.66 ,飞鸟与鱼 ￥38.88,  *航 ￥9.9, *啦 ￥6.66, *海 ￥6.66, Dyx 邓杨喜 ￥30 And more ...
## contact me
mail：minj.zhou@gmail.com   
🐧 group：1022985150

