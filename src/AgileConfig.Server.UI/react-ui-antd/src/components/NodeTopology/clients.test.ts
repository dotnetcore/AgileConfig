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
    expect(slots).toEqual({ shown: [], more: 6, collapsible: false });
    expect(countClientBoxes(slots)).toBe(1);
  });

  it('shows up to the expanded limit, then offers to collapse once all clients are shown', () => {
    const ids = Array.from({ length: 15 }, (_, i) => `c${i}`);
    const partly = getClientSlots(15, { items: ids.slice(0, 13).map(client), total: 15 }, 13);
    expect(partly.shown).toHaveLength(13);
    expect(partly.more).toBe(2);
    expect(partly.collapsible).toBe(false);

    const all = getClientSlots(15, { items: ids.map(client), total: 15 }, 23);
    expect(all.shown).toHaveLength(15);
    expect(all.more).toBe(0);
    expect(all.collapsible).toBe(true);
    expect(countClientBoxes(all)).toBe(16);
  });

  it('offers no collapse when the default number of clients covers them all', () => {
    const slots = getClientSlots(3, { items: ['a', 'b', 'c'].map(client), total: 3 }, 13);
    expect(slots.collapsible).toBe(false);
    expect(countClientBoxes(slots)).toBe(3);
  });
});
