import type { NodeStatus } from './notice';
import { SERVICE_UNAVAILABLE_EVENT } from './notice';

export type NodeStatusSnapshot = {
  /** True once the first request has finished, successfully or not. */
  loaded: boolean;
  status?: NodeStatus;
};

export type NodeStatusStore = {
  subscribe: (listener: () => void) => () => void;
  getSnapshot: () => NodeStatusSnapshot;
  refresh: () => Promise<void>;
};

/**
 * Shares one `health/status` poll between every subscriber: polling starts with the first
 * subscriber, stops with the last one, and a 503 from any API triggers an immediate refresh.
 */
export function createNodeStatusStore(
  fetchStatus: () => Promise<NodeStatus | undefined>,
  intervalMs = 15000,
): NodeStatusStore {
  let snapshot: NodeStatusSnapshot = { loaded: false };
  const listeners = new Set<() => void>();
  let timer: ReturnType<typeof setInterval> | undefined;
  let pending = false;

  const refresh = async () => {
    if (pending) return;
    pending = true;
    let status: NodeStatus | undefined;
    try {
      status = await fetchStatus();
    } catch {
      status = undefined;
    } finally {
      pending = false;
    }
    snapshot = { loaded: true, status };
    listeners.forEach((listener) => listener());
  };

  const onServiceUnavailable = () => {
    refresh();
  };

  const start = () => {
    refresh();
    timer = setInterval(refresh, intervalMs);
    if (typeof window !== 'undefined') {
      window.addEventListener(SERVICE_UNAVAILABLE_EVENT, onServiceUnavailable);
    }
  };

  const stop = () => {
    if (timer !== undefined) {
      clearInterval(timer);
      timer = undefined;
    }
    if (typeof window !== 'undefined') {
      window.removeEventListener(SERVICE_UNAVAILABLE_EVENT, onServiceUnavailable);
    }
  };

  return {
    subscribe: (listener) => {
      listeners.add(listener);
      if (listeners.size === 1) start();
      return () => {
        listeners.delete(listener);
        if (listeners.size === 0) stop();
      };
    },
    getSnapshot: () => snapshot,
    refresh,
  };
}
