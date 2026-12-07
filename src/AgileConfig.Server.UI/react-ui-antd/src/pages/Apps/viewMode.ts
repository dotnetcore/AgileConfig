import type { AppListItem } from './data';

const viewModeStorageKey = 'agileconfig.apps.view';

/** How the app page shows apps; cards are the default. */
export type AppViewMode = 'card' | 'list';

export const parseAppViewMode = (value: string | null | undefined): AppViewMode =>
  value === 'list' ? 'list' : 'card';

export const getStoredAppViewMode = (): AppViewMode => {
  try {
    return parseAppViewMode(window.localStorage.getItem(viewModeStorageKey));
  } catch {
    return 'card';
  }
};

export const storeAppViewMode = (mode: AppViewMode): void => {
  try {
    window.localStorage.setItem(viewModeStorageKey, mode);
  } catch {
    // Storage can be unavailable in private or restricted browsing contexts.
  }
};

export type AppSection = {
  key: string;
  /** Group name; empty for apps without a group. */
  group: string;
  apps: AppListItem[];
};

/**
 * Splits the grouped search result into one section per app group. The grouped search returns the
 * first app of each group with the other apps of that group as its children. Rows of the same group
 * are merged, so a flat (not yet regrouped) result also yields one section per group.
 */
export const buildAppSections = (rows: AppListItem[]): AppSection[] => {
  const sections = new Map<string, AppSection>();
  rows.forEach((row) => {
    const group = row.group ?? '';
    let section = sections.get(group);
    if (!section) {
      section = { key: group, group, apps: [] };
      sections.set(group, section);
    }
    section.apps.push(row, ...(row.children ?? []));
  });
  return [...sections.values()];
};
