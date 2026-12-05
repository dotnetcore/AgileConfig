import { status as fetchStatus } from '@/services/system';
import { useIntl } from '@umijs/max';
import { Alert } from 'antd';
import React, { useEffect, useState } from 'react';
import type { NodeStatus } from './notice';
import { getDatabaseNotice, SERVICE_UNAVAILABLE_EVENT } from './notice';

const POLL_INTERVAL_MS = 15000;

/** Tells console users when the management node cannot reach its database. */
const DatabaseStatusBanner: React.FC = () => {
  const { formatMessage } = useIntl();
  const [status, setStatus] = useState<NodeStatus>();

  useEffect(() => {
    let active = true;
    let pending = false;
    const refresh = async () => {
      if (pending) return;
      pending = true;
      try {
        const result = await fetchStatus();
        if (active) setStatus(result);
      } catch {
        if (active) setStatus(undefined);
      } finally {
        pending = false;
      }
    };

    refresh();
    const timer = window.setInterval(refresh, POLL_INTERVAL_MS);
    window.addEventListener(SERVICE_UNAVAILABLE_EVENT, refresh);
    return () => {
      active = false;
      window.clearInterval(timer);
      window.removeEventListener(SERVICE_UNAVAILABLE_EVENT, refresh);
    };
  }, []);

  const notice = getDatabaseNotice(status);
  if (!notice) {
    return null;
  }
  return (
    <Alert
      banner
      showIcon
      type={notice.type}
      title={formatMessage({ id: notice.titleId })}
      description={notice.descriptionIds.map((id) => formatMessage({ id })).join(' ')}
    />
  );
};

export default DatabaseStatusBanner;
