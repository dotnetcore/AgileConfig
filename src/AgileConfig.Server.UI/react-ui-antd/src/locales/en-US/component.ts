export default {
  'component.tagSelect.expand': 'Expand',
  'component.tagSelect.collapse': 'Collapse',
  'component.tagSelect.all': 'All',
  'component.databaseStatus.unavailable.title': 'The database is unavailable',
  'component.databaseStatus.unavailable.description':
    'Management is unavailable for now: configurations cannot be changed or published. It recovers automatically when the database is back.',
  'component.databaseStatus.initializing.title': 'The management node is initializing the database',
  'component.databaseStatus.initializing.description':
    'Management is unavailable until initialization completes: configurations cannot be changed or published.',
  'component.databaseStatus.clientReadsServed':
    'Client reads are not affected: published configurations are still served from the configuration snapshot.',
  'component.databaseStatus.clientReadsUnavailable':
    'This node has no usable configuration snapshot yet, so clients cannot read configurations either.',
  'component.dbStatus.available': 'Database OK',
  'component.dbStatus.initializing': 'Database initializing',
  'component.dbStatus.unavailable': 'Database unavailable',
  'component.dbStatus.unknown': 'Status unknown',
  'component.nodeSync.synced': 'Synced',
  'component.nodeSync.behind': 'Behind',
  'component.nodeSync.offline': 'Offline',
  'component.nodeTopology.database': 'Database',
  'component.nodeTopology.management': 'Management',
  'component.nodeTopology.managementTag': 'Mgmt',
  'component.nodeTopology.snapshot': 'Snapshot',
  'component.nodeTopology.generatedAt': ' · {time}',
  'component.nodeTopology.noSnapshot': 'No snapshot',
  'component.nodeTopology.capabilities': 'Console · API · Registry',
  'component.nodeTopology.sync': 'Snapshot sync',
  'component.nodeTopology.noServiceNodes': 'No service nodes',
  'component.nodeTopology.transport': 'WebSocket notify + HTTP snapshot pull',
};
