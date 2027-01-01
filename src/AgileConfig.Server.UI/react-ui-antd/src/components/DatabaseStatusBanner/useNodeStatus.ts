import { status as fetchStatus } from '@/services/system';
import { useSyncExternalStore } from 'react';
import type { NodeStatusSnapshot } from './nodeStatusStore';
import { createNodeStatusStore } from './nodeStatusStore';

const nodeStatusStore = createNodeStatusStore(fetchStatus);

/** Latest node status from the single shared poll used by the banner and the top bar chip. */
export default function useNodeStatus(): NodeStatusSnapshot {
  return useSyncExternalStore(nodeStatusStore.subscribe, nodeStatusStore.getSnapshot);
}
