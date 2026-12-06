/** Geometry of the node topology SVG: database → management node → service nodes. */

export type Box = { x: number; y: number; width: number; height: number };

export type TopologyLayout = {
  width: number;
  height: number;
  /** Vertical center of the database and management boxes. */
  centerY: number;
  /** True when service boxes use the single-line compact form. */
  compact: boolean;
  db: Box;
  management: Box;
  dbLink: string;
  /** One box per serving node (the management node first, then the service nodes), or one placeholder without any. */
  services: Box[];
  serviceLinks: string[];
};

export const TOPOLOGY_WIDTH = 780;
export const TOPOLOGY_MIN_HEIGHT = 300;
/** Above this many serving nodes (management node included) the boxes switch to the compact form. */
export const TOPOLOGY_COMPACT_AFTER = 4;

const DB = { x: 16, width: 150, height: 64 };
const MANAGEMENT = { x: 236, width: 220, height: 112 };
const SERVICE = { x: 546, width: 218 };
const REGULAR = { height: 64, gap: 36 };
const COMPACT = { height: 44, gap: 12 };
const PADDING = 18;

const fmt = (value: number) => String(Math.round(value * 10) / 10);

/** Path from the management node's right edge to a service box centered at `serviceY`. */
export function serviceLinkPath(centerY: number, serviceY: number): string {
  const from = MANAGEMENT.x + MANAGEMENT.width;
  const to = SERVICE.x;
  if (Math.abs(serviceY - centerY) < 0.5) {
    return `M${from} ${fmt(centerY)} L${to} ${fmt(serviceY)}`;
  }
  return `M${from} ${fmt(centerY)} C ${from + 44} ${fmt(centerY)}, ${to - 44} ${fmt(serviceY)}, ${to} ${fmt(serviceY)}`;
}

/**
 * Lays out `serviceCount` serving nodes (the management node counts as one) in one column, centered against the
 * database and management boxes. Without any one placeholder box is laid out in their place.
 */
export function layoutTopology(serviceCount: number): TopologyLayout {
  const count = Math.max(1, Math.floor(serviceCount));
  const compact = serviceCount > TOPOLOGY_COMPACT_AFTER;
  const { height: boxHeight, gap } = compact ? COMPACT : REGULAR;
  const columnHeight = count * boxHeight + (count - 1) * gap;
  const height = Math.max(TOPOLOGY_MIN_HEIGHT, columnHeight + PADDING * 2);
  const centerY = height / 2;
  const top = (height - columnHeight) / 2;

  const services = Array.from({ length: count }, (_, index) => ({
    x: SERVICE.x,
    y: top + index * (boxHeight + gap),
    width: SERVICE.width,
    height: boxHeight,
  }));

  return {
    width: TOPOLOGY_WIDTH,
    height,
    centerY,
    compact,
    db: { x: DB.x, y: centerY - DB.height / 2, width: DB.width, height: DB.height },
    management: {
      x: MANAGEMENT.x,
      y: centerY - MANAGEMENT.height / 2,
      width: MANAGEMENT.width,
      height: MANAGEMENT.height,
    },
    dbLink: `M${DB.x + DB.width} ${fmt(centerY)} L${MANAGEMENT.x} ${fmt(centerY)}`,
    services,
    serviceLinks: services.map((box) => serviceLinkPath(centerY, box.y + box.height / 2)),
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
