import { addVisitApp, getAppAvatarColor } from './latestVisitApps';

describe('addVisitApp', () => {
  it('puts the visited app first with its visit time', () => {
    const list = addVisitApp([{ appId: 'a', appName: 'A', visitedAt: 1 }], 'b', 'B', 5);
    expect(list).toEqual([
      { appId: 'b', appName: 'B', visitedAt: 5 },
      { appId: 'a', appName: 'A', visitedAt: 1 },
    ]);
  });

  it('moves a revisited app to the front without duplicating it', () => {
    const list = addVisitApp(
      [
        { appId: 'a', appName: 'A' },
        { appId: 'b', appName: 'B' },
      ],
      'b',
      'B2',
      9,
    );
    expect(list.map((x) => x.appId)).toEqual(['b', 'a']);
    expect(list[0]).toEqual({ appId: 'b', appName: 'B2', visitedAt: 9 });
  });

  it('keeps the four most recent apps', () => {
    const list = ['a', 'b', 'c', 'd'].map((appId) => ({ appId, appName: appId }));
    expect(addVisitApp(list, 'e', 'e', 1).map((x) => x.appId)).toEqual(['e', 'a', 'b', 'c']);
  });
});

describe('getAppAvatarColor', () => {
  it('is stable for an app', () => {
    expect(getAppAvatarColor('order-service')).toBe(getAppAvatarColor('order-service'));
  });
});