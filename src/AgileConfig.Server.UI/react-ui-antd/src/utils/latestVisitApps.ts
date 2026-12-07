import { hashString } from './envColor';

const STORAGE_KEY = 'latset_visit_apps';
const MAX_VISIT_APPS = 4;

export type VisitApp = {
  appId: string;
  appName: string;
  /** Epoch milliseconds of the last visit; missing on entries saved by older versions. */
  visitedAt?: number;
};

/** Puts the app first in the list, removing an older entry of it and keeping at most four apps. */
export function addVisitApp(list: VisitApp[], appId: string, appName: string, now: number): VisitApp[] {
  const rest = list.filter((x) => x.appId !== appId);
  return [{ appId, appName, visitedAt: now }, ...rest].slice(0, MAX_VISIT_APPS);
}

export function getVisitApps(): VisitApp[] {
  try {
    const value = JSON.parse(localStorage.getItem(STORAGE_KEY) || '[]');
    return Array.isArray(value) ? value.filter((x) => x && x.appId) : [];
  } catch {
    return [];
  }
}

export function saveVisitApp(appId: string, appName: string) {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(addVisitApp(getVisitApps(), appId, appName, Date.now())));
}

const AVATAR_COLORS = ['#722ed1', '#2f54eb', '#0e9f9f', '#c41d7f', '#d46b08', '#5b8c00'];

/** Stable avatar color of an app. */
export function getAppAvatarColor(appId: string): string {
  return AVATAR_COLORS[hashString(appId) % AVATAR_COLORS.length];
}