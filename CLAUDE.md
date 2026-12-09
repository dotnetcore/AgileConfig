# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

AgileConfig is a lightweight, distributed configuration center for .NET (comparable to Apollo/Nacos). It supports Docker/IIS deployment, one management node plus database-free service nodes, multiple environments (DEV/TEST/STAGING/PROD), real-time config push over WebSocket, `IConfiguration`/`IOptions` client integration, a RESTful API, version management with rollback, OIDC/SSO, OpenTelemetry, and can also act as a simple service registry (run by the management node; service nodes forward registry requests to it). The client SDK lives in a separate repo (git submodule `AgileConfig.Client`, published on NuGet as `AgileConfig.Client`) and is not part of this codebase. 2.0.0 is a breaking release with no upgrade path from 1.x (see the README "2.0.0 breaking changes").

## Build, test, and run

- Target framework: `net10.0` across all projects.
- Build: `dotnet build AgileConfig.sln`
- Run all tests: `dotnet test`
- Run one test project: `dotnet test test/AgileConfig.Server.ServiceTests/AgileConfig.Server.ServiceTests.csproj`
- Test framework is **MSTest** (with Moq for mocking). `AgileConfig.Server.ServiceTests` uses **Testcontainers** (MongoDB/MySQL/PostgreSQL) for integration tests, which requires Docker to be running locally.
- Admin UI frontend (Ant Design Pro / UmiJS, in `src/AgileConfig.Server.UI/react-ui-antd`): `npm install && npm run build`; `npm test` for frontend tests.
- Run the server directly: `dotnet run --project src/AgileConfig.Server.Apisite`, or via Docker: `docker run -e db__provider=sqlite -e db__conn="Data Source=agile_config.db" -p 5000:5000 kklldog/agile_config:latest`.
- Deployment samples: `docker-compose.yml` (management node + MySQL + two service nodes; needs `MYSQL_ROOT_PASSWORD`, `AGILECONFIG_SA_PASSWORD`, `AGILECONFIG_NODE_TOKEN`) and Kubernetes manifests in `deploy/k8s/` (kustomize). Check them with `docker compose config` and `kubectl kustomize deploy/k8s`.
- Version: `Version`/`AssemblyVersion`/`FileVersion`/`PackageVersion` in `src/AgileConfig.Server.Apisite/AgileConfig.Server.Apisite.csproj` (shown as `appVer` by `Home/sys`; `.github/workflows/release-xxx.yml` requires a matching `v-<Version>` git tag and pushes the `kklldog/agile_config:v-<Version>` image).

## Architecture

For the 2.0 design rationale, core changes versus 1.x, module map and admin UI 2.0 notes, read `docs/architecture-2.0.md` (Chinese) first.

This is a client-server config center. A "node" is one running instance of `AgileConfig.Server.Apisite`, in one of two roles chosen in `Startup.cs`. A node without `node:upstream` is the **management node**: it owns the database, always hosts the admin console, the management API and the service registry, and also serves clients. A node with `node:upstream` (plus `node:token`) is a **service node**: it has no database, syncs the configuration snapshot from the management node (`NodeSync/` — `NodeSyncClient` on the service node; `NodeSyncMiddleware` serving `/nodesync/snapshot` and the `/nodesync/ws` notification channel via `NodeSyncHub` on the management node) and only serves configuration clients; other controllers are excluded. Registry requests on a service node go through `ServiceNodeRegistryMiddleware`: the whitelist in `RegistryForwarder.IsForwarded` (1.x register/unregister/heartbeat/service lists, v2 anonymous register and heartbeat) is proxied to the management node over `INodeSyncTransport` (503 + `Retry-After` when unreachable), WebSocket `s:ping:` heartbeats are forwarded by `MessageHandler`, and the rest (v2 admin GET/DELETE, or everything when `node:registryForward=false`) returns 501. On the management node `IClientBroadcaster` is `NodeClientBroadcaster`, which also pushes registry reloads to service-node clients through `NodeSyncHub.RequestAsync`. Every node has an id (`NodeIdentity`: `node:id`, or a GUID generated once into the `node-id` file of `node:snapshotDir`); each service node process also sends a per-process `InstanceId`, and `NodeSyncHub` refuses (`refused` message, error logs on both ends) a service node using the management node's id or an id held by another instance that was heard from within `StaleAfter`, while a reconnect of the same instance replaces its older connection. Service nodes report snapshot version and client count over the node channel; the management node answers the read-only node list and client list/reload/offline through `INodeDirectory` (`NodeSync/NodeDirectory.cs`), which handles its own clients in process and sends request/response messages to service nodes via `NodeSyncHub.RequestAsync` (handled in `NodeSyncClient`). There is no database node table and no HTTP node proxy.

