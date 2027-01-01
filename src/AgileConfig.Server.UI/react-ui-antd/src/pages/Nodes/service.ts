import request from '@/utils/request';

export async function queryNodes() {
  return request('servernode/all');
}

/** Notifies the clients of one node, or of every node when nodeId is empty, to reload their configuration. */
export async function allClientReload(nodeId?: string) {
  return request('RemoteServerProxy/AllClients_Reload', {
    method: 'POST',
    params: nodeId ? { nodeId } : {},
  });
}