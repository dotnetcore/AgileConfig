import type { NodeItem } from '@/pages/Nodes/data';

/** Sync state of a node, shown the same way by the home page topology and the node list. */
export type NodeSyncState = 'synced' | 'behind' | 'offline';

export type NodeSyncSummary = {
  management?: NodeItem;
  services: NodeItem[];
  total: number;
  online: number;
  serviceSynced: number;
  serviceBehind: number;
  serviceOffline: number;
};

export function getManagementNode(nodes: NodeItem[]): NodeItem | undefined {
  return nodes.find((node) => node.role === 'management');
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
  const services = nodes.filter((node) => node.role !== 'management');
  const states = services.map((node) => getNodeSyncState(node, management?.snapshotVersion));
  return {
    management,
    services,
    total: nodes.length,
    online: nodes.filter((node) => node.online).length,
    serviceSynced: states.filter((state) => state === 'synced').length,
    serviceBehind: states.filter((state) => state === 'behind').length,
    serviceOffline: states.filter((state) => state === 'offline').length,
  };
}

/** Status of the badge for a sync state: synced green, behind orange, offline grey. */
export const nodeSyncBadgeStatus: Record<NodeSyncState, 'success' | 'warning' | 'default'> = {
  synced: 'success',
  behind: 'warning',
  offline: 'default',
};
