/** A configuration client connected to a node, as returned by report/SearchServerNodeClients. */
export type TopologyClient = {
  id: string;
  appId?: string;
  env?: string;
  ip?: string;
  name?: string;
  tag?: string;
};

/** The first clients of a node and how many it has in total. */
export type NodeClients = {
  items: TopologyClient[];
  total: number;
};

/** Most clients drawn beside one node; the rest are summed up in one "+N" box. */
export const TOPOLOGY_CLIENTS_PER_NODE = 3;

export type ClientSlots = {
  shown: TopologyClient[];
  /** Clients not drawn; with nothing shown (clients not loaded) this is the node's whole client count. */
  more: number;
};

/** Clients drawn beside a node; falls back to the node's reported client count while its clients aren't loaded. */
export function getClientSlots(
  clientCount: number | undefined,
  loaded?: NodeClients,
  max: number = TOPOLOGY_CLIENTS_PER_NODE,
): ClientSlots {
  const shown = (loaded?.items ?? []).slice(0, max);
  const total = Math.max(loaded ? loaded.total : clientCount ?? 0, shown.length);
  return { shown, more: total - shown.length };
}

/** Number of boxes the slots take: one per shown client, plus one for the rest. */
export function countClientBoxes(slots: ClientSlots): number {
  return slots.shown.length + (slots.more > 0 ? 1 : 0);
}
