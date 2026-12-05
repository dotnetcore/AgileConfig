import { getDatabaseNotice } from './notice';

describe('getDatabaseNotice', (): void => {
  it('shows nothing when the status is unknown, the database is available, or on a service node', (): void => {
    expect(getDatabaseNotice(undefined)).toBeUndefined();
    expect(getDatabaseNotice(null)).toBeUndefined();
    expect(
      getDatabaseNotice({ role: 'management', database: 'available', snapshotReady: true }),
    ).toBeUndefined();
    expect(
      getDatabaseNotice({ role: 'service', database: null, snapshotReady: false }),
    ).toBeUndefined();
  });

  it('warns that management is unavailable while client reads are served from the snapshot', (): void => {
    expect(
      getDatabaseNotice({ role: 'management', database: 'unavailable', snapshotReady: true }),
    ).toEqual({
      type: 'warning',
      titleId: 'component.databaseStatus.unavailable.title',
      descriptionIds: [
        'component.databaseStatus.unavailable.description',
        'component.databaseStatus.clientReadsServed',
      ],
    });
  });

  it('reports an error when client reads have no snapshot either', (): void => {
    expect(
      getDatabaseNotice({ role: 'management', database: 'unavailable', snapshotReady: false }),
    ).toEqual({
      type: 'error',
      titleId: 'component.databaseStatus.unavailable.title',
      descriptionIds: [
        'component.databaseStatus.unavailable.description',
        'component.databaseStatus.clientReadsUnavailable',
      ],
    });
    expect(
      getDatabaseNotice({ role: 'management', database: 'initializing', snapshotReady: false }),
    ).toEqual({
      type: 'error',
      titleId: 'component.databaseStatus.initializing.title',
      descriptionIds: [
        'component.databaseStatus.initializing.description',
        'component.databaseStatus.clientReadsUnavailable',
      ],
    });
  });
});
