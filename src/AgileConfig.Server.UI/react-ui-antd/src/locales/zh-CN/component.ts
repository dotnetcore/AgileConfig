export default {
  'component.tagSelect.expand': '展开',
  'component.tagSelect.collapse': '收起',
  'component.tagSelect.all': '全部',
  'component.databaseStatus.unavailable.title': '数据库当前不可用',
  'component.databaseStatus.unavailable.description':
    '管理功能暂时不可用，不能修改或发布配置；数据库恢复后会自动恢复。',
  'component.databaseStatus.initializing.title': '管理节点正在初始化数据库',
  'component.databaseStatus.initializing.description':
    '初始化完成前，管理功能暂时不可用，不能修改或发布配置。',
  'component.databaseStatus.clientReadsServed':
    '客户端读取不受影响：已发布的配置继续由配置快照提供。',
  'component.databaseStatus.clientReadsUnavailable':
    '当前节点还没有可用的配置快照，客户端暂时也无法读取配置。',
  'component.dbStatus.available': '数据库正常',
  'component.dbStatus.initializing': '数据库初始化中',
  'component.dbStatus.unavailable': '数据库不可用',
  'component.dbStatus.unknown': '状态未知',
  'component.nodeSync.synced': '已同步',
  'component.nodeSync.behind': '同步落后',
  'component.nodeSync.offline': '离线',
  'component.nodeTopology.database': '数据库',
  'component.nodeTopology.management': '管理节点',
  'component.nodeTopology.managementTag': '管理',
  'component.nodeTopology.snapshot': '快照',
  'component.nodeTopology.generatedAt': ' · {time} 生成',
  'component.nodeTopology.noSnapshot': '暂无快照',
  'component.nodeTopology.capabilities': '管理界面 · API · 注册中心',
  'component.nodeTopology.sync': '快照同步',
  'component.nodeTopology.noServiceNodes': '暂无服务节点',
  'component.nodeTopology.transport': 'WebSocket 通知 + HTTP 拉取快照',
};
