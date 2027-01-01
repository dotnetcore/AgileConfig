# AgileConfig REST API v2

API v2 is available below `/api/v2`. It is additive: the existing `/api/*` endpoints remain available and keep
their original contracts, except that 2.0.0 removed adding and deleting nodes from both versions.

## Authentication

- Administrative resources use HTTP Basic authentication with an AgileConfig administrator username and password.
- `published-configurations` uses the application ID and secret as the Basic authentication username and password.
- Every `/api/v2/service-instances` endpoint is for service clients and uses the ID and secret of an enabled
  application as the Basic authentication username and password, like the 1.x registry API `/api/registercenter`.
  This includes list and by-ID queries as well as register, unregister and heartbeat; administrator credentials are
  not accepted. The v2 administrator queries available in 1.13.4 have been removed.

Administrative actions continue to enforce the same AgileConfig function permissions as their v1 equivalents.
Users who are not administrators are additionally limited to the applications they created or were authorized for:
other applications are left out of `GET /api/v2/applications`, and requests that address them return `403`.

## Resources

| Method | Path | Result |
| --- | --- | --- |
| `GET` | `/api/v2/applications` | List applications |
| `POST` | `/api/v2/applications` | Create an application |
| `GET` | `/api/v2/applications/{applicationId}` | Get an application |
| `PUT` | `/api/v2/applications/{applicationId}` | Replace an application |
| `DELETE` | `/api/v2/applications/{applicationId}` | Delete an application |
| `GET` | `/api/v2/applications/{applicationId}/environments/{environment}/configurations` | List editable configurations |
| `POST` | `/api/v2/applications/{applicationId}/environments/{environment}/configurations` | Create a configuration |
| `GET` | `/api/v2/applications/{applicationId}/environments/{environment}/configurations/{configurationId}` | Get a configuration |
| `PUT` | `/api/v2/applications/{applicationId}/environments/{environment}/configurations/{configurationId}` | Replace a configuration |
| `DELETE` | `/api/v2/applications/{applicationId}/environments/{environment}/configurations/{configurationId}` | Mark a configuration for deletion |
| `GET` | `/api/v2/applications/{applicationId}/environments/{environment}/published-configurations` | Pull the effective published configuration |
| `GET` | `/api/v2/applications/{applicationId}/environments/{environment}/releases` | List releases |
| `POST` | `/api/v2/applications/{applicationId}/environments/{environment}/releases` | Publish pending changes |
| `GET` | `/api/v2/applications/{applicationId}/environments/{environment}/releases/{releaseId}` | Get a release |
| `POST` | `/api/v2/applications/{applicationId}/environments/{environment}/releases/rollbacks` | Roll back to a release |
| `GET` | `/api/v2/nodes` | List the management node and the connected service nodes |
| `GET` | `/api/v2/nodes/{nodeId}` | Get a node |
| `GET` | `/api/v2/service-instances?status={healthy\|unhealthy}` | List or filter service instances |
| `POST` | `/api/v2/service-instances` | Register or refresh a service instance |
| `GET` | `/api/v2/service-instances/{serviceInstanceId}` | Get a service instance |
| `DELETE` | `/api/v2/service-instances/{serviceInstanceId}` | Unregister a service instance |
| `PUT` | `/api/v2/service-instances/{serviceInstanceId}/heartbeat` | Record a heartbeat |

Node IDs are opaque URL-safe values returned by the API. Clients should not construct them from node addresses.
Nodes are read-only: service nodes appear while they are connected to the management node and cannot be added or
removed through the API.

All endpoints above are served by the management node. A service node (a node with `node:upstream`) serves only the
client endpoints: `published-configurations` from its configuration snapshot, the `service-instances` list from its
copy of the service registry (also while the management node cannot be reached; see below), and the other
`service-instances` endpoints by forwarding them with their credentials to the management node
(`503 Service Unavailable` with `Retry-After` while it cannot be reached). The other endpoints return
`404 Not Found` there.

## HTTP semantics

- Creation returns `201 Created`, the created representation, and a `Location` header. Re-registering an existing
  service instance returns `200 OK` because the existing resource is updated.
- Successful deletion and rollback return `204 No Content`.
- Missing resources return `404 Not Found`; identifier/key conflicts return `409 Conflict`.
- Validation and domain errors use `application/problem+json` (`ProblemDetails`). Authentication and permission
  failures retain the server's existing `403 Forbidden` behavior.
- Published configuration responses include `ETag` and `X-Publish-Timeline-Id`, and service instance lists include
  `ETag`. Sending the ETag in `If-None-Match` returns `304 Not Modified` while the resource has not changed.

Deleting an already published configuration removes it from the v2 editable resource view immediately, while the
previous published value remains available to application clients until the pending deletion is released.

## Client API: v2 equivalents of the 1.x client endpoints

The client endpoints of v2 cover everything the 1.x client endpoints do, with resource URLs, HTTP methods and
status codes. They authenticate like 1.x, with the application ID and secret (HTTP Basic, `403` on failure), and
the service instance representations keep the 1.x field names, so a client can reuse its 1.x models. The 1.x
endpoints remain available for existing clients. Push notifications, the configuration version check (`ping`),
`loaded` reports and heartbeats over WebSocket stay on `/ws`, which both versions share.

