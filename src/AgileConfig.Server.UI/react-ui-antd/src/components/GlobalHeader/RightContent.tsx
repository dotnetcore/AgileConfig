import { BulbFilled, BulbOutlined } from '@ant-design/icons';
import { Tag, Tooltip } from 'antd';
import React from 'react';
import type { ConnectProps } from '@umijs/max';
import { connect, SelectLang, useIntl } from '@umijs/max';
import type { ConnectState } from '@/models/connect';
import Avatar from './AvatarDropdown';
import styles from './index.less';

export type GlobalHeaderRightProps = {
  darkMode?: boolean;
} & Partial<ConnectProps>;

const ENVTagColor = {
  dev: 'orange',
  test: 'green',
  pre: '#87d068',
};

const selectLangStyle: React.CSSProperties = { width: 32, height: 32, padding: 0, fontSize: 16 };

const GlobalHeaderRight: React.FC<GlobalHeaderRightProps> = (props) => {
  const { formatMessage } = useIntl();
  const darkMode = !!props.darkMode;
  const themeLabel = formatMessage({
    id: darkMode ? 'component.globalHeader.theme.light' : 'component.globalHeader.theme.dark',
  });
  const toggleTheme = () =>
    props.dispatch?.({ type: 'settings/changeSetting', payload: { darkMode: !darkMode } });

  return (
    <div className={styles.right}>
      {REACT_APP_ENV && <Tag color={ENVTagColor[REACT_APP_ENV]}>{REACT_APP_ENV}</Tag>}
      <Tooltip title={themeLabel}>
        <span
          aria-label={themeLabel}
          className={styles.action}
          role="button"
          tabIndex={0}
          onClick={toggleTheme}
          onKeyDown={(event) => {
            if (event.key === 'Enter' || event.key === ' ') {
              event.preventDefault();
              toggleTheme();
            }
          }}
        >
          {darkMode ? <BulbFilled /> : <BulbOutlined />}
        </span>
      </Tooltip>
      <SelectLang globalIconClassName={styles.action} style={selectLangStyle} />
      <Avatar />
    </div>
  );
};

export default connect(({ settings }: ConnectState) => ({
  darkMode: settings.darkMode,
}))(GlobalHeaderRight);
