import { countClientBoxes, getClientSlots } from './clients';

const client = (id: string) => ({ id, appId: `app-${id}` });

describe('getClientSlots', () => {
  it('shows at most three clients and sums up the rest in one box', () => {
    const slots = getClientSlots(5, { items: ['a', 'b', 'c', 'd'].map(client), total: 7 });
    expect(slots.shown.map((x) => x.id)).toEqual(['a', 'b', 'c']);
    expect(slots.more).toBe(4);
    expect(countClientBoxes(slots)).toBe(4);
  });

  it('needs no extra box when every client is shown', () => {
    const slots = getClientSlots(2, { items: ['a', 'b'].map(client), total: 2 });
    expect(slots.more).toBe(0);
    expect(countClientBoxes(slots)).toBe(2);
    expect(countClientBoxes(getClientSlots(0, { items: [], total: 0 }))).toBe(0);
  });

  it('falls back to the node client count while its clients are not loaded', () => {
    const slots = getClientSlots(6, undefined);
    expect(slots).toEqual({ shown: [], more: 6 });
    expect(countClientBoxes(slots)).toBe(1);
  });
});
