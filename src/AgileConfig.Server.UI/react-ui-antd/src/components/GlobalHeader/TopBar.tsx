import { RightOutlined } from '@ant-design/icons';
import { RouteContext } from '@ant-design/pro-components';
import { Link, useIntl, useLocation } from '@umijs/max';
import React, { useContext } from 'react';
import DbStatusChip from '@/components/DbStatusChip';
import RightContent from './RightContent';
import styles from './index.less';

type Crumb = { key: string; title: React.ReactNode; path?: string };

const CONFIG_PAGE_PATH = /^\/app\/config\/[^/]+\/([^/]+)\/?$/;

const decodeSegment = (segment: string): string => {
  try {
    return decodeURIComponent(segment);
  } catch {
    return segment;
  }
};

/** Top bar of the side layout: breadcrumb, database state and the user actions. */
const TopBar: React.FC = () => {
  const { formatMessage } = useIntl();
  const { pathname } = useLocation();
  const { currentMenu } = useContext(RouteContext);

  const crumbs: Crumb[] = [];
  const configPage = CONFIG_PAGE_PATH.exec(pathname);
  if (configPage) {
    crumbs.push(
      { key: 'app', title: formatMessage({ id: 'menu.list.app-list' }), path: '/app' },
      { key: 'config', title: decodeSegment(configPage[1]) },
    );
  } else if (currentMenu?.name) {
    crumbs.push({ key: currentMenu.key || currentMenu.path || 'current', title: currentMenu.name });
  }

  return (
    <div className={styles.topBar}>
      <nav className={styles.crumbs} aria-label="breadcrumb">
        {crumbs.map((crumb, index) =>
          index === crumbs.length - 1 ? (
            <b key={crumb.key}>{crumb.title}</b>
          ) : (
            <React.Fragment key={crumb.key}>
              {crumb.path ? <Link to={crumb.path}>{crumb.title}</Link> : <span>{crumb.title}</span>}
              <RightOutlined className={styles.crumbSeparator} />
            </React.Fragment>
          ),
        )}
      </nav>
      <DbStatusChip />
      <RightContent />
    </div>
  );
};

export default TopBar;
