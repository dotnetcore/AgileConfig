# AgileConfig on Kubernetes

A minimal example of an AgileConfig 2.0 deployment: one management node and a scalable set of service nodes.

| File | Contents |
|---|---|
| `management.yaml` | Management node: Deployment (1 replica, `Recreate`), PVC for the snapshot directory, admin Service `agileconfig-management`, private client/sync Service `agileconfig-management-client` |
| `service-node.yaml` | Service nodes: Deployment (2 replicas, scale as needed), `emptyDir` snapshot directory, Service `agileconfig-node` |
| `secret.example.yaml` | Shape of the Secret `agileconfig` (node token, console password, database connection) |
| `kustomization.yaml` | Applies the two workloads into the namespace `agileconfig` |

The database is not part of the example. Use an existing database reachable from the cluster.

## Deploy

```shell
kubectl create namespace agileconfig

kubectl -n agileconfig create secret generic agileconfig \
  --from-literal=node-token="$(openssl rand -hex 32)" \
  --from-literal=sa-password='<console admin password>' \
  --from-literal=db-provider=mysql \
  --from-literal=db-conn='database=agileconfig;data source=<db host>;User Id=<user>;password=<password>;port=3306'

kubectl apply -k deploy/k8s
```

Pin the image to a release containing `admin_port` / `client_port` support instead of `latest` by changing `newTag` in `kustomization.yaml`, or build the current source.

- Console and management API: Service `agileconfig-management`, path `/ui`. Expose it with an Ingress or `kubectl -n agileconfig port-forward svc/agileconfig-management 5000:5000`.
- Configuration clients: private Service `agileconfig-node:5000`. Clients can also use `agileconfig-management-client:5001`; never put the admin Service in their `nodes` setting. Service nodes use `http://agileconfig-management-client:5001/` as their upstream.
- The service registry runs on the management node. Service nodes serve the same registry API as every node of 1.13.4: 1.x service-list reads are answered from an in-memory copy (also while the management node cannot be reached), the other requests are forwarded to the management node (`503` while it cannot be reached), so registry clients can use the `agileconfig-node` Service like configuration clients.

The management pod sets `admin_port=5000` and `client_port=5001`. Only `agileconfig-management` may be exposed publicly, via an HTTPS Ingress that forwards all paths to its **admin** port. Keep `agileconfig-management-client` and `agileconfig-node` as internal ClusterIP Services; use network policies/firewalls to restrict access. Do not route client or `/nodesync/*` paths from a public Ingress to either private Service. The admin port serves `/health/status` for the console; the client port serves `/health/live` and `/health/ready` for probes. Service pods only listen on `client_port=5000`, never an admin port or a node-sync server.

Explicit ports create HTTP listeners. Terminate TLS at the appropriate public/private proxy for untrusted networks and enable WebSocket forwarding on the private entry point. With both port settings omitted the original `urls` behavior is retained; equal ports deliberately disable traffic isolation.

## Node token

The management node and every service node must use the same `node-token`. Service nodes send it when they connect to `/nodesync/ws` and download `/nodesync/snapshot`.

- A service node with a wrong token is rejected (401) and keeps retrying.
- A management node without a token answers the sync endpoints with 404, so service nodes cannot connect.

## Node id

Every node has an id, shown on the console's node page. The example sets `node__id` to `management` on the management node and to the pod name (Downward API `metadata.name`) on service nodes, so the node page shows which pod is which. Without `node__id` a node generates an id on first start and keeps it in the `node-id` file of its snapshot directory: with the `emptyDir` of the example, every new pod gets a new id; with a persistent volume per replica, the id survives pod restarts.

Ids must differ between nodes. Do not give the replicas of a Deployment one fixed `node__id`. The management node refuses a service node that uses its own id, or the id of another service node that is still connected; both log an error and the refused pod keeps serving clients but is not listed. A pod that restarts under the same id (for example in a StatefulSet) is listed again once its old connection has been silent for 90 seconds.

## Probes

| Probe | Path | Meaning |
|---|---|---|
| liveness | `/health/live` | The process is running. Never depends on the database or the management node. |
| readiness | `/health/ready` | A configuration snapshot is loaded and not stale, so the pod can serve clients. |

Both probes target the **client** container port, not the admin Service. A management node whose database is unavailable stays ready as long as it has a snapshot: clients keep reading configuration, publishing is refused with 503 until the database is back.

## Snapshot directory

The snapshot directory (`/app/data/snapshot`) holds the published configuration, including application secrets, **in plain text**, as well as the generated node id when `node__id` is not set. Protect it like the database files.

Management node: use a PersistentVolumeClaim (as in the example). After a restart with the database down, the node serves clients from the snapshot on the volume.

Service nodes: choose between

| | `emptyDir` (the example) | Persistent volume per pod (StatefulSet with `volumeClaimTemplates`) |
|---|---|---|
| Scaling | Deployment, scale freely | StatefulSet, one PVC per replica |
| Pod restart while the management node is down | Pod has no snapshot and stays not ready | Pod loads the snapshot from its volume and keeps serving |
| Generated node id (without `node__id`) | New id per pod | Stable id per replica |
| Plain-text data on disk | Removed with the pod | Kept on the volume; protect it |

Running pods keep serving from memory while the management node is down in both cases. Use persistent volumes when service nodes must survive their own restarts during a management node outage.

`node__snapshotMaxStaleSeconds` (default 0, no limit) makes a service node stop serving (503, not ready) once its snapshot could not be confirmed with the management node for that many seconds.
