import { formatAppVersion } from './system';

describe('formatAppVersion', (): void => {
  it('shows the assembly version without a zero revision', (): void => {
    expect(formatAppVersion('2.0.0.0')).toBe('v2.0.0');
    expect(formatAppVersion('2.0.0.1')).toBe('v2.0.0.1');
    expect(formatAppVersion('v1.9.4')).toBe('v1.9.4');
  });

  it('returns nothing when the version is not known', (): void => {
    expect(formatAppVersion('')).toBe('');
    expect(formatAppVersion(undefined)).toBe('');
  });
});
