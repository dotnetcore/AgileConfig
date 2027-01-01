/**
 * Geometry of the node topology SVG: database → management node → service nodes → their clients (no database box
 * for sqlite, no client column without clients).
 */

export type Box = { x: number; y: number; width: number; height: number };

export type TopologyLayout = {
  width: number;
  height: number;
  /** Vertical center of the database and management boxes. */
  centerY: number;
  /** True when service boxes use the single-line compact form. */
  compact: boolean;
  /** Absent when the database is embedded in the management node (sqlite). */
  db?: Box;
  management: Box;
  dbLink?: string;
  /** One box per serving node (the management node first, then the service nodes), or one placeholder without any. */
  services: Box[];
  serviceLinks: string[];
  /** Client boxes beside each serving node, in the order of `services`; empty lists without a client column. */
  clients: Box[][];
  clientLinks: string[][];
};

/** Narrowest canvas; a narrower container scales the whole drawing down. */
export const TOPOLOGY_WIDTH = 780;
/** Widest canvas; a wider container centers it so the links don't stretch across a wide screen. */
export const TOPOLOGY_MAX_WIDTH = 1200;
export const TOPOLOGY_MIN_HEIGHT = 300;
/** Above this many serving nodes (management node included) the boxes switch to the compact form. */
export const TOPOLOGY_COMPACT_AFTER = 4;

const DB = { x: 16, width: 150, height: 64 };
const MANAGEMENT = { width: 220, height: 72 };
const SERVICE = { width: 218 };
/** Link lengths at the narrowest canvas; extra width is shared between them in this ratio. */
const DB_GAP = 70;
const SERVICE_GAP = 90;
/** Horizontal reach of a curved service link's control points at SERVICE_GAP; it scales with the gap. */
const BEND = 44;
const REGULAR = { height: 64, gap: 36 };
const COMPACT = { height: 44, gap: 12 };
const PADDING = 18;
const CLIENT = { width: 168, height: 40, gap: 8 };
const CLIENT_GAP = 56;
/** Width the client column adds to the minimum and maximum canvas width. */
export const TOPOLOGY_CLIENT_COLUMN = CLIENT_GAP + CLIENT.width;

export type TopologyOptions = {
  /** False when the database is embedded in the management node (sqlite): no database box or link. */
  database?: boolean;
  /** Number of client boxes beside each serving node; any box adds a client column on the right. */
  clients?: number[];
};

const fmt = (value: number) => String(Math.round(value * 10) / 10);

/** Canvas width for a container `available` pixels wide: 1:1 between the minimum and maximum width. */
export function topologyWidth(
  available?: number,
  min: number = TOPOLOGY_WIDTH,
  max: number = TOPOLOGY_MAX_WIDTH,
): number {
  if (!available || !Number.isFinite(available)) return min;
  return Math.min(max, Math.max(min, Math.floor(available)));
}

/** Path from a box's right edge `from` at `centerY` to the left edge `to` of a box centered at `serviceY`. */
export function serviceLinkPath(
  centerY: number,
  serviceY: number,
  from: number,
  to: number,
): string {
  if (Math.abs(serviceY - centerY) < 0.5) {
    return `M${fmt(from)} ${fmt(centerY)} L${fmt(to)} ${fmt(serviceY)}`;
  }
  const bend = (BEND * (to - from)) / SERVICE_GAP;
  return `M${fmt(from)} ${fmt(centerY)} C ${fmt(from + bend)} ${fmt(centerY)}, ${fmt(
    to - bend,
  )} ${fmt(serviceY)}, ${fmt(to)} ${fmt(serviceY)}`;
}

/**
 * Lays out `serviceCount` serving nodes (the management node counts as one) in one column, centered against the
 * database and management boxes. Without any one placeholder box is laid out in their place.
 *
 * Boxes keep a fixed size so the drawing can be shown 1:1 next to the page text; a wider `width` (clamped by
 * `topologyWidth`) only lengthens the links. Without a database box the management node takes its place at the
 * left edge and the service links span the rest of the width.
 *
 * With `clients`, each serving node gets a stack of client boxes in a column on the right; a node whose stack is
 * taller than its box takes the height of the stack, with its box centered against it.
 */
