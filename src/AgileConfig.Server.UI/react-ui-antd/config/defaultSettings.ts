import type { Settings as ProSettings } from '@ant-design/pro-components';

type DefaultSettings = Partial<ProSettings> & {
  pwa: boolean;
  /** Resolved from themePreference; true when the console is dark. */
  darkMode: boolean;
  themePreference: 'light' | 'dark' | 'system';
};

const proSettings: DefaultSettings ={
  "navTheme": "light",
  "colorPrimary": "#722ed1",
  "layout": "side",
  "contentWidth": "Fluid",
  "fixedHeader": false,
  "fixSiderbar": true,
  "title": "AgileConfig",
  "pwa": false,
  "darkMode": false,
  "themePreference": "system",
  "iconfontUrl": "",
  "menu": {
    "locale": true,
    "type": "group"
  }
}

export type { DefaultSettings };

export default proSettings;
