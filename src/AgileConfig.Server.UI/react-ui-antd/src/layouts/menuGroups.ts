import type { MenuDataItem } from '@ant-design/pro-components';

/** Side menu sections, in display order; titles come from `menu.group.<key>`. */
export const MENU_GROUPS = ['overview', 'config', 'runtime', 'system'] as const;

export type MenuGroupKey = (typeof MENU_GROUPS)[number];

const GROUP_PATH_PREFIX = '/__group/';

type RouteEntry = {
  name?: string;
  locale?: string | false;
  icon?: unknown;
  group?: string;
  [key: string]: unknown;
};

export const isMenuGroup = (item: MenuDataItem): boolean =>
  typeof item.path === 'string' && item.path.startsWith(GROUP_PATH_PREFIX);

/**
 * Nests the flat layout routes under one parent per menu group, which ProLayout renders as
 * group titles when `menu.type` is `group`. Routing itself stays flat; group parents use a
 * path that never matches a URL. Children get an explicit locale because ProLayout would
 * otherwise prefix their locale with the parent's one.
 */
export function groupMenuRoutes<T extends RouteEntry>(
  routes: T[],
  mapIcon: (icon: unknown) => unknown = (icon) => icon,
): RouteEntry[] {
  const toMenuRoute = (route: T): RouteEntry => ({
    ...route,
    icon: route.icon ? mapIcon(route.icon) : undefined,
    locale: route.locale ?? (route.name ? `menu.${route.name}` : undefined),
  });

  const grouped = MENU_GROUPS.map((key) => ({
    path: `${GROUP_PATH_PREFIX}${key}`,
    key: `menu-group-${key}`,
    name: `group.${key}`,
    locale: `menu.group.${key}`,
    routes: routes.filter((route) => route.group === key).map(toMenuRoute),
  })).filter((group) => group.routes.length > 0);

  const ungrouped = routes
    .filter((route) => !route.group || !(MENU_GROUPS as readonly string[]).includes(route.group))
    .map(toMenuRoute);

  return [...grouped, ...ungrouped];
}

/** Drops group sections left without a visible entry after permission filtering. */
export function pruneEmptyGroups(menuData: (MenuDataItem | null | undefined)[]): MenuDataItem[] {
  return menuData
    .filter((item): item is MenuDataItem => !!item)
    .map((item) =>
      isMenuGroup(item)
        ? { ...item, children: (item.children || []).filter((child): child is MenuDataItem => !!child) }
        : item,
    )
    .filter((item) => !isMenuGroup(item) || (item.children || []).some((child) => !child.hideInMenu));
}
