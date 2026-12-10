import {
  layoutTopology,
  pillWidth,
  TOPOLOGY_CLIENT_COLUMN,
  TOPOLOGY_MAX_WIDTH,
  TOPOLOGY_MIN_HEIGHT,
  TOPOLOGY_WIDTH,
  topologyWidth,
  truncate,
} from './layout';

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

describe('topologyWidth', () => {
  it('follows the container between the minimum and maximum width', () => {
    expect(topologyWidth(undefined)).toBe(TOPOLOGY_WIDTH);
    expect(topologyWidth(0)).toBe(TOPOLOGY_WIDTH);
    expect(topologyWidth(500)).toBe(TOPOLOGY_WIDTH);
    expect(topologyWidth(1000.7)).toBe(1000);
    expect(topologyWidth(2400)).toBe(TOPOLOGY_MAX_WIDTH);
  });
});

describe('layoutTopology on a wider canvas', () => {
  it('keeps box sizes and lengthens the links', () => {
    const narrow = layoutTopology(3);
    const wide = layoutTopology(3, 1100);
    expect(wide.width).toBe(1100);
    expect(wide.height).toBe(narrow.height);
    expect(wide.db).toEqual(narrow.db);
    expect(wide.management).toEqual({ ...narrow.management, x: 376 });
    expect(wide.services.map(({ x, width, height }) => ({ x, width, height }))).toEqual(
      narrow.services.map(({ width, height }) => ({ x: 866, width, height })),
    );
    expect(wide.dbLink).toBe('M166 150 L376 150');
    expect(wide.serviceLinks).toEqual([
      'M596 150 C 728 150, 734 50, 866 50',
      'M596 150 L866 150',
      'M596 150 C 728 150, 734 250, 866 250',
    ]);
  });

  it('caps the canvas at the maximum width with the service column on its right edge', () => {
    const layout = layoutTopology(2, 3000);
    expect(layout.width).toBe(TOPOLOGY_MAX_WIDTH);
    const box = layout.services[0];
    expect(box.x + box.width).toBe(TOPOLOGY_MAX_WIDTH - 16);
    expect(layout.management.x).toBeGreaterThan(16 + 150);
    expect(layout.management.x + layout.management.width).toBeLessThan(box.x);
  });
});

describe('layoutTopology without a database box (sqlite)', () => {
  it('drops the database box and link and moves the management node to the left edge', () => {
    const layout = layoutTopology(3, TOPOLOGY_WIDTH, { database: false });
    const withDb = layoutTopology(3);
    expect(layout.db).toBeUndefined();
    expect(layout.dbLink).toBeUndefined();
    expect(layout.width).toBe(TOPOLOGY_WIDTH);
    expect(layout.height).toBe(withDb.height);
    expect(layout.management).toEqual({ ...withDb.management, x: 16 });
    expect(layout.services).toEqual(withDb.services);
    expect(layout.serviceLinks).toEqual([
      'M236 150 C 387.6 150, 394.4 50, 546 50',
      'M236 150 L546 150',
      'M236 150 C 387.6 150, 394.4 250, 546 250',
    ]);
  });

  it('keeps the width rules: minimum width below it, 1:1 in between, capped above', () => {
    expect(layoutTopology(2, 500, { database: false }).width).toBe(TOPOLOGY_WIDTH);
    const wide = layoutTopology(2, 1100, { database: false });
    expect(wide.width).toBe(1100);
    expect(wide.management.x).toBe(16);
    expect(wide.services[0].x).toBe(1100 - 16 - 218);

    const capped = layoutTopology(6, 3000, { database: false });
    expect(capped.width).toBe(TOPOLOGY_MAX_WIDTH);
    expect(capped.compact).toBe(true);
    expect(capped.services[0].x + capped.services[0].width).toBe(TOPOLOGY_MAX_WIDTH - 16);
    expect(capped.serviceLinks.every((link) => link.startsWith('M236 '))).toBe(true);
  });
});

describe('layoutTopology with clients', () => {
  it('keeps the layout without a client column when no node has a client box', () => {
    const { clients, clientLinks, ...layout } = layoutTopology(3, 1100, { clients: [0, 0, 0] });
    const { clients: _c, clientLinks: _l, ...plain } = layoutTopology(3, 1100);
    expect(layout).toEqual(plain);
    expect(clients).toEqual([[], [], []]);
    expect(clientLinks).toEqual([[], [], []]);
  });

  it('adds a client column on the right and stacks client boxes beside their node', () => {
    const layout = layoutTopology(2, TOPOLOGY_WIDTH, { clients: [4, 0] });
    expect(layout.width).toBe(TOPOLOGY_WIDTH + TOPOLOGY_CLIENT_COLUMN);
    // The node with four client boxes takes the height of the stack and is centered against it.
    expect(layout.height).toBe(18 + 184 + 36 + 64 + 18);
    expect(layout.services.map((box) => ({ x: box.x, y: box.y }))).toEqual([
      { x: 546, y: 78 },
      { x: 546, y: 238 },
    ]);
    expect(layout.clients[0].map((box) => box.y)).toEqual([18, 66, 114, 162]);
    expect(
      layout.clients[0].every((box) => box.x === 820 && box.x + box.width === layout.width - 16),
    ).toBe(true);
    expect(layout.clients[1]).toEqual([]);
    expect(layout.clientLinks[0][0]).toBe('M764 110 C 791.4 110, 792.6 38, 820 38');
    expect(layout.clientLinks[1]).toEqual([]);
  });

  it('widens the canvas bounds by the client column', () => {
    expect(layoutTopology(1, 3000, { clients: [1] }).width).toBe(
      TOPOLOGY_MAX_WIDTH + TOPOLOGY_CLIENT_COLUMN,
    );
    const wide = layoutTopology(1, 1200, { clients: [1], database: false });
    expect(wide.width).toBe(1200);
    expect(wide.management.x).toBe(16);
    expect(wide.services[0].x + wide.services[0].width).toBeLessThan(wide.clients[0][0].x);
  });

  it('ignores clients without serving nodes', () => {
    const layout = layoutTopology(0, TOPOLOGY_WIDTH, { clients: [3] });
    expect(layout.width).toBe(TOPOLOGY_WIDTH);
    expect(layout.clients).toEqual([[]]);
  });
});

describe('truncate', () => {
  it('keeps short text and cuts long text with an ellipsis', () => {
    expect(truncate('node1', 14)).toBe('node1');
    expect(truncate('a-very-long-service-node-id', 14)).toBe('a-very-long-s…');
    expect(truncate('a-very-long-service-node-id', 14)).toHaveLength(14);
  });
});
