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
};