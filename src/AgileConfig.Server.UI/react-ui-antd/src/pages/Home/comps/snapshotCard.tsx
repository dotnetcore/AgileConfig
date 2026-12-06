import StatusBadge from '@/components/StatusBadge';
import { MonoText } from '@/components/HashChip';
import type { NodeItem } from '@/pages/Nodes/data';
import { CameraOutlined } from '@ant-design/icons';
import { useIntl } from '@umijs/max';
import { Typography } from 'antd';
import moment from 'moment';
import React from 'react';
import styles from '../index.less';

export type SnapshotCardProps = {
  management?: NodeItem;
  /** Whether the node serving the console has a usable snapshot; undefined while unknown. */
  ready?: boolean;
  /** Nodes serving clients (management node included) and how many of them serve the current snapshot. */
  servingTotal: number;
  servingSynced: number;
};

/** Current snapshot of the management node and how many serving nodes serve it. */
const SnapshotCard: React.FC<SnapshotCardProps> = ({ management, ready, servingTotal, servingSynced }) => {
  const { formatMessage } = useIntl();
  const version = management?.snapshotVersion;
  const percent = servingTotal > 0 ? (servingSynced / servingTotal) * 100 : 0;

  return (
    <section className={styles.card} data-testid="snapshot-card">
      <header className={styles.cardHead}>
        <h3>
          <CameraOutlined className={styles.primaryIcon} />
          {formatMessage({ id: 'pages.home.snapshot.title' })}
        </h3>
        {ready !== undefined && (
          <div className={styles.cardExtra}>
            <StatusBadge status={ready ? 'success' : 'warning'}>
              {formatMessage({ id: ready ? 'pages.home.snapshot.ready' : 'pages.home.snapshot.notReady' })}
            </StatusBadge>
          </div>
        )}
      </header>
      <div className={styles.cardBody}>
        <div className={styles.muted}>{formatMessage({ id: 'pages.home.snapshot.version' })}</div>
        {version ? (
          <Typography.Text className={styles.hashBig} copyable={{ text: version }} title={version}>
            {version.slice(0, 7)}
            <span className={styles.hashRest}>{version.slice(7, 11)}…</span>
          </Typography.Text>
        ) : (
          <div className={`${styles.hashBig} ${styles.muted}`}>{formatMessage({ id: 'pages.home.snapshot.none' })}</div>
        )}
        <dl className={styles.kv}>
          <dt>{formatMessage({ id: 'pages.home.snapshot.generatedAt' })}</dt>
          <dd>
            {management?.snapshotGeneratedAt ? moment(management.snapshotGeneratedAt).format('YYYY-MM-DD HH:mm:ss') : '-'}
          </dd>
          <dt>{formatMessage({ id: 'pages.home.snapshot.file' })}</dt>
          <dd className={styles.ellipsis} title={management?.snapshotFile}>
            {management?.snapshotFile ? <MonoText className={styles.small}>{management.snapshotFile}</MonoText> : '-'}
          </dd>
          <dt>{formatMessage({ id: 'pages.home.snapshot.progress' })}</dt>
          <dd>
            {servingTotal > 0 ? (
              <>
                <div className={styles.bar} role="progressbar" aria-valuenow={Math.round(percent)} aria-valuemin={0} aria-valuemax={100}>
                  <i style={{ width: `${percent}%` }} />
                </div>
                <span className={`${styles.small} ${styles.muted}`}>
                  {formatMessage(
                    { id: 'pages.home.snapshot.progressText' },
                    { synced: servingSynced, total: servingTotal },
                  )}
                </span>
              </>
            ) : (
              <span className={styles.muted}>{formatMessage({ id: 'pages.home.noServiceNodes' })}</span>
            )}
          </dd>
        </dl>
      </div>
    </section>
  );
};

export default SnapshotCard;
