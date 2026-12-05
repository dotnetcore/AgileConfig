/** Response of the anonymous `health/status` endpoint. */
export type NodeStatus = {
  role?: 'management' | 'service' | string;
  database?: 'available' | 'initializing' | 'unavailable' | null;
  snapshotReady?: boolean;
};

export type DatabaseNotice = {
  type: 'warning' | 'error';
  titleId: string;
  descriptionIds: string[];
};

/** Dispatched on window when an API call answers 503, so the banner refreshes without waiting for the next poll. */
export const SERVICE_UNAVAILABLE_EVENT = 'agileconfig:service-unavailable';

/** Decides which notice, if any, the console shows for the node status. */
export function getDatabaseNotice(status?: NodeStatus | null): DatabaseNotice | undefined {
  if (!status || status.role !== 'management') {
    return undefined;
  }
  const clientReads = status.snapshotReady
    ? 'component.databaseStatus.clientReadsServed'
    : 'component.databaseStatus.clientReadsUnavailable';
  if (status.database === 'unavailable') {
    return {
      type: status.snapshotReady ? 'warning' : 'error',
      titleId: 'component.databaseStatus.unavailable.title',
      descriptionIds: ['component.databaseStatus.unavailable.description', clientReads],
    };
  }
  if (status.database === 'initializing') {
    return {
      type: status.snapshotReady ? 'warning' : 'error',
      titleId: 'component.databaseStatus.initializing.title',
      descriptionIds: ['component.databaseStatus.initializing.description', clientReads],
    };
  }
  return undefined;
}
