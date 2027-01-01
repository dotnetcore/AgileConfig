import request from '@/utils/request';
import { AppImportFile, AppImportPreviewResult, AppListItem, AppListParams, AppListResult, UserAppAuth } from './data';

export async function queryApps(params:AppListParams) {
  return request<AppListResult>('app/search', {
    params
  });
}

export async function getApp(id: string) {
  return request<{ success: boolean; data?: AppListItem }>('app/get', {
    params: { id }
  });
}
 

export async function addApp(params:AppListItem) {
  return request('app/add', {
    method: 'POST',
    data: {
      ...params
    }
  });
}
export async function editApp(params:AppListItem) {
  return request('app/edit', {
    method: 'POST',
    data: {
      ...params
    }
  });
}
export async function delApp(params:AppListItem) {
  return request('app/delete', {
    method: 'POST',
    params: {
      id: params.id
    }
  });
}
export async function inheritancedApps(currentAppId: string) {
  return request('app/InheritancedApps', {
    params: {
      currentAppId: currentAppId
    }
  });
}

export async function enableOrdisableApp(appId:string) {
  return request('app/DisableOrEnable', {
    method: 'POST',
    params: {
      id: appId
    }
  });
}

export async function saveAppAuth(model:UserAppAuth) {
  return request('app/saveAppAuth', {
    method: 'POST',
    data: model
  });
}

export async function getUserAppAuth(appId:string) {
  return request('app/GetUserAppAuth', {
    method: 'GET',
    params: {
      appId: appId
    }
  });
}

export async function getAppGroups() {
  return request('app/GetAppGroups', {
    method: 'GET',
  });
}

export async function exportApps(appIds: string[]) {
  return request('app/Export', {
    method: 'POST',
    data: {
      appIds,
    },
    responseType: 'blob',
  });
}

export async function previewImportApps(file: File) {
  const formData = new FormData();
  formData.append('file', file);
  return request<{ success: boolean; data: AppImportPreviewResult; message?: string }>('app/PreviewImport', {
    method: 'POST',
    data: formData,
    requestType: 'form',
  });
}

export async function importApps(file: AppImportFile) {
  return request('app/Import', {
    method: 'POST',
    data: {
      file,
    },
  });
}
