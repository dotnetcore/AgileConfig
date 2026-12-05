import request from '@/utils/request';

/** The clients of one node, or of every node when no node is selected. A client's address is its node's id. */
export async function queryClients(params: any) {
  const { address, ...rest } = params ?? {};
  return request('report/SearchServerNodeClients', {
    params: {
      ...rest,
      nodeId: address,
    }
  });
}

export async function reloadClientConfigs(nodeId: string, clientId: string) {
  return request('RemoteServerProxy/Client_Reload', {
    method: 'POST',
    params:{
      nodeId,
      clientId
    }
  });
}
export async function clientOffline(nodeId: string, clientId: string) {
  return request('RemoteServerProxy/Client_Offline', {
    method: 'POST',
    params:{
      nodeId,
      clientId
    }
  });
}