import request from '@/utils/request';
import type { NodeStatus } from '@/components/DatabaseStatusBanner/notice';

export async function sys(): Promise<any> {
  return request('Home/sys');
}

/** Same as `sys` but silent on failure; used for the version shown on the login frame. */
export async function appInfo(): Promise<{ appVer?: string } | undefined> {
  return request('Home/sys', { errorHandler: () => undefined });
}

/** Anonymous and database-free, so it answers while management APIs return 503. */
export async function status(): Promise<NodeStatus | undefined> {
  return request('health/status', { errorHandler: () => undefined });
}