| 1.x | v2 |
| --- | --- |
| `GET /api/config/app/{appId}?env={env}` → `200`, header `publish-time-line-id` | `GET /api/v2/applications/{appId}/environments/{env}/published-configurations` → `200` with `ETag` and `X-Publish-Timeline-Id`, `304` for a matching `If-None-Match` |
| `POST /api/registercenter` → `200 {"uniqueId"}` | `POST /api/v2/service-instances` → `201` with `Location` when new, `200` when the `serviceId` was registered; body is the instance |
| `DELETE /api/registercenter/{uniqueId}` with a body → `200 {"uniqueId"}`, `404` | `DELETE /api/v2/service-instances/{id}` without a body → `204`, `404` when it is not registered |
| `POST /api/registercenter/heartbeat {"uniqueId"}` → `200 {"module":"r","action":"ping","data":version}`, `404` | `PUT /api/v2/service-instances/{id}/heartbeat` → `200 {"id","receivedAt","servicesVersion"}`, `404` when it is not registered |
| `GET /api/registercenter/services`, `/services/online`, `/services/offline` | `GET /api/v2/service-instances`, `?status=healthy`, `?status=unhealthy` → `200` with `ETag`, `304` for a matching `If-None-Match` |
| — | `GET /api/v2/service-instances/{id}` |

Differences from 1.x:

- The environment is part of the published configuration URL; 1.x falls back to the first environment when `env`
  is missing. An unknown environment returns `400`.
- Registration requires `serviceId` and `serviceName` (`400` otherwise). 1.x accepted a missing `serviceId` and
  merged every such registration into one instance; the client SDK always sends one (configured, or generated and
  kept in its cache directory).
- Unregistering takes the instance id only. 1.x also read a body, whose `serviceId` it only used when removing the
  instance by id failed, and answered `200` even when the removal failed; v2 answers that with an error.

Representations:

- Registration request (unknown properties are ignored, matching is case-insensitive): `serviceId` (required, up to
  100 characters), `serviceName` (required, up to 100), `ip` (up to 100), `port` (1-65535), `metaData` (array of
  strings, at most 2000 characters as JSON), `checkUrl` and `alarmUrl` (up to 2000), `heartBeatMode` (`client`,
  `server` or `none`; omitted means no health check, as in 1.x).
- Instance (registration response and `GET /{id}`): `id`, `serviceId`, `serviceName`, `ip`, `port`, `metaData`,
  `status` (`1` healthy, `0` unhealthy, as in 1.x), `heartBeatMode`, `checkUrl`, `alarmUrl`, `registerTime`,
  `lastHeartBeat`.
- List entry: `id` and the fields of a 1.x list entry (`serviceId`, `serviceName`, `ip`, `port`, `metaData`,
  `status`). It has no heartbeat times, so the list and its ETag only change when the registry does. Entries are
  sorted by `serviceId`.
- `servicesVersion` of a heartbeat reply is the `data` of a 1.x heartbeat reply: the MD5 of the service list that the
  SDK computes from the list it fetched, so it can compare them as before. The list `ETag` is a different, opaque
  value that also covers the instance ids.

On a service node, the service instance list is answered from the node's copy of the registry with the same body and
ETag as the management node, after checking the application credentials against the node's snapshot, also while the
management node cannot be reached. An invalid `status` and every other `service-instances` request are forwarded.

### Adapting the client SDK

To discover whether a node supports the v2 client HTTP endpoints, offer `agileconfig.v2` in the
`Sec-WebSocket-Protocol` header of the existing `/ws` handshake. After authenticating, the node selects that
exact, case-sensitive token if it appears anywhere in the offered list. If the header is absent or contains
only other tokens, the node still accepts the connection without selecting a subprotocol.

In .NET, call `socket.Options.AddSubProtocol("agileconfig.v2")` before `ConnectAsync`. After each successful
connection, use v2 HTTP requests for that node if `socket.SubProtocol == "agileconfig.v2"`; otherwise use the
1.x endpoints. This signals an HTTP API capability, not a server release version. No probe or hello frame is
needed, and the WebSocket messages and `/nodesync/ws` are unchanged.

When v2 is selected, adapt the HTTP requests as follows:

1. **Configuration load** (`ConfigClient.Load`): request
   `api/v2/applications/{appId}/environments/{env}/published-configurations`, using `DEV` when no environment is
   configured (as the `/ws` handshake does), and read the version from `X-Publish-Timeline-Id` instead of
   `publish-time-line-id`. The items keep `group`, `key` and `value`, so `ConfigItem` and the local cache file are
   unchanged. Optionally send the last `ETag` in `If-None-Match` and keep the loaded data on `304`.
2. **Register** (`RegisterService`): post the same `ServiceRegisterInfo` JSON to `api/v2/service-instances`, accept
   `201` as well as `200`, and read the instance id from `id` instead of `uniqueId`.
3. **Unregister**: `DELETE api/v2/service-instances/{id}` without a body; `204` (and `404`, already gone) means done.
4. **HTTP heartbeat** (`HttpChannel`): `PUT api/v2/service-instances/{id}/heartbeat` (the SDK's HTTP transport
   supports any method; `HttpUtil` only needs a `PutAsync`), then pass
   `{"module":"r","action":"ping","data":servicesVersion}` to `MessageCenter.Receive` as the 1.x reply was. On `404`
   the instance is not registered and can be registered again. The WebSocket heartbeat `s:ping:{id}` is unchanged.
5. **Discovery** (`DiscoveryService.RefreshAsync`): `GET api/v2/service-instances`. The entries deserialize into
   `ServiceInfo` as they are, so `GenerateMD5` and the comparison with `servicesVersion` keep working; the extra `id`
   is ignored.
