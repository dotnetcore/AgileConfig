import { layoutTopology, pillWidth, TOPOLOGY_MIN_HEIGHT, truncate } from './layout';

describe('pillWidth', () => {
  it('gives wide glyphs more room than latin text of the same length', () => {
    expect(pillWidth('管理节点')).toBe(60);
    expect(pillWidth('Management')).toBeGreaterThan(pillWidth('管理节点'));
    expect(pillWidth('Management')).toBe(82);
  });
});

describe('layoutTopology', () => {
  it('matches the design for three service nodes', () => {
    const layout = layoutTopology(3);
    expect(layout.height).toBe(300);
    expect(layout.compact).toBe(false);
    expect(layout.db).toEqual({ x: 16, y: 118, width: 150, height: 64 });
    expect(layout.management).toEqual({ x: 236, y: 114, width: 220, height: 72 });
    expect(layout.services.map((box) => box.y)).toEqual([18, 118, 218]);
    expect(layout.dbLink).toBe('M166 150 L236 150');
    expect(layout.serviceLinks).toEqual([
      'M456 150 C 500 150, 502 50, 546 50',
      'M456 150 L546 150',
      'M456 150 C 500 150, 502 250, 546 250',
    ]);
  });

  it('lays out one placeholder box when there is no serving node', () => {
    const layout = layoutTopology(0);
    expect(layout.height).toBe(TOPOLOGY_MIN_HEIGHT);
    expect(layout.services).toHaveLength(1);
    expect(layout.serviceLinks).toEqual(['M456 150 L546 150']);
  });

  it('lays out a lone management node as one regular box on a straight link', () => {
    const layout = layoutTopology(1);
    expect(layout.compact).toBe(false);
    expect(layout.services).toEqual([{ x: 546, y: 118, width: 218, height: 64 }]);
    expect(layout.serviceLinks).toEqual(['M456 150 L546 150']);
  });

  it('centers the service column and keeps boxes inside the canvas', () => {
    for (const count of [1, 2, 4, 5, 12]) {
      const layout = layoutTopology(count);
      const first = layout.services[0];
      const last = layout.services[layout.services.length - 1];
      expect(first.y).toBeGreaterThanOrEqual(18);
      expect(last.y + last.height).toBeLessThanOrEqual(layout.height - 18);
      expect(first.y + (last.y + last.height) - layout.height).toBeCloseTo(0);
      expect(layout.management.y + layout.management.height / 2).toBe(layout.centerY);
    }
  });

  it('grows past the minimum height and switches to compact boxes above four serving nodes', () => {
    const four = layoutTopology(4);
    expect(four.compact).toBe(false);
    expect(four.height).toBe(4 * 64 + 3 * 36 + 36);

    // Four service nodes plus the management node are five serving nodes.
    expect(layoutTopology(1 + 4).compact).toBe(true);

    const twelve = layoutTopology(12);
    expect(twelve.compact).toBe(true);
    expect(twelve.services[0].height).toBe(44);
    expect(twelve.height).toBe(12 * 44 + 11 * 12 + 36);
  });
});

describe('truncate', () => {
  it('keeps short text and cuts long text with an ellipsis', () => {
    expect(truncate('node1', 14)).toBe('node1');
    expect(truncate('a-very-long-service-node-id', 14)).toBe('a-very-long-s…');
    expect(truncate('a-very-long-service-node-id', 14)).toHaveLength(14);
  });
});
