import type { MenuDataItem } from '@ant-design/pro-components';
import { groupMenuRoutes, pruneEmptyGroups } from './menuGroups';

describe('groupMenuRoutes', (): void => {
  it('nests routes under their group in display order and keeps their own locale', (): void => {
    const menu = groupMenuRoutes(
      [
        { path: '/node', name: 'list.node-list', icon: 'Cluster', group: 'runtime' },
        { path: '/home', name: 'home', icon: 'Home', group: 'overview' },
        { path: '/app/config/:app_id/:app_name', name: 'list.config-list', hideInMenu: true, group: 'config' },
        { path: '/app', name: 'list.app-list', icon: 'App', group: 'config' },
        { path: '/', redirect: '/home' },
      ],
      (icon) => `icon:${icon}`,
    );

    expect(menu.map((item) => item.path)).toEqual([
      '/__group/overview',
      '/__group/config',
      '/__group/runtime',
      '/',
    ]);
    expect(menu[1]).toMatchObject({ key: 'menu-group-config', name: 'group.config', locale: 'menu.group.config' });
    expect(menu[1].routes).toEqual([
      expect.objectContaining({ path: '/app/config/:app_id/:app_name', locale: 'menu.list.config-list', icon: undefined }),
      expect.objectContaining({ path: '/app', locale: 'menu.list.app-list', icon: 'icon:App' }),
    ]);
  });
});

describe('pruneEmptyGroups', (): void => {
  it('drops groups whose entries were all filtered out or hidden', (): void => {
    const menu: (MenuDataItem | null)[] = [
      { path: '/__group/overview', children: [{ path: '/home', name: 'home' }] },
      { path: '/__group/config', children: [{ path: '/app/config', hideInMenu: true }] },
      { path: '/__group/system', children: [] },
      null,
      { path: '/elsewhere', name: 'elsewhere' },
    ];

    expect(pruneEmptyGroups(menu).map((item) => item.path)).toEqual(['/__group/overview', '/elsewhere']);
  });
});
