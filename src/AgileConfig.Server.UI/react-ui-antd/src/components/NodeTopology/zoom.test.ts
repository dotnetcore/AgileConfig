import { IDENTITY_VIEW, MAX_ZOOM, MIN_ZOOM, zoomAt } from './zoom';

describe('zoomAt', () => {
  it('keeps the zoom point in place', () => {
    const view = zoomAt(IDENTITY_VIEW, 2, 100, 50);
    expect(view).toEqual({ k: 2, x: -100, y: -50 });
    // The point (100, 50) of the drawing is still drawn at (100, 50).
    expect(100 * view.k + view.x).toBe(100);
    expect(zoomAt(view, 0.5, 100, 50)).toEqual(IDENTITY_VIEW);
  });

  it('clamps the zoom range', () => {
    expect(zoomAt(IDENTITY_VIEW, 100, 0, 0).k).toBe(MAX_ZOOM);
    expect(zoomAt(IDENTITY_VIEW, 0.01, 0, 0).k).toBe(MIN_ZOOM);
    const max = { k: MAX_ZOOM, x: 3, y: 4 };
    expect(zoomAt(max, 2, 10, 10)).toBe(max);
  });
});
