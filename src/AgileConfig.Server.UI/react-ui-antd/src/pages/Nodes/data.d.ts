export type NodeRole = 'management' | 'service';

/** The management node or a service node connected to it. */
export type NodeItem = {
  id: string;
  role: NodeRole;
  /** Address the service node connected from; empty for the management node. */
  address?: string;
  snapshotVersion?: string;
  clientCount: number;
  connectedAt?: string;
  lastHeartbeatAt?: string;
  lastReportAt?: string;
  online: boolean;
  /** When the management node generated its current snapshot; only set on the management node. */
  snapshotGeneratedAt?: string;
  /** File name of the management node's current snapshot; only set on the management node. */
  snapshotFile?: string;
};