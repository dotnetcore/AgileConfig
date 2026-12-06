import { getDatabaseNotice, getDbChipState } from '@/components/DatabaseStatusBanner/notice';
import useNodeStatus from '@/components/DatabaseStatusBanner/useNodeStatus';
import { useIntl } from '@umijs/max';
import { Tooltip } from 'antd';
import React from 'react';
import styles from './index.less';

/** Database state of the management node, shown in the top bar. */
const DbStatusChip: React.FC = () => {
  const { formatMessage } = useIntl();
  const { loaded, status } = useNodeStatus();
  const chip = getDbChipState(loaded, status);
  if (!chip) {
    return null;
  }

  const notice = getDatabaseNotice(status);
  const tooltip = notice
    ? [notice.titleId, ...notice.descriptionIds].map((id) => formatMessage({ id })).join(' ')
    : undefined;
  const label = formatMessage({ id: chip.labelId });

  return (
    <Tooltip title={tooltip}>
      <span className={styles.chip} role="status" data-testid="db-status-chip" data-tone={chip.tone}>
        <span className={`${styles.dot} ${styles[chip.tone]}`} />
        {label}
      </span>
    </Tooltip>
  );
};

export default DbStatusChip;
