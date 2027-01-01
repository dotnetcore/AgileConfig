import type { Reducer, Subscription } from '@umijs/max';
import type { DefaultSettings } from '../../config/defaultSettings';
import defaultSettings from '../../config/defaultSettings';
import type { ThemeChangeDetail } from '@/utils/theme';
import {
  applyThemePreference,
  getStoredThemePreference,
  themeChangeEvent,
  watchSystemTheme,
} from '@/utils/theme';

export type SettingModelType = {
  namespace: 'settings';
  state: DefaultSettings;
  reducers: {
    changeSetting: Reducer<DefaultSettings>;
    syncTheme: Reducer<DefaultSettings>;
  };
  subscriptions: { theme: Subscription };
};

const updateColorWeak: (colorWeak: boolean) => void = (colorWeak) => {
  const root = document.getElementById('root');
  if (root) {
    root.className = colorWeak ? 'colorWeak' : '';
  }
};

const initialPreference = getStoredThemePreference();
const initialSettings: DefaultSettings = {
  ...defaultSettings,
  themePreference: initialPreference,
  darkMode: applyThemePreference(initialPreference),
};

watchSystemTheme();

const SettingModel: SettingModelType = {
  namespace: 'settings',
  state: initialSettings,
  reducers: {
    changeSetting(state = initialSettings, { payload }) {
      const { colorWeak, contentWidth, themePreference } = payload;

      if (state.contentWidth !== contentWidth && window.dispatchEvent) {
        window.dispatchEvent(new Event('resize'));
      }
      updateColorWeak(!!colorWeak);
      const next = { ...state, ...payload };
      if (themePreference) {
        next.darkMode = applyThemePreference(themePreference);
      }
      return next;
    },
    // Follows theme changes that happen outside the reducer, e.g. the system scheme under "follow system".
    syncTheme(state = initialSettings, { payload }) {
      const { darkMode, preference } = payload as ThemeChangeDetail;
      if (state.darkMode === darkMode && state.themePreference === preference) {
        return state;
      }
      return { ...state, darkMode, themePreference: preference };
    },
  },
  subscriptions: {
    theme({ dispatch }) {
      const handleThemeChange = (event: Event) => {
        dispatch({ type: 'syncTheme', payload: (event as CustomEvent<ThemeChangeDetail>).detail });
      };
      window.addEventListener(themeChangeEvent, handleThemeChange);
      return () => window.removeEventListener(themeChangeEvent, handleThemeChange);
    },
  },
};
export default SettingModel;