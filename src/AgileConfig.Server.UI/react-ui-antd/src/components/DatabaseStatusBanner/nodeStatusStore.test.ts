import { createNodeStatusStore } from './nodeStatusStore';
import type { NodeStatus } from './notice';

const flush = async () => {
  for (let i = 0; i < 5; i += 1) {
    await Promise.resolve();
  }
};

const managementStatus: NodeStatus = { role: 'management', database: 'available', snapshotReady: true };

describe('createNodeStatusStore', (): void => {
  beforeEach(() => {
    jest.useFakeTimers();
  });

  afterEach(() => {
    jest.useRealTimers();
  });

  it('shares one poll between subscribers and stops it with the last one', async (): Promise<void> => {
    const fetchStatus = jest.fn().mockResolvedValue(managementStatus);
    const store = createNodeStatusStore(fetchStatus, 1000);
    const banner = jest.fn();
    const chip = jest.fn();

    const unsubscribeBanner = store.subscribe(banner);
    const unsubscribeChip = store.subscribe(chip);
    await flush();

    expect(fetchStatus).toHaveBeenCalledTimes(1);
    expect(banner).toHaveBeenCalledTimes(1);
    expect(chip).toHaveBeenCalledTimes(1);
    expect(store.getSnapshot()).toEqual({ loaded: true, status: managementStatus });

    jest.advanceTimersByTime(1000);
    await flush();
    expect(fetchStatus).toHaveBeenCalledTimes(2);

    unsubscribeBanner();
    jest.advanceTimersByTime(1000);
    await flush();
    expect(fetchStatus).toHaveBeenCalledTimes(3);

    unsubscribeChip();
    jest.advanceTimersByTime(5000);
    await flush();
    expect(fetchStatus).toHaveBeenCalledTimes(3);
  });

  it('marks the status as loaded but unknown when the request fails', async (): Promise<void> => {
    const store = createNodeStatusStore(jest.fn().mockRejectedValue(new Error('offline')), 1000);
    expect(store.getSnapshot()).toEqual({ loaded: false });

    const unsubscribe = store.subscribe(jest.fn());
    await flush();

    expect(store.getSnapshot()).toEqual({ loaded: true, status: undefined });
    unsubscribe();
  });
});
