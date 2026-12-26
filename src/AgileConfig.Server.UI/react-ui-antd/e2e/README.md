# End-to-end tests

The Playwright suite starts a production-mode Apisite on `127.0.0.1:5187` with a temporary SQLite database. It builds the React UI when `dist` is absent, copies that build into the API release output, then visits the UI through `/ui`.

Run the complete suite from `src/AgileConfig.Server.UI/react-ui-antd`:

```powershell
npx playwright install chromium
npm run test:e2e
```

Run an individual layer with `npm run test:e2e:ui` or `npm run test:e2e:protocol`. Failed runs retain traces, screenshots, and video in `test-results`.

## Docker cluster suite

The Docker suite is separate from the browser suite. Run it from the same frontend
directory (Node.js >= 18, npm dependencies installed, and a running Docker daemon):

```powershell
npm run test:e2e:docker
```

It builds the repository Dockerfile and runs real MySQL, a management node and two
database-free service nodes. Node's built-in test runner reports each scenario
separately; no additional test framework is required.

To avoid downloading build-stage images on a slow network, optionally test an
existing image, for example the project's official Aliyun release:

```powershell
$env:E2E_IMAGE = "registry.cn-shanghai.aliyuncs.com/kklldog/agile_config:v-2.0.0"
npm run test:e2e:docker
Remove-Item Env:E2E_IMAGE
```

This skips the source build and validates **that image**, not the current checkout.
An older release can fail newer API assertions: for example, rc2 predates the
current v2 service-registry contract. Such failures are reported, not skipped.
MySQL still uses `mysql:8.4`. No global Docker mirror configuration is changed.
The supplied image is retained after cleanup; `image.txt` records the image used.
Leave `E2E_IMAGE` unset for source validation (the default in CI).

| Area | Assertions |
| --- | --- |
| Node discovery and snapshots | Three unique nodes, both service nodes report the management snapshot version, node-token rejection, snapshot ETag/304, service nodes reject management routes. |
| Application CRUD | Read back edits, rotate the secret, disable/enable and delete; authentication changes reach both service nodes and both configuration API versions. |
| Role/user CRUD | Read back role permissions and user assignments/team changes, deny writes by a read-only user, reject login after deletion. |
| Configuration create/update/delete | Draft changes do not affect published reads or send reload notifications; publishing changes exact values on all three nodes and notifies connected clients. |
| Releases | Cancel an edit, publish selected items, validate client ETag invalidation, inspect history and roll back to the original configuration. |
| Isolation and inheritance | DEV/TEST/STAGING/PROD hold different values; unrelated environment/application clients are not notified; parent changes propagate and child overrides win. |
| Service registry | Manual create/read/remove; register/update/heartbeat/delete through service-node forwarding; both replicas converge and list ETags change. The management UI API has no separate service edit endpoint, so updates use re-registration. |
| Client management | List clients across all nodes, target one for reload, deliver its offline command and observe removal after the client disconnects. |
| Service-node lifecycle | Graceful stop and SIGKILL disconnect the affected client; the node disappears, the surviving node serves clients, and the restarted node retains its identity and catches up on missed publications. |
| Upstream outage and disk recovery | Existing clients keep reading without management; recreate a service container while management is down and read from its persisted snapshot; restore management and verify subsequent notifications. |
| Management restart | MySQL application/configuration data persists, both service nodes re-register, and subsequent publications reach clients that stayed connected. |

Configuration reads check **both** the legacy `/api/config/app/{appId}` endpoint
and the v2 published-configuration endpoint. WebSocket probes use the `1.8.0`
configuration protocol and check reload messages and heartbeat versions. These
are protocol clients, **not the separately maintained .NET SDK**: the failover
scenario explicitly reconnects to the surviving node; it does not claim to test
the SDK's automatic retry, cached `IConfiguration`, or reconnection policy.
Likewise this suite exercises management HTTP APIs, not browser interactions or
every endpoint alias/import-export operation.

Each run uses a unique Compose project/image, randomly assigned **loopback-only**
ports, and dedicated snapshot volumes. Tests are serial because lifecycle
scenarios stop/recreate shared nodes. Service identities are generated and persisted,
not hardcoded; polling is accelerated to two seconds in this test topology.
Assertions poll observed state with bounded deadlines rather than assuming a
fixed startup delay. Polling retries failed assertions, failed connections and
read-only requests that exceed their 10-second deadline (a request sent before a
container listens can stay unanswered); requests that change state are never
retried. Negative notification checks use a bounded 2.5-second
observation window.

The runner removes its containers, volumes and built image in `finally`, including
on startup/test failure. Results are saved under `test-results/docker/`:

- `results.xml`: JUnit results for individual scenarios (available once tests run).
- `containers.txt` and `compose.log`: container status and recent logs collected
  before cleanup.

Lifecycle scenarios restore the cluster in `finally` so failures do not knowingly
leave subsequent tests with stopped nodes. A failed assertion fails the command;
cleanup failures also produce a nonzero exit. GitHub Actions runs the suite nightly
at 02:00 China Standard Time and on manual dispatch, and uploads the results/logs
even when it fails. Test credentials and data are disposable; never point the suite
at an existing deployment.
