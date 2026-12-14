# For AI Agent Read: AgileConfig

Start here before exploring or changing this repository. This guide covers the
project's purpose, installation, code map, and development workflow. It describes
the 2.0 codebase; verify version-sensitive details against the checked-out source.

## Project in one minute

AgileConfig is a lightweight, distributed configuration center for .NET
applications. It replaces scattered application configuration with centrally
managed, versioned configuration that clients can reload without restarting.
It is useful for distributed and containerized applications, not only microservices.

Core capabilities:

- Applications and DEV / TEST / STAGING / PROD environments.
- Configuration editing, publishing, inheritance, version history, and rollback.
- Real-time reload notifications over WebSocket, plus REST APIs.
- .NET client integration with `IConfiguration` and `IOptions`.
- Admin console, role-based permissions, OIDC/SSO, and OpenTelemetry.
- A simple service registry.

This repository contains the **server and React admin UI**, not the client SDK
implementation. `AgileConfig.Client` is a separately maintained repository,
declared in `.gitmodules` and distributed as a NuGet package. Server development
does not require initializing that submodule.

**2.0 is a breaking release with no upgrade or migration path from 1.x.**
Deploy it as a new installation. Existing configuration client protocols remain
supported; do not reintroduce the removed 1.x cluster mechanisms.

## Architecture and invariants

| Component | Responsibilities |
| --- | --- |
| Management node | An Apisite instance without `node:upstream`. Owns the database, admin UI, management APIs, service registry, and configuration snapshot; also serves clients. |
| Service node | An Apisite instance with `node:upstream` and `node:token`. Has no database; downloads snapshots and serves clients. |
| Configuration client | Reads published configuration through REST and receives reload notifications through `/ws`; can reconnect to another configured node. |

Configuration flow: edit -> publish to the database -> rebuild the management
snapshot -> notify service nodes -> sync snapshots -> notify affected clients.
Editing alone does not change the configuration that clients receive.

All nodes serve configuration clients and authenticate them from a snapshot,
not from the database. Snapshots are kept in memory and on disk. Service nodes
sync through `/nodesync/snapshot` and `/nodesync/ws`, with periodic checks as a
fallback. The registry is owned by the management node: service nodes answer
service-list reads (1.x and v2) from an in-memory replica and forward other registry
requests to the management node.

Preserve these boundaries:

- Only the management node writes to the database. There is no multi-management-node write HA, Raft, or Redis requirement.
- Database outages prevent management writes and publishing, but a loaded snapshot can continue serving configuration reads.
- Service nodes can serve their last snapshot while disconnected; `node:snapshotMaxStaleSeconds` can limit this.
- Service nodes do not host the admin UI or general management controllers.
- Node identities must be unique; the node list is discovered through the node channel, not manually maintained in a database table.
- Snapshot files contain configuration and application secrets **without encryption**, even though their payload is compressed. Treat the snapshot directory like database storage.

Read [the 2.0 architecture document](docs/architecture-2.0.md) for design details
and [the English usage guide](README_EN.md) or [Chinese usage guide](README_CN.md)
for full operational instructions.

## Install and run

### Fastest local trial: Docker

Requires Docker with a running daemon. The following single-line command works
in PowerShell and starts one management node with SQLite and persistent named
volumes. The pinned tag matches the release documented by this checkout.

```powershell
docker run --name agileconfig-local -d -p 127.0.0.1:5000:5000 -e db__provider=sqlite -e "db__conn=Data Source=/app/db/agile_config.db" -v agileconfig-db:/app/db -v agileconfig-snapshot:/app/data/snapshot kklldog/agile_config:v-2.0.0-rc3
```

Open `http://localhost:5000/ui`. On a fresh database, initialize the administrator
password in the browser, then sign in as `admin`. Alternatively, set `saPassword`
through the environment for initial setup; never commit a real password.

If Docker Hub is unavailable, the same release is available as
`registry.cn-shanghai.aliyuncs.com/kklldog/agile_config:v-2.0.0-rc3`.
Check the Apisite project version and release notes before choosing a different tag.

For the full local topology, run from the repository root:

```powershell
docker compose up -d
```

The supplied [compose sample](docker-compose.yml) starts MySQL, a management
node, and two service nodes. Its UI is `http://localhost:15000/ui`, with trial
credentials `admin` / `123456`; service nodes use ports `15001` and `15002`.
It uses `latest` images and hardcoded trial secrets: pin the required release
and replace passwords and the shared node token before a real deployment.
Kubernetes deployment instructions are in [deploy/k8s/README.md](deploy/k8s/README.md).

