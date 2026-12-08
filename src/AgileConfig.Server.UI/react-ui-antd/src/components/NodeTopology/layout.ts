/** Geometry of the node topology SVG: database → management node → service nodes (no database box for sqlite). */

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

export type TopologyOptions = {
  /** False when the database is embedded in the management node (sqlite): no database box or link. */
  database?: boolean;
};

const fmt = (value: number) => String(Math.round(value * 10) / 10);

/** Canvas width for a container `available` pixels wide: 1:1 between the minimum and maximum width. */
export function topologyWidth(available?: number): number {
  if (!available || !Number.isFinite(available)) return TOPOLOGY_WIDTH;
  return Math.min(TOPOLOGY_MAX_WIDTH, Math.max(TOPOLOGY_WIDTH, Math.floor(available)));
}

/** Path from the management node's right edge `from` to a service box at `to` centered at `serviceY`. */
export function serviceLinkPath(centerY: number, serviceY: number, from: number, to: number): string {
  if (Math.abs(serviceY - centerY) < 0.5) {
    return `M${fmt(from)} ${fmt(centerY)} L${fmt(to)} ${fmt(serviceY)}`;
  }
  const bend = (BEND * (to - from)) / SERVICE_GAP;
  return `M${fmt(from)} ${fmt(centerY)} C ${fmt(from + bend)} ${fmt(centerY)}, ${fmt(to - bend)} ${fmt(serviceY)}, ${fmt(to)} ${fmt(serviceY)}`;
}

/**
 * Lays out `serviceCount` serving nodes (the management node counts as one) in one column, centered against the
 * database and management boxes. Without any one placeholder box is laid out in their place.
 *
 * Boxes keep a fixed size so the drawing can be shown 1:1 next to the page text; a wider `width` (clamped by
 * `topologyWidth`) only lengthens the links. Without a database box the management node takes its place at the
 * left edge and the service links span the rest of the width.
 */
export function layoutTopology(
  serviceCount: number,
  width: number = TOPOLOGY_WIDTH,
  { database = true }: TopologyOptions = {},
): TopologyLayout {
  const canvasWidth = topologyWidth(width);
  const extra = canvasWidth - TOPOLOGY_WIDTH;
  const dbGap = DB_GAP + (extra * DB_GAP) / (DB_GAP + SERVICE_GAP);
  const managementX = database ? DB.x + DB.width + dbGap : DB.x;
  const managementRight = managementX + MANAGEMENT.width;
  const serviceX = canvasWidth - DB.x - SERVICE.width;
  const count = Math.max(1, Math.floor(serviceCount));
  const compact = serviceCount > TOPOLOGY_COMPACT_AFTER;
  const { height: boxHeight, gap } = compact ? COMPACT : REGULAR;
  const columnHeight = count * boxHeight + (count - 1) * gap;
  const height = Math.max(TOPOLOGY_MIN_HEIGHT, columnHeight + PADDING * 2);
  const centerY = height / 2;
  const top = (height - columnHeight) / 2;

  const services = Array.from({ length: count }, (_, index) => ({
    x: serviceX,
    y: top + index * (boxHeight + gap),
    width: SERVICE.width,
    height: boxHeight,
  }));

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
    serviceLinks: services.map((box) => serviceLinkPath(centerY, box.y + box.height / 2, managementRight, serviceX)),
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
