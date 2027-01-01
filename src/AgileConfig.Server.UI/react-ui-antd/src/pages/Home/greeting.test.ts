import { getGreetingId } from './greeting';

describe('getGreetingId', () => {
  it.each([
    [5, 'morning'],
    [10, 'morning'],
    [11, 'noon'],
    [12, 'noon'],
    [13, 'afternoon'],
    [17, 'afternoon'],
    [18, 'evening'],
    [23, 'evening'],
    [0, 'evening'],
    [4, 'evening'],
  ])('greets hour %i with %s', (hour, part) => {
    expect(getGreetingId(hour)).toBe(`pages.home.greeting.${part}`);
  });
});
