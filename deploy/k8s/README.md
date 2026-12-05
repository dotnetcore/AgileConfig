# AgileConfig on Kubernetes

A minimal example of an AgileConfig 2.0 deployment: one management node and a scalable set of service nodes.

| File | Contents |
|---|---|
| `management.yaml` | Management node: Deployment (1 replica, `Recreate`), PVC for the snapshot directory, Service `agileconfig-management` |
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

Pin the image to a release instead of `latest` by changing `newTag` in `kustomization.yaml`, for example `v-2.0.0`.

- Console and management API: Service `agileconfig-management`, path `/ui`. Expose it with an Ingress or `kubectl -n agileconfig port-forward svc/agileconfig-management 5000:5000`.
- Configuration clients: Service `agileconfig-node`. Clients can also list both Services in their `nodes` setting; the management node serves clients too.
- The service registry is available on the management node only. Point registry clients at `agileconfig-management`.

## Node token

The management node and every service node must use the same `node-token`. Service nodes send it when they connect to `/nodesync/ws` and download `/nodesync/snapshot`.

- A service node with a wrong token is rejected (401) and keeps retrying.
- A management node without a token answers the sync endpoints with 404, so service nodes cannot connect.

## Probes

| Probe | Path | Meaning |
|---|---|---|
| liveness | `/health/live` | The process is running. Never depends on the database or the management node. |
| readiness | `/health/ready` | A configuration snapshot is loaded and not stale, so the pod can serve clients. |

A management node whose database is unavailable stays ready as long as it has a snapshot: clients keep reading configuration, publishing is refused with 503 until the database is back.

## Snapshot directory

The snapshot directory (`/app/data/snapshot`) holds the published configuration, including application secrets, **in plain text**, as well as the node id. Protect it like the database files.

Management node: use a PersistentVolumeClaim (as in the example). After a restart with the database down, the node serves clients from the snapshot on the volume.

Service nodes: choose between

| | `emptyDir` (the example) | Persistent volume per pod (StatefulSet with `volumeClaimTemplates`) |
|---|---|---|
| Scaling | Deployment, scale freely | StatefulSet, one PVC per replica |
| Pod restart while the management node is down | Pod has no snapshot and stays not ready | Pod loads the snapshot from its volume and keeps serving |
| Node id | New id per pod | Stable id per replica |
| Plain-text data on disk | Removed with the pod | Kept on the volume; protect it |

Running pods keep serving from memory while the management node is down in both cases. Use persistent volumes when service nodes must survive their own restarts during a management node outage.

`node__snapshotMaxStaleSeconds` (default 0, no limit) makes a service node stop serving (503, not ready) once its snapshot could not be confirmed with the management node for that many seconds.
