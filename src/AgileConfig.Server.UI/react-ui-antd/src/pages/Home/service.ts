import request from '@/utils/request';

export async function queryAppcount() {
  return request('report/appcount');
}
export async function queryConfigcount() {
  return request('report/configcount');
}
export async function queryNodecount() {
  return request('report/nodecount');
}
export async function queryServerNodeStatus() {
  return request('report/RemoteNodesStatus');
}
export async function queryServiceCount() {
  return request('report/serviceCount');
}
/** The first `pageSize` clients of one node and its client total. */
export async function queryNodeClients(nodeId: string, pageSize: number) {
  return request('report/SearchServerNodeClients', {
    params: { nodeId, current: 1, pageSize },
  });
}
export async function queryRecentPublishes(top: number) {
  return request('config/recentPublishes', { params: { top } });
}
