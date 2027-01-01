import type { MenuDataItem, ProLayoutProps } from '@ant-design/pro-components';
import { getMenuData, getPageTitle } from '@ant-design/pro-components';
import { GithubOutlined } from '@ant-design/icons';
import { Helmet, HelmetProvider } from 'react-helmet-async';
import type { ConnectProps } from '@umijs/max';
import { Outlet, SelectLang, useIntl, connect, FormattedMessage } from '@umijs/max';
import React, { useEffect, useState } from 'react';
import type { ConnectState } from '@/models/connect';
import DatabaseStatusBanner from '@/components/DatabaseStatusBanner';
import { appInfo } from '@/services/system';
import { formatAppVersion, getAppVer, GITHUB_URL } from '@/utils/system';
import logo from '../assets/logo.svg';
import BrandArt from './compos/BrandArt';
import styles from './UserLayout.less';

type UserLayoutRoute = Parameters<typeof getMenuData>[0][number];
type UserLayoutLocation = NonNullable<ProLayoutProps['location']>;

export type UserLayoutProps = {
  breadcrumbNameMap: Record<string, MenuDataItem>;
  children?: React.ReactNode;
  route?: UserLayoutRoute;
  location?: UserLayoutLocation;
} & Partial<ConnectProps>;

/** Frame of the login and initial password pages: brand panel on the left, form on the right. */
const UserLayout: React.FC<UserLayoutProps> = (props) => {
  const {
    route = {
      routes: [],
    },
  } = props;
  const { routes = [] } = route;
  const {
    children,
    location = {
      pathname: '',
    },
  } = props;
  const { formatMessage } = useIntl();
  const { breadcrumb } = getMenuData(routes);
  const title = getPageTitle({
    pathname: location.pathname,
    formatMessage,
    breadcrumb,
    ...props,
  });

  const [appVer, setAppVer] = useState(getAppVer);
  useEffect(() => {
    let active = true;
    appInfo().then((info) => {
      if (active && info?.appVer) {
        setAppVer(info.appVer);
      }
    });
    return () => {
      active = false;
    };
  }, []);
  const version = formatAppVersion(appVer);

  return (
    <HelmetProvider>
      <Helmet>
        <title>{title}</title>
      </Helmet>

      <div className={styles.page}>
        <DatabaseStatusBanner />
        <div className={styles.container}>
          <section className={styles.brand}>
            <div className={styles.brandLogo}>
              <img className={styles.brandMark} src={logo} alt="" />
              AgileConfig
            </div>
            <BrandArt className={styles.art} />
            <h2 className={styles.brandTitle}>
              <FormattedMessage id="pages.layouts.userLayout.brand.title" values={{ br: <br /> }} />
            </h2>
            <p className={styles.brandDesc}>
              <FormattedMessage id="pages.layouts.userLayout.brand.subtitle" />
            </p>
            <div className={styles.brandFoot}>
              {version && <span>{version}</span>}
              <a href={GITHUB_URL} target="_blank" rel="noopener noreferrer">
                <GithubOutlined />
                dotnetcore/AgileConfig
              </a>
            </div>
          </section>
          <main className={styles.formSide}>
            <div className={styles.lang}>
              <SelectLang style={{ width: 32, height: 32, padding: 0, fontSize: 16 }} />
            </div>
            <div className={styles.form}>
              {children ?? <Outlet />}
            </div>
          </main>
        </div>
      </div>
    </HelmetProvider>
  );
};

export default connect(({ settings }: ConnectState) => ({ ...settings }))(UserLayout);
