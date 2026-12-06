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

export type DbChipTone = 'ok' | 'warn' | 'err' | 'unknown';

export type DbChipState = {
  tone: DbChipTone;
  labelId: string;
};

/**
 * Decides the database chip in the top bar. Hidden until the first answer arrives and on
 * service nodes, which have no database; `unknown` when the status could not be read.
 */
export function getDbChipState(loaded: boolean, status?: NodeStatus | null): DbChipState | undefined {
  if (!loaded) {
    return undefined;
  }
  if (!status) {
    return { tone: 'unknown', labelId: 'component.dbStatus.unknown' };
  }
  if (status.role !== 'management') {
    return undefined;
  }
  switch (status.database) {
    case 'available':
      return { tone: 'ok', labelId: 'component.dbStatus.available' };
    case 'initializing':
      return { tone: 'warn', labelId: 'component.dbStatus.initializing' };
    case 'unavailable':
      return { tone: 'err', labelId: 'component.dbStatus.unavailable' };
    default:
      return { tone: 'unknown', labelId: 'component.dbStatus.unknown' };
  }
}
