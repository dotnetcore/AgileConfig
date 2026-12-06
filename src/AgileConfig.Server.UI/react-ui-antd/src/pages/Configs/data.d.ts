export type ConfigListItem = {
    appId:string
    createTime: Date
    description: string
    group: string
    id: string
    key: string
    onlineStatus: number,
    editStatus: number,
    status: number
    updateTime: Date
    value: string
}

export type ConfigModifyLog =  {
  configId: string,
  group: string,
  id: string,
  key: string,
  modifyTime: Date,
  value: string,
}

export type ConfigListParams = {
  group?: string;
  key?: string;
  /** 0 = waiting to be published, 1 = online. */
  onlineStatus?: number;
  pageSize?: number;
  current?: number;
  sortField: string;
  ascOrDesc: string;
};

export type JsonImportItem =  {
  group: string,
  key: string,
  value: string,
  description: string,
  id: string,
  appId: string
}

export type PublishTimelineNode =  {
  id: string,
  version: number,
  publishUserId: string,
  publishUserName: string,
  publishTime: Date,
  log: string
}

export type PublishDetial =  {
  group: string,
  key: string,
  value: string,
  id: string,
  editStatus: number,
  version: number,
  configId: string
}

export type PublishedConfig =  {
  group: string,
  key: string,
  value: string,
  id: string,
  publishTime: number,
  version: number
}

export type PublishDetialNode =  {
  key: string,
  timelineNode: PublishTimelineNode,
  list: PublishDetial[]
}

export type PublishDetialConfig =  {
  timelineNode: PublishTimelineNode,
  config: PublishDetial
}