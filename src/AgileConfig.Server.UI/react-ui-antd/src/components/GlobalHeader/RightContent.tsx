import { CheckOutlined, DesktopOutlined, MoonOutlined, SunOutlined } from '@ant-design/icons';
import { Dropdown, Tag } from 'antd';
import type { MenuProps } from 'antd';
import React from 'react';
import type { ConnectProps } from '@umijs/max';
import { connect, SelectLang, useIntl } from '@umijs/max';
import type { ConnectState } from '@/models/connect';
import type { ThemePreference } from '@/utils/theme';
import Avatar from './AvatarDropdown';
import styles from './index.less';

export type GlobalHeaderRightProps = {
  darkMode?: boolean;
  themePreference?: ThemePreference;
} & Partial<ConnectProps>;

const ENVTagColor = {
  dev: 'orange',
  test: 'green',
  pre: '#87d068',
};

const selectLangStyle: React.CSSProperties = { width: 32, height: 32, padding: 0, fontSize: 16 };

const themeOptions: { key: ThemePreference; icon: React.ReactNode; label: string }[] = [
  { key: 'light', icon: <SunOutlined />, label: 'component.globalHeader.theme.lightMode' },
  { key: 'dark', icon: <MoonOutlined />, label: 'component.globalHeader.theme.darkMode' },
  { key: 'system', icon: <DesktopOutlined />, label: 'component.globalHeader.theme.system' },
];

const GlobalHeaderRight: React.FC<GlobalHeaderRightProps> = (props) => {
  const { formatMessage } = useIntl();
  const darkMode = !!props.darkMode;
  const preference = props.themePreference ?? 'system';
  const themeLabel = formatMessage({ id: 'component.globalHeader.theme' });

  const items: MenuProps['items'] = themeOptions.map((option) => ({
    key: option.key,
    icon: option.icon,
    label: (
      <span className={styles.themeItem} data-testid={`theme-${option.key}`}>
        {formatMessage({ id: option.label })}
        {option.key === preference && <CheckOutlined className={styles.themeCheck} />}
      </span>
    ),
  }));

  return (
    <div className={styles.right}>
      {REACT_APP_ENV && <Tag color={ENVTagColor[REACT_APP_ENV]}>{REACT_APP_ENV}</Tag>}
      <Dropdown
        trigger={['click']}
        placement="bottomRight"
        menu={{
          items,
          onClick: ({ key }) =>
            props.dispatch?.({ type: 'settings/changeSetting', payload: { themePreference: key } }),
        }}
      >
        <span
          aria-label={themeLabel}
          title={themeLabel}
          className={styles.action}
          role="button"
          tabIndex={0}
          data-testid="theme-switch"
        >
          {darkMode ? <MoonOutlined /> : <SunOutlined />}
        </span>
      </Dropdown>
      <SelectLang globalIconClassName={styles.action} style={selectLangStyle} />
      <Avatar />
    </div>
  );
};

export default connect(({ settings }: ConnectState) => ({
  darkMode: settings.darkMode,
  themePreference: settings.themePreference,
}))(GlobalHeaderRight);