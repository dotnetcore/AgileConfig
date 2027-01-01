import { getAppAvatarColor, getVisitApps } from '@/utils/latestVisitApps';
import { formatRelativeTime } from '@/utils/relativeTime';
import { HistoryOutlined } from '@ant-design/icons';
import { getLocale, Link, useIntl } from '@umijs/max';
import { Empty } from 'antd';
import React, { useState } from 'react';
import styles from '../index.less';

/** Apps whose configuration the user opened last, kept in this browser. */
const LatestVisitApps: React.FC = () => {
  const { formatMessage } = useIntl();
  const [apps] = useState(getVisitApps);
  const now = Date.now();

  return (
    <section className={styles.card} data-testid="recent-visits">
      <header className={styles.cardHead}>
        <h3>
          <HistoryOutlined className={styles.primaryIcon} />
          {formatMessage({ id: 'pages.home.recentVisit' })}
        </h3>
      </header>
      {apps.length === 0 ? (
        <Empty
          className={styles.empty}
          image={Empty.PRESENTED_IMAGE_SIMPLE}
          description={formatMessage({ id: 'pages.home.recentVisit.empty' })}
        />
      ) : (
        <div className={styles.rows}>
          {apps.map((app) => (
            <Link className={styles.row} key={app.appId} to={`/app/config/${app.appId}/${app.appName}`}>
              <span className={styles.appAvatar} style={{ background: getAppAvatarColor(app.appId) }}>
                {(app.appName || app.appId).charAt(0).toUpperCase()}
              </span>
              <div className={styles.stack}>
                <b className={`${styles.rowTitle} ${styles.ellipsis}`}>{app.appName}</b>
                <span className={`${styles.small} ${styles.muted} ${styles.mono} ${styles.ellipsis}`}>
                  {app.appId}
                </span>
              </div>
              {app.visitedAt && (
                <span className={styles.rowTime}>{formatRelativeTime(app.visitedAt, now, getLocale())}</span>
              )}
            </Link>
          ))}
        </div>
      )}
    </section>
  );
};

export default LatestVisitApps;