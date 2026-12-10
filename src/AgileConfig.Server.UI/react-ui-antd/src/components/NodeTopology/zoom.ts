/** Zoom and pan of the topology drawing: `translate(x y) scale(k)` in SVG user units. */
export type ZoomView = { k: number; x: number; y: number };

export const IDENTITY_VIEW: ZoomView = { k: 1, x: 0, y: 0 };
export const MIN_ZOOM = 0.5;
export const MAX_ZOOM = 3;
/** Zoom factor of one zoom button click. */
export const ZOOM_STEP = 1.25;

/** Zooms `view` by `factor`, clamped to the zoom range, keeping the point (`px`, `py`) under the same spot. */
export function zoomAt(view: ZoomView, factor: number, px: number, py: number): ZoomView {
  const k = Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, view.k * factor));
  if (k === view.k) return view;
  const ratio = k / view.k;
  return { k, x: px - (px - view.x) * ratio, y: py - (py - view.y) * ratio };
}

export function panBy(view: ZoomView, dx: number, dy: number): ZoomView {
  return { ...view, x: view.x + dx, y: view.y + dy };
}

export function isIdentity(view: ZoomView): boolean {
  return view.k === 1 && view.x === 0 && view.y === 0;
}
