import EnvTag from '@/components/EnvTag';
import { hasCategory } from '@/utils/authority';
import { getDayTime } from '@/utils/relativeTime';
import { RightOutlined, SendOutlined } from '@ant-design/icons';
import { Link, useIntl } from '@umijs/max';
import { Empty, Skeleton } from 'antd';
import React, { useEffect, useState } from 'react';
import styles from '../index.less';
import { queryRecentPublishes } from '../service';

export type RecentPublish = {
  id: string;
  appId: string;
  appName?: string;
  env: string;
  version: number;
  log?: string;
  publishUserName?: string;
  publishTime: string;
};

const TOP = 6;

/** Latest publishes across the apps the user can access. */
const RecentPublishes: React.FC = () => {
  const { formatMessage } = useIntl();
  const [items, setItems] = useState<RecentPublish[]>();

  useEffect(() => {
    queryRecentPublishes(TOP)
      .then((res) => setItems(res?.success ? res.data ?? [] : []))
      .catch(() => setItems([]));
  }, []);

  const now = new Date();
  const timeText = (time: string) => {
    const { day, text } = getDayTime(time, now);
    return day === 'yesterday' ? formatMessage({ id: 'pages.home.yesterday' }, { time: text }) : text;
  };

  return (
    <section className={styles.card} data-testid="recent-publishes">
      <header className={styles.cardHead}>
        <h3>
          <SendOutlined className={styles.primaryIcon} />
          {formatMessage({ id: 'pages.home.recentPublishes.title' })}
        </h3>
        {hasCategory('Log') && (
          <div className={styles.cardExtra}>
            <Link to="/logs" className={styles.textLink}>
              {formatMessage({ id: 'pages.home.recentPublishes.allLogs' })}
              <RightOutlined style={{ fontSize: 10 }} />
            </Link>
          </div>
        )}
      </header>
      {items === undefined && (
        <div className={styles.cardBody}>
          <Skeleton active paragraph={{ rows: 3 }} title={false} />
        </div>
      )}
      {items?.length === 0 && (
        <Empty
          className={styles.empty}
          image={Empty.PRESENTED_IMAGE_SIMPLE}
          description={formatMessage({ id: 'pages.home.recentPublishes.empty' })}
        />
      )}
      {!!items?.length && (
        <div className={styles.rows}>
          {items.map((item) => {
            const appName = item.appName || item.appId;
            const note = item.log?.trim() || formatMessage({ id: 'pages.home.recentPublishes.defaultLog' });
            return (
              <div className={styles.row} key={item.id}>
                <EnvTag env={item.env} />
                <div className={styles.stack}>
                  <Link className={styles.rowTitle} to={`/app/config/${item.appId}/${appName}`} title={item.appId}>
                    {appName}
                  </Link>
                  <span className={`${styles.small} ${styles.muted} ${styles.ellipsis}`} title={note}>
                    {note}
                    {item.publishUserName ? ` · ${item.publishUserName}` : ''}
                  </span>
                </div>
                <span className={styles.versionChip}>v{item.version}</span>
                <span className={styles.rowTime} title={item.publishTime}>
                  {timeText(item.publishTime)}
                </span>
              </div>
            );
          })}
        </div>
      )}
    </section>
  );
};

export default RecentPublishes;