### Run from source

Prerequisites: .NET 10 SDK; Node.js and npm for the UI (the package requires
Node.js >= 18, and the Docker build uses Node.js 20). Run these commands from
the repository root unless a directory change is shown.

```powershell
dotnet restore AgileConfig.sln
dotnet build AgileConfig.sln
```

The UI is **not part of the .NET solution**. Build and copy its static assets
before expecting `/ui` to work:

```powershell
Set-Location .\src\AgileConfig.Server.UI\react-ui-antd
npm ci
npm run build
New-Item -ItemType Directory -Force -Path ..\..\AgileConfig.Server.Apisite\wwwroot\ui | Out-Null
Copy-Item -Path .\dist\* -Destination ..\..\AgileConfig.Server.Apisite\wwwroot\ui -Recurse -Force
Set-Location ..\..\..
```

Start a local SQLite management node without the repository's sample
Development settings or launch profile:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Production"
$env:db__provider = "sqlite"
$env:db__conn = "Data Source=agile_config.db"
$env:urls = "http://localhost:5000"
dotnet run --project .\src\AgileConfig.Server.Apisite --no-launch-profile
```

Open `http://localhost:5000/ui` and initialize the password as above.
These environment variables affect the current shell; use a dedicated shell
for the server. Relative database and snapshot paths belong to the server's
content root. The checked-in Development settings include example SSO and
telemetry endpoints, so do not assume an unconfigured Development run is isolated.

For UI-only development, use `npm run start:dev` in the UI directory.
Inspect `config\config.dev.ts`, `config\proxy.ts`, and the UI request setup
before connecting to a backend; do not assume all requests target localhost.

### Runtime configuration

The source of truth is
[appsettings.json](src/AgileConfig.Server.Apisite/appsettings.json).
For environment variables, replace `:` with `__`, for example
`node:upstream` -> `node__upstream`.

| Setting | Purpose |
| --- | --- |
| `db:provider`, `db:conn` | Management database. Providers: `sqlite`, `mysql`, `sqlserver`, `npgsql` (PostgreSQL), `oracle`, `mongodb`. |
| `db:env:{TEST\|STAGING\|PROD}:*` | Optional per-environment database overrides. |
| `node:upstream` | Management node's HTTP(S) address; setting it selects the service-node role. |
| `node:token` | Same long random sync token on the management node and all its service nodes. |
| `node:id` | Unique node id; generated and persisted when omitted. |
| `node:snapshotDir` | Persistent snapshot directory; default `data/snapshot`. |
| `node:syncIntervalSeconds` | Periodic snapshot check interval; default 30, must be positive. |
| `node:snapshotMaxStaleSeconds` | Service-node snapshot staleness limit; default 0 means unlimited. |
| `saPassword`, `JwtSetting:*`, `SSO:*` | Initial administrator password, token settings, and optional SSO. |
| `admin_port`, `client_port` | Optional HTTP listeners. Both empty preserve `urls`; set either to override it, with the omitted port defaulting to 5000. Different ports isolate management from client/sync/probe traffic. Service nodes listen only on the client port; only admin may be public. |
| `urls`, `pathBase`, `otlp:*` | Listening addresses, reverse-proxy base path, and optional telemetry. |

Use HTTPS for node synchronization on untrusted networks, restrict admin access,
and persist database/snapshot volumes. Do not expose trial credentials publicly.
With split ports, `node:upstream` and SDK node URLs use private client addresses;
health probes use the client port and the management UI reads `/health/status` on
the admin port. The Compose sample keeps sync Docker-internal and host mappings
on loopback; the Kubernetes sample separates admin and private client Services.

### Confirm the server is usable

```powershell
curl.exe -f http://localhost:5000/health/live
curl.exe -f http://localhost:5000/health/ready
curl.exe -f http://localhost:5000/health/status
```

`/health/live` only proves the process is running. `/health/ready` requires a
loaded, usable snapshot; `/health/status` reports role, database state, and
snapshot readiness. A new service node returns 503 for readiness and client
reads until it has its first snapshot. Check startup logs if readiness fails.

To try configuration delivery, create an application, note its app id and secret,
add and **publish** a configuration, then connect an SDK client with matching
`appId`, `secret`, `env`, and node URLs. Install the .NET SDK in the consuming
application with `dotnet add package AgileConfig.Client`; see the usage READMEs
and the separate client repository for integration examples.