export function layoutTopology(
  serviceCount: number,
  width: number = TOPOLOGY_WIDTH,
  { database = true, clients = [] }: TopologyOptions = {},
): TopologyLayout {
  const count = Math.max(1, Math.floor(serviceCount));
  const clientCounts = Array.from({ length: count }, (_, index) =>
    serviceCount >= 1 ? Math.max(0, Math.floor(clients[index] ?? 0)) : 0,
  );
  const hasClients = clientCounts.some((value) => value > 0);
  const column = hasClients ? TOPOLOGY_CLIENT_COLUMN : 0;
  const canvasWidth = topologyWidth(width, TOPOLOGY_WIDTH + column, TOPOLOGY_MAX_WIDTH + column);
  const extra = canvasWidth - TOPOLOGY_WIDTH - column;
  const share = DB_GAP + SERVICE_GAP + (hasClients ? CLIENT_GAP : 0);
  const dbGap = DB_GAP + (extra * DB_GAP) / share;
  const clientGap = CLIENT_GAP + (extra * CLIENT_GAP) / share;
  const managementX = database ? DB.x + DB.width + dbGap : DB.x;
  const managementRight = managementX + MANAGEMENT.width;
  const clientX = canvasWidth - DB.x - CLIENT.width;
  const serviceX = hasClients
    ? clientX - clientGap - SERVICE.width
    : canvasWidth - DB.x - SERVICE.width;
  const compact = serviceCount > TOPOLOGY_COMPACT_AFTER;
  const { height: boxHeight, gap } = compact ? COMPACT : REGULAR;
  const stackHeights = clientCounts.map((value) =>
    value > 0 ? value * CLIENT.height + (value - 1) * CLIENT.gap : 0,
  );
  const groupHeights = stackHeights.map((value) => Math.max(boxHeight, value));
  const columnHeight = groupHeights.reduce((sum, value) => sum + value, 0) + (count - 1) * gap;
  const height = Math.max(TOPOLOGY_MIN_HEIGHT, columnHeight + PADDING * 2);
  const centerY = height / 2;

  const services: Box[] = [];
  const clientBoxes: Box[][] = [];
  const clientLinks: string[][] = [];
  let groupTop = (height - columnHeight) / 2;
  groupHeights.forEach((groupHeight, index) => {
    const box = {
      x: serviceX,
      y: groupTop + (groupHeight - boxHeight) / 2,
      width: SERVICE.width,
      height: boxHeight,
    };
    const stackTop = groupTop + (groupHeight - stackHeights[index]) / 2;
    const stack = Array.from({ length: clientCounts[index] }, (_, slot) => ({
      x: clientX,
      y: stackTop + slot * (CLIENT.height + CLIENT.gap),
      width: CLIENT.width,
      height: CLIENT.height,
    }));
    services.push(box);
    clientBoxes.push(stack);
    clientLinks.push(
      stack.map((client) =>
        serviceLinkPath(
          box.y + boxHeight / 2,
          client.y + CLIENT.height / 2,
          serviceX + SERVICE.width,
          clientX,
        ),
      ),
    );
    groupTop += groupHeight + gap;
  });

  return {
    width: canvasWidth,
    height,
    centerY,
    compact,
    ...(database && {
      db: { x: DB.x, y: centerY - DB.height / 2, width: DB.width, height: DB.height },
      dbLink: `M${DB.x + DB.width} ${fmt(centerY)} L${fmt(managementX)} ${fmt(centerY)}`,
    }),
    management: {
      x: managementX,
      y: centerY - MANAGEMENT.height / 2,
      width: MANAGEMENT.width,
      height: MANAGEMENT.height,
    },
    services,
    serviceLinks: services.map((box) =>
      serviceLinkPath(centerY, box.y + box.height / 2, managementRight, serviceX),
    ),
    clients: clientBoxes,
    clientLinks,
  };
}

/** Shortens `text` to at most `max` characters, ending with an ellipsis when cut. */
export function truncate(text: string, max: number): string {
  return text.length > max ? `${text.slice(0, Math.max(1, max - 1))}…` : text;
}

/** Estimated width of an 11px semibold pill label: wide (CJK) glyphs ~11px, others ~6.6px, plus padding. */
export function pillWidth(text: string): number {
  let width = 0;
  for (const char of text) {
    width += /[\u2E80-\uFFEF]/.test(char) ? 11 : 6.6;
  }
  return Math.ceil(width) + 16;
}
