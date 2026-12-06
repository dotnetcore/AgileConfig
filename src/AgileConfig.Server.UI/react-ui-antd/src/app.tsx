import React, { PropsWithChildren, useEffect, useMemo, useState } from 'react';
import { App as AntdApp, ConfigProvider, theme } from 'antd';
import defaultSettings from '../config/defaultSettings';
import { getStoredDarkMode, themeChangeEvent } from '@/utils/theme';

// Light palette of the 2.0 console; dark mode keeps antd's derived colors until it is redesigned.
const lightColorTokens = {
  colorSuccess: '#1f9d63',
  colorWarning: '#c77c02',
  colorError: '#e5484d',
  colorBgLayout: '#f6f6f9',
  colorBgContainer: '#ffffff',
  colorBorderSecondary: '#e7e6ee',
  colorText: '#1d1b26',
};

const buildTheme = (darkMode: boolean) => ({
  algorithm: darkMode ? theme.darkAlgorithm : theme.defaultAlgorithm,
  cssVar: { key: 'agileconfig' },
  token: {
    borderRadius: 6,
    borderRadiusLG: 10,
    colorPrimary: defaultSettings.colorPrimary,
    // antd derives colorLink from colorInfo, not colorPrimary.
    colorInfo: defaultSettings.colorPrimary,
    colorLink: defaultSettings.colorPrimary,
    fontFamily:
      '-apple-system, BlinkMacSystemFont, "Segoe UI", "PingFang SC", "Hiragino Sans GB", "Microsoft YaHei", sans-serif',
    fontFamilyCode: '"JetBrains Mono", "Cascadia Code", Consolas, monospace',
    ...(darkMode ? {} : lightColorTokens),
  },
  components: {
    Menu: {
      itemBorderRadius: 8,
      itemMarginBlock: 0,
      groupTitleFontSize: 12,
      ...(darkMode ? {} : { itemSelectedBg: '#f6efff' }),
    },
    Table: darkMode ? {} : { headerBg: 'transparent', rowHoverBg: 'rgba(249, 240, 255, 0.5)' },
  },
});

const AppThemeProvider: React.FC<PropsWithChildren> = ({ children }) => {
  const [darkMode, setDarkMode] = useState(getStoredDarkMode);
  const themeConfig = useMemo(() => buildTheme(darkMode), [darkMode]);

  useEffect(() => {
    const handleThemeChange = (event: Event) => {
      setDarkMode((event as CustomEvent<{ darkMode: boolean }>).detail.darkMode);
    };

    window.addEventListener(themeChangeEvent, handleThemeChange);
    return () => window.removeEventListener(themeChangeEvent, handleThemeChange);
  }, []);

  useEffect(() => {
    ConfigProvider.config({
      holderRender: (children) => (
        <ConfigProvider theme={themeConfig}>{children}</ConfigProvider>
      ),
    });
  }, [themeConfig]);

  return (
    <ConfigProvider theme={themeConfig}>
      <AntdApp>{children}</AntdApp>
    </ConfigProvider>
  );
};

export function rootContainer(container: React.ReactNode): React.ReactNode {
  return <AppThemeProvider>{container}</AppThemeProvider>;
}