## Code map: where to start

All paths below are relative to `src`.

| Area | Entry points |
| --- | --- |
| Host, dependency injection, role selection, middleware | `AgileConfig.Server.Apisite\Program.cs`, `Startup.cs` |
| Admin/management and client APIs | `AgileConfig.Server.Apisite\Controllers\`; REST APIs under `Controllers\api\` (v2 under `api\v2\`); SDK-facing endpoints authenticated with app Basic auth under `Controllers\Client\` (`/api/config/app/{appId}`, `/api/registercenter`; v2 `published-configurations` and `/api/v2/service-instances/*` under `Client\v2\`) |
| Use-case orchestration | `AgileConfig.Server.Application\` |
| Domain services and contracts | `AgileConfig.Server.Service\`, `AgileConfig.Server.IService\` |
| Snapshot model, serialization, disk store | `AgileConfig.Server.Snapshot\` |
| Snapshot building and management refresh | `AgileConfig.Server.Service\NodeSnapshotBuilder.cs`, `AgileConfig.Server.Apisite\NodeSnapshotService.cs` |
| Node sync, node directory, registry forwarding | `AgileConfig.Server.Apisite\NodeSync\` |
| Client WebSocket connections and handlers | `AgileConfig.Server.Apisite\Websocket\` |
| Shared protocol contracts | `Agile.Config.Protocol\` |
| Storage abstractions and provider selection | `AgileConfig.Server.Data.Abstraction\`, `AgileConfig.Server.Data.Repository.Selector\` |
| Relational / MongoDB persistence | `AgileConfig.Server.Data.Repository.Freesql\`, `AgileConfig.Server.Data.Freesql\`, `AgileConfig.Server.Data.Repository.Mongodb\`, `AgileConfig.Server.Data.Mongodb\` |
| Entities, shared helpers, domain events | `AgileConfig.Server.Data.Entity\`, `AgileConfig.Server.Common\`, `AgileConfig.Server.Event\`, `AgileConfig.Server.EventHandler\` |
| Admin UI | `AgileConfig.Server.UI\react-ui-antd\src\` (React 18, Ant Design 6, UmiJS Max 4, TypeScript) |
| UI static hosting | `AgileConfig.Server.Apisite\UIExtension\ReactUIMiddleware.cs` |

Business services use storage abstractions; relational providers use FreeSql,
while MongoDB has its own implementation. Keep provider implementations
consistent when changing persistence behavior.

## Development and validation

Inspect applicable repository instructions and existing code before editing.
Keep changes scoped, preserve authentication and old-client compatibility,
and add focused regression tests for behavior changes. Never commit database
files, snapshots, credentials, or generated build artifacts.

Backend tests use MSTest and Moq. Tests are under `test`; some integration
tests use Testcontainers and require Docker (MongoDB, MySQL, PostgreSQL).
Choose the smallest relevant project or filter first:

```powershell
dotnet test .\test\ApiSiteTests\ApiSiteTests.csproj
dotnet test .\test\AgileConfig.Server.ServiceTests\AgileConfig.Server.ServiceTests.csproj
dotnet test AgileConfig.sln
```

Frontend commands run from `src\AgileConfig.Server.UI\react-ui-antd`:

```powershell
npm run tsc
npm test -- --runInBand
npm run build
```

Browser and Docker cluster tests have separate prerequisites and commands;
read [the E2E guide](src/AgileConfig.Server.UI/react-ui-antd/e2e/README.md)
before running them. Do not claim .NET builds validate the frontend.

## Common mistakes to avoid

- Do not follow 1.x deployment examples using `adminConsole`, `cluster`, manual node registration, or `/RemoteOP/*`.
- Do not bypass snapshots to read configuration directly from the database.
- Do not treat liveness as readiness, or promise writes during database outages.
- Do not assume the UI is built by MSBuild or that an empty `/ui` means the API failed.
- Do not treat the optional client submodule or unreferenced build-output directories as active server projects; check `AgileConfig.sln` and project references.
- Do not invent API routes or authentication headers from memory. Read controllers, middleware, protocol contracts, and their tests.

For Claude-specific guidance, also see [CLAUDE.md](CLAUDE.md). When documentation
and code disagree, inspect the current implementation and update directly
related documentation rather than carrying forward obsolete assumptions.
