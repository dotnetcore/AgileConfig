import type { MenuDataItem, ProLayoutProps } from '@ant-design/pro-components';
import { ProLayout } from '@ant-design/pro-components';
import {
  AppstoreOutlined,
  BarsOutlined,
  CloudOutlined,
  DashboardOutlined,
  DatabaseOutlined,
  GithubOutlined,
  SafetyCertificateOutlined,
  ShrinkOutlined,
  TableOutlined,
  UserOutlined,
} from '@ant-design/icons';
import React, { useEffect, useMemo, useRef, useCallback } from 'react';
import type { Dispatch } from '@umijs/max';
import { Link, Outlet, useIntl, useLocation, connect, history } from '@umijs/max';
import { Result, Button } from 'antd';
import { getCategories } from '@/utils/authority';
import Authorized from '@/utils/Authorized';
import { formatAppVersion, getAppVer, GITHUB_URL } from '@/utils/system';
import TopBar from '@/components/GlobalHeader/TopBar';
import DatabaseStatusBanner from '@/components/DatabaseStatusBanner';
import type { ConnectState } from '@/models/connect';
import { getMatchMenu } from '@umijs/route-utils';
import logo from '../assets/logo.svg';
import type { DefaultSettings } from '../../config/defaultSettings';
import routes from '../../config/routes';
import { groupMenuRoutes, pruneEmptyGroups } from './menuGroups';
import styles from './BasicLayout.less';

const securityRoute = routes[0].routes?.find(
  (route) => route.component === '../layouts/SecurityLayout',
);
const basicRoute = securityRoute && 'routes' in securityRoute
  ? securityRoute.routes.find((route) => route.component === '../layouts/BasicLayout')
  : undefined;
const menuIcons: Record<string, React.ReactNode> = {
  Appstore: <AppstoreOutlined />,
  Bars: <BarsOutlined />,
  Cloud: <CloudOutlined />,
  Dashboard: <DashboardOutlined />,
  Database: <DatabaseOutlined />,
  SafetyCertificate: <SafetyCertificateOutlined />,
  Shrink: <ShrinkOutlined />,
  Table: <TableOutlined />,
  User: <UserOutlined />,
};
const layoutRoute = {
  routes: basicRoute && 'routes' in basicRoute
    ? groupMenuRoutes(basicRoute.routes || [], (icon) => menuIcons[icon as string])
    : [],
} as ProLayoutProps['route'];

const layoutSpacingToken: ProLayoutProps['token'] = {
  pageContainer: {
    paddingInlinePageContainerContent: 28,
    paddingBlockPageContainerContent: 24,
  },
};
const lightLayoutToken: ProLayoutProps['token'] = {
  ...layoutSpacingToken,
  bgLayout: '#f6f6f9',
  sider: {
    colorMenuBackground: '#fff',
    colorMenuItemDivider: 'transparent',
    colorBgMenuItemHover: '#fafafc',
    colorBgMenuItemSelected: '#f6efff',
    colorTextMenu: '#55536a',
    colorTextMenuItemHover: '#1d1b26',
    colorTextMenuSelected: '#722ed1',
    colorTextMenuActive: '#1d1b26',
    menuHeight: 36,
  },
};
const darkLayoutToken: ProLayoutProps['token'] = {
  ...layoutSpacingToken,
  bgLayout: '#0f0e14',
  colorTextAppListIcon: '#b4b1c4',
  sider: {
    colorMenuBackground: '#13121a',
    colorMenuItemDivider: 'transparent',
    colorBgMenuItemHover: 'rgba(255, 255, 255, 0.04)',
    colorBgMenuItemSelected: 'rgba(154, 92, 230, 0.16)',
    colorTextMenu: '#b4b1c4',
    colorTextMenuItemHover: '#ecebf3',
    colorTextMenuSelected: '#c9a3f5',
    colorTextMenuActive: '#ecebf3',
    colorTextMenuTitle: '#ecebf3',
    colorTextMenuSecondary: '#7f7c92',
    colorTextCollapsedButton: '#b4b1c4',
    colorTextCollapsedButtonHover: '#ecebf3',
    colorBgCollapsedButton: '#1d1c25',
    menuHeight: 36,
  },
};
const noMatch = (
  <Result
    status={403}
    title="403"
    subTitle="Sorry, you are not authorized to access this page."
    extra={
      <Button type="primary">
        <Link to="/user/login">Go Login</Link>
      </Button>
    }
  />
);
export type BasicLayoutProps = {
  breadcrumbNameMap: Record<string, MenuDataItem>;
  route?: ProLayoutProps['route'] & {
    authority: string[];
  };
  categories?: string[];
  appVer?: string;
  settings: DefaultSettings;
  dispatch: Dispatch;
} & ProLayoutProps;
export type BasicLayoutContext = { [K in 'location']: BasicLayoutProps[K] } & {
  breadcrumbNameMap: Record<string, MenuDataItem>;
};
/** Use Authorized check all menu item */

