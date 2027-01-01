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

/** Clients drawn beside one node by default; the rest are summed up in one "+N" box. */
export const TOPOLOGY_CLIENTS_PER_NODE = 3;

/** Extra clients drawn each time the "+N" box of a node is clicked. */
export const TOPOLOGY_CLIENTS_EXPAND_STEP = 10;

export type ClientSlots = {
  shown: TopologyClient[];
  /** Clients not drawn; with nothing shown (clients not loaded) this is the node's whole client count. */
  more: number;
  /** All clients of an expanded node are drawn: the last box collapses it back to the default. */
  collapsible: boolean;
};

/**
 * Clients drawn beside a node, at most `limit` (raised by expanding the node); falls back to the node's reported
 * client count while its clients aren't loaded.
 */
export function getClientSlots(
  clientCount: number | undefined,
  loaded?: NodeClients,
  limit: number = TOPOLOGY_CLIENTS_PER_NODE,
): ClientSlots {
  const shown = (loaded?.items ?? []).slice(0, limit);
  const total = Math.max(loaded ? loaded.total : clientCount ?? 0, shown.length);
  const more = total - shown.length;
  return { shown, more, collapsible: more === 0 && shown.length > TOPOLOGY_CLIENTS_PER_NODE };
}

/** Number of boxes the slots take: one per shown client, plus one for the "+N" or collapse box. */
export function countClientBoxes(slots: ClientSlots): number {
  return slots.shown.length + (slots.more > 0 || slots.collapsible ? 1 : 0);
}