**Snapshot, health and degradation**: every node serves clients only from the configuration snapshot (`src/AgileConfig.Server.Snapshot/`, `INodeSnapshotStore`), kept in memory and in `node:snapshotDir` (plain text, default `data/snapshot`, files `snapshot-<UTC yyyyMMddHHmmss of GeneratedAt>-<content hash Version>` plus `CURRENT`). On the management node `NodeSnapshotService` rebuilds it from the database; on a service node `NodeSyncClient` downloads it (ETag/304) and `NodeSyncStatus` tracks staleness against `node:snapshotMaxStaleSeconds`. `DatabaseAvailabilityMiddleware` answers `/health/live` (always ok), `/health/ready` (snapshot loaded and not stale) and the anonymous `/health/status` (`role`, `database`, `snapshotReady`; read by the admin UI's `DatabaseStatusBanner`), and returns 503 for management/registry requests while the database is initializing or its circuit (`DatabaseCircuitRegistry`) is open. `Metrics/MeterService.cs` (meter `AgileConfigMeter`, exported when `otlp:metrics:endpoint` is set) includes snapshot gauges fed by `NodeSnapshotSyncState`.

**Communication**: clients talk to a node over **WebSocket** for real-time config push (`src/AgileConfig.Server.Apisite/Websocket/` — `WebsocketHandlerMiddleware.cs`, `WebsocketCollection.cs`, `MessageHandlers/`), with message contracts defined in the shared `Agile.Config.Protocol` project. Config fetch/management also goes over REST (`Controllers/api/` for the client-facing API; top-level `Controllers/` for admin/management endpoints).

**Layering** (dependency direction): `Apisite` → `IService`/`Service` → `Data.Abstraction` → `Data.Repository.{Freesql|Mongodb}` (chosen by `Data.Repository.Selector`) → `Data.{Freesql|Mongodb}` → `Data.Entity`. `Event`/`EventHandler` projects provide in-process domain events for decoupling side effects from the main service logic.

**Storage backends**: selected at runtime via the `db:provider` setting, resolved through `Data.Repository.Selector`. Relational backends (sqlserver, mysql, sqlite, npgsql, oracle) go through FreeSql; `mongodb` goes through the MongoDB driver directly. There is no Redis dependency. Per-environment DB overrides are supported via `db:env:{TEST|STAGING|PROD}` config keys.

**Admin UI**: a separate React + Ant Design Pro (UmiJS) app under `src/AgileConfig.Server.UI/react-ui-antd`, served by the Apisite host through `UIExtension/ReactUIMiddleware.cs`. It is not an MSBuild project and is not part of `AgileConfig.sln` — build/test it independently with npm.

Key runtime config (`src/AgileConfig.Server.Apisite/appsettings.json`): `urls`, `saPassword`, `defaultApp`, `pathBase`, `preview_mode`, `node:*` (role, sync and snapshot), `db:provider`/`db:conn`, `JwtSetting:*`, `SSO:OIDC:*`, `otlp:*`. Logging is configured via `nlog.config`.

Note: `src/AgileConfig.Server.SyncPlugin*` directories exist on disk but contain only stale build output and are not referenced by the solution — treat them as dead code, not an active plugin system.
