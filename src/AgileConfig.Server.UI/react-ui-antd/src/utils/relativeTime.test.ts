import { formatRelativeTime, getDayTime, getRelativeTime } from './relativeTime';

describe('getRelativeTime', () => {
  const now = Date.UTC(2026, 0, 10, 12, 0, 0);

  it('uses the largest fitting unit', () => {
    expect(getRelativeTime(now - 30 * 1000, now)).toEqual({ value: 0, unit: 'second' });
    expect(getRelativeTime(now - 2 * 60 * 1000, now)).toEqual({ value: 2, unit: 'minute' });
    expect(getRelativeTime(now - 3 * 3600 * 1000, now)).toEqual({ value: 3, unit: 'hour' });
    expect(getRelativeTime(now - 50 * 3600 * 1000, now)).toEqual({ value: 2, unit: 'day' });
  });

  it('treats future times as now', () => {
    expect(getRelativeTime(now + 5000, now)).toEqual({ value: 0, unit: 'second' });
  });

  it('formats in the given locale', () => {
    expect(formatRelativeTime(now - 2 * 60 * 1000, now, 'en-US')).toBe('2 minutes ago');
  });
});

describe('getDayTime', () => {
  const now = new Date(2026, 4, 20, 15, 30);

  it('shows the time of day for today and yesterday', () => {
    expect(getDayTime(new Date(2026, 4, 20, 14, 3), now)).toEqual({ day: 'today', text: '14:03' });
    expect(getDayTime(new Date(2026, 4, 19, 18, 2), now)).toEqual({ day: 'yesterday', text: '18:02' });
  });

  it('shows the date for older times', () => {
    expect(getDayTime(new Date(2026, 4, 1, 9, 5), now)).toEqual({ day: 'date', text: '05-01 09:05' });
    expect(getDayTime(new Date(2025, 11, 31, 9, 5), now)).toEqual({
      day: 'date',
      text: '2025-12-31 09:05',
    });
  });
});