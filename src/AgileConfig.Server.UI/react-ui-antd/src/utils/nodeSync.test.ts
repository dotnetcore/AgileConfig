import type { NodeItem } from '@/pages/Nodes/data';
import { getNodeSyncState, summarizeNodes } from './nodeSync';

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

describe('summarizeNodes', () => {
  it('counts the service nodes by state against the management version', () => {
    const summary = summarizeNodes([
      node({ id: 'm', role: 'management', snapshotVersion: 'abc' }),
      node({ id: 'a', snapshotVersion: 'abc' }),
      node({ id: 'b', snapshotVersion: 'old' }),
      node({ id: 'c', snapshotVersion: 'abc', online: false }),
    ]);
    expect(summary.management?.id).toBe('m');
    expect(summary.services.map((x) => x.id)).toEqual(['a', 'b', 'c']);
    expect(summary).toMatchObject({
      total: 4,
      online: 3,
      serviceSynced: 1,
      serviceBehind: 1,
      serviceOffline: 1,
    });
  });

  it('handles an empty list', () => {
    expect(summarizeNodes([])).toMatchObject({ total: 0, online: 0, serviceSynced: 0, services: [] });
  });
});
