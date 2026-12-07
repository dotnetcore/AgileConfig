import EnvTag from '@/components/EnvTag';
import StatusBadge from '@/components/StatusBadge';
import { useIntl } from '@umijs/max';
import { Button, Drawer, Empty, Spin } from 'antd';
import React, { useEffect, useState } from 'react';
import type { ConfigListItem } from '../data';
import { queryConfigPublishedHistory, queryConfigs } from '../service';
import { editStatusBadge, EditStatus } from '../editStatus';
import styles from './PendingDiff.less';

type PendingChange = ConfigListItem & {
  /** Last published value of an edited item. */
  publishedValue?: string;
};

export type PendingDiffProps = {
  open: boolean;
  appId: string;
  env: string;
  onClose: () => void;
  /** Publish button in the footer; omitted when the user cannot publish. */
  onPublish?: () => void;
};

const MAX_ITEMS = 500;

/** Drawer listing every pending change of an environment with its old and new value. */
const PendingDiff: React.FC<PendingDiffProps> = ({ open, appId, env, onClose, onPublish }) => {
  const intl = useIntl();
  const [loading, setLoading] = useState(false);
  const [changes, setChanges] = useState<PendingChange[]>([]);

  useEffect(() => {
    if (!open) {
      return;
    }
    let cancelled = false;
    const load = async () => {
      setLoading(true);
      try {
        const result = await queryConfigs(appId, env, {
          onlineStatus: 0,
          sortField: 'group',
          ascOrDesc: 'ascend',
          current: 1,
          pageSize: MAX_ITEMS,
        });
        const pending: ConfigListItem[] = (result?.data ?? []).filter(
          (x: ConfigListItem) => x.editStatus !== EditStatus.Commit,
        );
        const withHistory = await Promise.all(
          pending.map(async (item): Promise<PendingChange> => {
            if (item.editStatus !== EditStatus.Edit) {
              return item;
            }
            const history = await queryConfigPublishedHistory(item, env);
            return { ...item, publishedValue: history?.data?.[0]?.config?.value };
          }),
        );
        if (!cancelled) {
          setChanges(withHistory);
        }
      } finally {
        if (!cancelled) {
          setLoading(false);
        }
      }
    };
    load();
    return () => {
      cancelled = true;
    };
  }, [open, appId, env]);

  const renderValue = (value: string | undefined, kind: 'old' | 'new') => (
    <div className={[styles.line, kind === 'old' ? styles.old : styles.new].join(' ')}>
      <span className={styles.sign}>{kind === 'old' ? '-' : '+'}</span>
      <span className={styles.text}>{value ?? ''}</span>
    </div>
  );

  return (
    <Drawer
      open={open}
      onClose={onClose}
      size={640}
      title={
        <span className={styles.title}>
          {intl.formatMessage({ id: 'pages.configs.diff.title' })}
          <EnvTag env={env} />
        </span>
      }
      extra={
        onPublish && changes.length > 0 ? (
          <Button type="primary" onClick={onPublish}>
            {intl.formatMessage({ id: 'pages.configs.pending.publish_to' }, { env })}
          </Button>
        ) : null
      }
    >
      <Spin spinning={loading}>
        {changes.length === 0 && !loading ? (
          <Empty description={intl.formatMessage({ id: 'pages.configs.diff.empty' })} />
        ) : (
          <div className={styles.list}>
            {changes.map((item) => {
              const badge = editStatusBadge(item.editStatus);
              return (
                <div key={item.id} className={[styles.item, styles[badge.status]].join(' ')}>
                  <div className={styles.head}>
                    <span className={styles.key}>
                      {item.group ? `${item.group}:` : ''}
                      {item.key}
                    </span>
                    <StatusBadge status={badge.status}>{intl.formatMessage({ id: badge.labelId })}</StatusBadge>
                  </div>
                  <div className={styles.diff}>
                    {item.editStatus === EditStatus.Edit && renderValue(item.publishedValue, 'old')}
                    {item.editStatus === EditStatus.Deleted
                      ? renderValue(item.value, 'old')
                      : renderValue(item.value, 'new')}
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </Spin>
    </Drawer>
  );
};

export default PendingDiff;
