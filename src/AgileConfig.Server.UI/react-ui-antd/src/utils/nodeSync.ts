import type { NodeItem } from '@/pages/Nodes/data';

/** Sync state of a node, shown the same way by the home page topology and the node list. */
export type NodeSyncState = 'synced' | 'behind' | 'offline';

export type NodeSyncSummary = {
  management?: NodeItem;
  /** Nodes serving configuration clients: the management node first, then the service nodes. */
  serving: NodeItem[];
  total: number;
  online: number;
  /** Serving nodes on the management snapshot, the management node included. */
  synced: number;
};

export function getManagementNode(nodes: NodeItem[]): NodeItem | undefined {
  return nodes.find((node) => node.role === 'management');
}

/** The management node also serves clients, so it leads the list of serving nodes, followed by the service nodes. */
export function getServingNodes(nodes: NodeItem[]): NodeItem[] {
  const management = getManagementNode(nodes);
  const services = nodes.filter((node) => node.role !== 'management');
  return management ? [management, ...services] : services;
}

/**
 * A service node is synced when it serves the snapshot version of the management node. Without a management
 * snapshot there is nothing to be synced to, so online service nodes are behind.
 */
export function getNodeSyncState(node: NodeItem, managementVersion?: string): NodeSyncState {
  if (!node.online) {
    return 'offline';
  }
  if (node.role === 'management') {
    return 'synced';
  }
  return managementVersion && node.snapshotVersion === managementVersion ? 'synced' : 'behind';
}

export function summarizeNodes(nodes: NodeItem[]): NodeSyncSummary {
  const management = getManagementNode(nodes);
  const serving = getServingNodes(nodes);
  return {
    management,
    serving,
    total: nodes.length,
    online: nodes.filter((node) => node.online).length,
    synced: serving.filter((node) => getNodeSyncState(node, management?.snapshotVersion) === 'synced').length,
  };
}

/** Status of the badge for a sync state: synced green, behind orange, offline grey. */
export const nodeSyncBadgeStatus: Record<NodeSyncState, 'success' | 'warning' | 'default'> = {
  synced: 'success',
  behind: 'warning',
  offline: 'default',
};
