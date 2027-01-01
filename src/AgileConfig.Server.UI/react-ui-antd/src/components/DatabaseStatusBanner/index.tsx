import { useIntl } from '@umijs/max';
import { Alert } from 'antd';
import React from 'react';
import { getDatabaseNotice } from './notice';
import useNodeStatus from './useNodeStatus';

/** Tells console users when the management node cannot reach its database. */
const DatabaseStatusBanner: React.FC = () => {
  const { formatMessage } = useIntl();
  const { status } = useNodeStatus();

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
