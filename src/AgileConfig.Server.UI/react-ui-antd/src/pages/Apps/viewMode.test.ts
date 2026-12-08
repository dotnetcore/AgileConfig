import { buildAppSections, parseAppViewMode } from './viewMode';

describe('parseAppViewMode', () => {
  it('defaults to cards unless the list was chosen', () => {
    expect(parseAppViewMode('list')).toBe('list');
    expect(parseAppViewMode('card')).toBe('card');
    expect(parseAppViewMode(null)).toBe('card');
    expect(parseAppViewMode('table')).toBe('card');
  });
});

describe('buildAppSections', () => {
  it('puts each grouped row and its children into one section', () => {
    const sections = buildAppSections([
      {
        id: 'order',
        group: 'shop',
        inheritanced: false,
        children: [{ id: 'cart', group: 'shop', inheritanced: false }],
      },
      { id: 'common', inheritanced: true },
    ]);

    expect(sections.map((s) => s.group)).toEqual(['shop', '']);
    expect(sections[0].apps.map((a) => a.id)).toEqual(['order', 'cart']);
    expect(sections[1].apps.map((a) => a.id)).toEqual(['common']);
  });

  it('merges rows of the same group so each group has a single section', () => {
    const sections = buildAppSections([
      { id: 'order', group: 'shop', inheritanced: false },
      { id: 'report', group: '', inheritanced: false },
      { id: 'cart', group: 'shop', inheritanced: false },
      { id: 'job', inheritanced: false },
    ]);

    expect(sections.map((s) => s.key)).toEqual(['shop', '']);
    expect(sections[0].apps.map((a) => a.id)).toEqual(['order', 'cart']);
    expect(sections[1].apps.map((a) => a.id)).toEqual(['report', 'job']);
  });
});
