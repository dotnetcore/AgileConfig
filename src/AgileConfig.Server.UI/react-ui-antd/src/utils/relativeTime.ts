import moment from 'moment';

const MINUTE = 60 * 1000;
const HOUR = 60 * MINUTE;
const DAY = 24 * HOUR;

/** Elapsed time from `then` to `now` in the largest fitting unit, for `Intl.RelativeTimeFormat`. */
export function getRelativeTime(
  then: number,
  now: number,
): { value: number; unit: Intl.RelativeTimeFormatUnit } {
  const elapsed = Math.max(0, now - then);
  if (elapsed < MINUTE) {
    return { value: 0, unit: 'second' };
  }
  if (elapsed < HOUR) {
    return { value: Math.floor(elapsed / MINUTE), unit: 'minute' };
  }
  if (elapsed < DAY) {
    return { value: Math.floor(elapsed / HOUR), unit: 'hour' };
  }
  return { value: Math.floor(elapsed / DAY), unit: 'day' };
}

/** "2 minutes ago" / "2 分钟前" in the given locale. */
export function formatRelativeTime(then: number, now: number, locale: string): string {
  const { value, unit } = getRelativeTime(then, now);
  return new Intl.RelativeTimeFormat(locale, { numeric: 'auto' }).format(-value, unit);
}

export type DayTime = { day: 'today' | 'yesterday' | 'date'; text: string };

/** Time of day for today and yesterday, otherwise the date (with the year only when it differs). */
export function getDayTime(time: moment.MomentInput, now: moment.MomentInput): DayTime {
  const value = moment(time);
  const current = moment(now);
  if (value.isSame(current, 'day')) {
    return { day: 'today', text: value.format('HH:mm') };
  }
  if (value.isSame(current.clone().subtract(1, 'day'), 'day')) {
    return { day: 'yesterday', text: value.format('HH:mm') };
  }
  return {
    day: 'date',
    text: value.format(value.isSame(current, 'year') ? 'MM-DD HH:mm' : 'YYYY-MM-DD HH:mm'),
  };
}