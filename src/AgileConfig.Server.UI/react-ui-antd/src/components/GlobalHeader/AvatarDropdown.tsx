import { LogoutOutlined, SettingOutlined, } from '@ant-design/icons';
import type { MenuProps } from 'antd';
import { Spin } from 'antd';
import React from 'react';
import type { ConnectProps } from '@umijs/max';
import {  connect,getIntl, getLocale } from '@umijs/max';
import type { ConnectState } from '@/models/connect';
import type { CurrentUser } from '@/models/user';
import HeaderDropdown from '../HeaderDropdown';
import styles from './index.less';
import Changepassword from '../ChangePassword/changePassword';

export type GlobalHeaderRightProps = {
  currentUser?: CurrentUser;
  menu?: boolean;
} & Partial<ConnectProps>;

class AvatarDropdown extends React.Component<GlobalHeaderRightProps,{changePasswordModalVisible: boolean}> {
  constructor(props:any) {
    super(props);
    this.state = {changePasswordModalVisible: false};
  }
  onMenuClick: MenuProps['onClick'] = (event) => {
    const { key } = event;

    if (key === 'logout') {
      const { dispatch } = this.props;

      if (dispatch) {
        dispatch({
          type: 'login/logout',
        });
      }

      return;
    }
    if (key === 'resetPassword') {
      this.setState({
        changePasswordModalVisible: true
      });
    }
  };

  render(): React.ReactNode {
    const intl = getIntl(getLocale());
    const {
      currentUser = {
        avatar: '',
        name: '',
      },
    } = this.props;
    const menuItems: MenuProps['items'] = [
      {
        key: 'userName',
        label: currentUser?.name,
        disabled: true,
        className: styles.menuUser,
      },
      { type: 'divider' },
      {
        key: 'resetPassword',
        icon: <SettingOutlined />,
        label: intl.formatMessage({ id: 'menu.account.resetPassword' }),
      },
      {
        key: 'logout',
        icon: <LogoutOutlined />,
        label: intl.formatMessage({ id: 'menu.account.logout' }),
      },
    ];
    return (
      currentUser && currentUser.name ? (
        <>
          {this.state.changePasswordModalVisible && (
            <Changepassword
              onSuccess={() => {
                const { dispatch } = this.props;
                if (dispatch) {
                  dispatch({
                    type: 'login/logout',
                  });
                }
              }}
              onCancel={() => {
                this.setState({
                  changePasswordModalVisible: false,
                });
              }}
              changePasswordModalVisible={this.state.changePasswordModalVisible}
            />
          )}
          <HeaderDropdown
            menu={{ items: menuItems, onClick: this.onMenuClick, selectedKeys: [] }}
            overlayClassName={styles.menu}
          >
            <span className={styles.account} title={currentUser.name}>
              <span className={styles.avatar} aria-label={currentUser.name}>
                {currentUser.name.charAt(0).toUpperCase()}
              </span>
            </span>
          </HeaderDropdown>
        </>
      ) : (
        <span className={styles.account}>
          <Spin size="small" />
        </span>
      )
    );
  }
}

export default connect(({ user }: ConnectState) => ({
  currentUser: user.currentUser,
}))(AvatarDropdown);