const BasicLayout: React.FC<BasicLayoutProps> = (props) => {
  const currentLocation = useLocation();
  const {
    dispatch,
    children,
    settings,
    appVer,
  } = props;
  const location = props.location || currentLocation;

  // keep categories in props to force re-render when user changes; fall back to persisted storage to avoid empty menu during bootstrap
  const categories = useMemo<string[]>(() => {
    if (props.categories && props.categories.length) {
      return props.categories;
    }
    return getCategories();
  }, [props.categories]);

  // Filter menu by categories stored from login (e.g., Application, Configuration, Node, Client, User, Role, Service, System)
  const menuDataRender = useCallback(
    (menuList: MenuDataItem[]): MenuDataItem[] => {
      const cats = categories || [];
      console.log('menuDataRender categories=', cats);
      return pruneEmptyGroups(
        menuList
          .filter((m) => {
            // category filter
            const category = (m as any).category;
            if (category && !cats.includes(category)) return false;

            return true;
          })
          .map((item) => {
            const localItem = {
              ...item,
              children: item.children ? menuDataRender(item.children) : undefined,
            };
            return Authorized.check(item.authority, localItem, null) as MenuDataItem;
          }),
      );
    },
    [categories],
  );

  const menuDataRef = useRef<MenuDataItem[]>([]);

  useEffect(() => {
    if (dispatch) {
      dispatch({
        type: 'user/fetchCurrent',
      });
    }
  }, []);

  /** Init variables */

  const handleMenuCollapse = (payload: boolean): void => {
    if (dispatch) {
      dispatch({
        type: 'global/changeLayoutCollapsed',
        payload,
      });
    }
  };
  // get children authority
  const authorized = useMemo(
    () =>
      getMatchMenu(location.pathname || '/', menuDataRef.current).pop() || {
        authority: undefined,
      },
    [location.pathname],
  );

  const { formatMessage } = useIntl();
  const { darkMode } = settings;
  const version = formatAppVersion(appVer || getAppVer());

  return (
    <ProLayout
      key={`pro-layout-`}
      logo={logo}
      formatMessage={formatMessage}
      {...props}
      {...settings}
      className={styles.layout}
      siderWidth={232}
      token={darkMode ? darkLayoutToken : lightLayoutToken}
      contentStyle={{ padding: 0 }}
      route={props.route || layoutRoute}
      location={location}
      navTheme={darkMode ? 'realDark' : settings.navTheme}
      onCollapse={handleMenuCollapse}
      onMenuHeaderClick={() => history.push('/')}
      menuProps={{ inlineIndent: 10 }}
      menuItemRender={(menuItemProps, defaultDom) => {
        if (
          menuItemProps.isUrl ||
          !menuItemProps.path ||
          location.pathname === menuItemProps.path
        ) {
          return defaultDom;
        }
        return <Link to={menuItemProps.path}>{defaultDom}</Link>;
      }}
      // The top bar renders the breadcrumb, so pages keep no breadcrumb of their own.
      breadcrumbRender={() => []}
      footerRender={false}
      menuFooterRender={(menuProps) =>
        menuProps?.collapsed ? undefined : (
          <div className={styles.siderFoot}>
            <span>{version}</span>
            <a href={GITHUB_URL} target="_blank" rel="noopener noreferrer" title="GitHub" aria-label="GitHub">
              <GithubOutlined />
            </a>
          </div>
        )
      }
      menuDataRender={menuDataRender}
      postMenuData={(menuData) => {
        menuDataRef.current = menuData || [];
        return menuData || [];
      }}
    >
      <TopBar />
      <DatabaseStatusBanner />
      <Authorized authority={authorized!.authority} noMatch={noMatch}>
        {children ?? <Outlet />}
      </Authorized>
    </ProLayout>
  );
};

export default connect(({ global, settings, user }: ConnectState) => ({
  collapsed: global.collapsed,
  settings,
  categories: user.currentUser?.currentCategories,
  appVer: user.currentUser?.appVer,
}))(BasicLayout);
