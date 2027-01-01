import React, { PropsWithChildren, useEffect, useMemo, useState } from 'react';
import { App as AntdApp, ConfigProvider, theme } from 'antd';
import type { ThemeChangeDetail } from '@/utils/theme';
import { getStoredDarkMode, themeChangeEvent } from '@/utils/theme';

// Palettes of the 2.0 console (visual plan section 2).
const lightColorTokens = {
  colorPrimary: '#722ed1',
  colorSuccess: '#1f9d63',
  colorWarning: '#c77c02',
  colorError: '#e5484d',
  colorBgLayout: '#f6f6f9',
  colorBgContainer: '#ffffff',
  colorBorderSecondary: '#e7e6ee',
  colorText: '#1d1b26',
};

const darkColorTokens = {
  colorPrimary: '#9a5ce6',
  colorSuccess: '#3dd68c',
  colorWarning: '#f5b041',
  colorError: '#ff6b6f',
  colorBgLayout: '#0f0e14',
  colorBgContainer: '#17161e',
  colorBgElevated: '#1d1c25',
  colorBorder: '#3b3849',
  colorBorderSecondary: '#2a2836',
  colorSplit: '#2a2836',
  colorText: '#ecebf3',
  colorTextSecondary: '#b4b1c4',
  colorTextTertiary: '#7f7c92',
  colorTextQuaternary: '#5c5970',
  colorFillAlter: '#1d1c25',
  boxShadow: '0 8px 24px rgba(0, 0, 0, 0.45)',
  boxShadowSecondary: '0 8px 24px rgba(0, 0, 0, 0.45)',
};

const buildTheme = (darkMode: boolean) => {
  const colors = darkMode ? darkColorTokens : lightColorTokens;
  return {
    algorithm: darkMode ? theme.darkAlgorithm : theme.defaultAlgorithm,
    cssVar: { key: 'agileconfig' },
    token: {
      borderRadius: 6,
      borderRadiusLG: 10,
      // antd derives colorLink from colorInfo, not colorPrimary.
      colorInfo: colors.colorPrimary,
      colorLink: colors.colorPrimary,
      fontFamily:
        '-apple-system, BlinkMacSystemFont, "Segoe UI", "PingFang SC", "Hiragino Sans GB", "Microsoft YaHei", sans-serif',
      fontFamilyCode: '"JetBrains Mono", "Cascadia Code", Consolas, monospace',
      ...colors,
    },
    components: {
      Menu: {
        itemBorderRadius: 8,
        itemMarginBlock: 0,
        groupTitleFontSize: 12,
        itemSelectedBg: darkMode ? 'rgba(154, 92, 230, 0.16)' : '#f6efff',
        ...(darkMode
          ? {
              itemSelectedColor: '#c9a3f5',
              darkItemBg: '#13121a',
              darkSubMenuItemBg: '#13121a',
              darkItemSelectedBg: 'rgba(154, 92, 230, 0.16)',
              darkItemSelectedColor: '#c9a3f5',
            }
          : {}),
      },
      Table: {
        headerBg: 'transparent',
        rowHoverBg: darkMode ? 'rgba(154, 92, 230, 0.08)' : 'rgba(249, 240, 255, 0.5)',
      },
      Card: darkMode ? { colorBorderSecondary: '#2a2836' } : {},
    },
  };
};
const AppThemeProvider: React.FC<PropsWithChildren> = ({ children }) => {
  const [darkMode, setDarkMode] = useState(getStoredDarkMode);
  const themeConfig = useMemo(() => buildTheme(darkMode), [darkMode]);

  useEffect(() => {
    const handleThemeChange = (event: Event) => {
      setDarkMode((event as CustomEvent<ThemeChangeDetail>).detail.darkMode);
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
