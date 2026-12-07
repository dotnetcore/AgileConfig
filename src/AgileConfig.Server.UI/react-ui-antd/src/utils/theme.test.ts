import { parseThemePreference, resolveDarkMode } from './theme';

describe('theme preference', () => {
  it('follows the system unless light or dark was chosen', () => {
    expect(parseThemePreference('light')).toBe('light');
    expect(parseThemePreference('dark')).toBe('dark');
    expect(parseThemePreference('system')).toBe('system');
    expect(parseThemePreference(null)).toBe('system');
    expect(parseThemePreference('unknown')).toBe('system');
  });

  it('resolves dark mode from the preference and the system scheme', () => {
    expect(resolveDarkMode('dark', false)).toBe(true);
    expect(resolveDarkMode('light', true)).toBe(false);
    expect(resolveDarkMode('system', true)).toBe(true);
    expect(resolveDarkMode('system', false)).toBe(false);
  });
});
