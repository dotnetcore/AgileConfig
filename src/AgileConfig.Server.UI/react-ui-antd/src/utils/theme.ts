import { useEffect, useState } from 'react';

const themeStorageKey = 'agileconfig.theme';
export const themeChangeEvent = 'agileconfig.theme.change';
const darkSchemeQuery = '(prefers-color-scheme: dark)';

/** The user's choice; `system` follows the operating system's color scheme. */
export type ThemePreference = 'light' | 'dark' | 'system';

export type ThemeChangeDetail = { darkMode: boolean; preference: ThemePreference };

export const parseThemePreference = (value: string | null | undefined): ThemePreference =>
  value === 'light' || value === 'dark' ? value : 'system';

export const resolveDarkMode = (preference: ThemePreference, systemDark: boolean): boolean =>
  preference === 'system' ? systemDark : preference === 'dark';

export const getSystemDarkMode = (): boolean => {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return false;
  }
  return window.matchMedia(darkSchemeQuery).matches;
};

export const getStoredThemePreference = (): ThemePreference => {
  if (typeof window === 'undefined') {
    return 'system';
  }

  try {
    return parseThemePreference(window.localStorage.getItem(themeStorageKey));
  } catch {
    return 'system';
  }
};

export const getStoredDarkMode = (): boolean =>
  resolveDarkMode(getStoredThemePreference(), getSystemDarkMode());

const applyResolvedTheme = (preference: ThemePreference): boolean => {
  const darkMode = resolveDarkMode(preference, getSystemDarkMode());
  if (typeof document !== 'undefined') {
    document.documentElement.classList.toggle('dark-mode', darkMode);
    document.documentElement.style.colorScheme = darkMode ? 'dark' : 'light';
  }
  if (typeof window !== 'undefined') {
    const detail: ThemeChangeDetail = { darkMode, preference };
    window.dispatchEvent(new CustomEvent(themeChangeEvent, { detail }));
  }
  return darkMode;
};

/** Stores the preference, applies it to the page and notifies listeners. Returns the resolved dark mode. */
export const applyThemePreference = (preference: ThemePreference): boolean => {
  if (typeof window !== 'undefined') {
    try {
      window.localStorage.setItem(themeStorageKey, preference);
    } catch {
      // Storage can be unavailable in private or restricted browsing contexts.
    }
  }
  return applyResolvedTheme(preference);
};

let systemWatcherInstalled = false;

/** Re-applies the theme when the system color scheme changes while the preference is `system`. */
export const watchSystemTheme = (): void => {
  if (systemWatcherInstalled || typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return;
  }
  systemWatcherInstalled = true;
  const query = window.matchMedia(darkSchemeQuery);
  const handleChange = () => {
    const preference = getStoredThemePreference();
    if (preference === 'system') {
      applyResolvedTheme(preference);
    }
  };
  if (typeof query.addEventListener === 'function') {
    query.addEventListener('change', handleChange);
  } else {
    query.addListener(handleChange);
  }
};

/** Whether the console is currently dark; re-renders on theme changes. */
export const useDarkMode = (): boolean => {
  const [darkMode, setDarkMode] = useState(getStoredDarkMode);
  useEffect(() => {
    const handleThemeChange = (event: Event) => {
      setDarkMode((event as CustomEvent<ThemeChangeDetail>).detail.darkMode);
    };
    window.addEventListener(themeChangeEvent, handleThemeChange);
    return () => window.removeEventListener(themeChangeEvent, handleThemeChange);
  }, []);
  return darkMode;
};