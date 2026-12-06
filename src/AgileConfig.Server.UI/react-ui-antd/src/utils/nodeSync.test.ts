import type { NodeItem } from '@/pages/Nodes/data';
import { getNodeSyncState, getServingNodes, summarizeNodes } from './nodeSync';

const node = (item: Partial<NodeItem>): NodeItem => ({
  id: 'node',
  role: 'service',
  clientCount: 0,
  online: true,
  ...item,
});

describe('getNodeSyncState', () => {
  it('is synced when the service node serves the management snapshot', () => {
    expect(getNodeSyncState(node({ snapshotVersion: 'abc' }), 'abc')).toBe('synced');
  });

  it('is behind when the versions differ or the service node has not reported one', () => {
    expect(getNodeSyncState(node({ snapshotVersion: 'old' }), 'abc')).toBe('behind');
    expect(getNodeSyncState(node({}), 'abc')).toBe('behind');
  });

  it('is behind when the management node has no snapshot yet', () => {
    expect(getNodeSyncState(node({}), undefined)).toBe('behind');
  });

  it('is offline when the node is not online, whatever its version', () => {
    expect(getNodeSyncState(node({ snapshotVersion: 'abc', online: false }), 'abc')).toBe('offline');
  });

  it('treats the online management node as the source', () => {
    expect(getNodeSyncState(node({ role: 'management', snapshotVersion: 'x' }), 'abc')).toBe('synced');
  });
});

describe('getServingNodes', () => {
  it('puts the management node first, then the service nodes in their order', () => {
    const serving = getServingNodes([
      node({ id: 'a' }),
      node({ id: 'm', role: 'management' }),
      node({ id: 'b' }),
    ]);
    expect(serving.map((x) => x.id)).toEqual(['m', 'a', 'b']);
  });

  it('lists only the service nodes when there is no management node', () => {
    expect(getServingNodes([node({ id: 'a' })]).map((x) => x.id)).toEqual(['a']);
  });
});

describe('summarizeNodes', () => {
  it('counts the management node as a synced serving node', () => {
    const summary = summarizeNodes([
      node({ id: 'm', role: 'management', snapshotVersion: 'abc' }),
      node({ id: 'a', snapshotVersion: 'abc' }),
      node({ id: 'b', snapshotVersion: 'old' }),
      node({ id: 'c', snapshotVersion: 'abc', online: false }),
    ]);
    expect(summary.management?.id).toBe('m');
    expect(summary.serving.map((x) => x.id)).toEqual(['m', 'a', 'b', 'c']);
    expect(summary).toMatchObject({
      total: 4,
      online: 3,
      synced: 2,
    });
  });

  it('reports a lone management node as 1 of 1 synced', () => {
    expect(summarizeNodes([node({ id: 'm', role: 'management', snapshotVersion: 'abc' })])).toMatchObject({
      total: 1,
      synced: 1,
    });
  });

  it('handles an empty list', () => {
    expect(summarizeNodes([])).toMatchObject({ total: 0, online: 0, synced: 0, serving: [] });
  });
});
