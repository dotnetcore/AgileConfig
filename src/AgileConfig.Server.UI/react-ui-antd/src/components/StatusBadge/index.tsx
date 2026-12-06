import React from 'react';
import styles from './index.less';

export type StatusBadgeStatus = 'success' | 'warning' | 'error' | 'default' | 'processing';

export type StatusBadgeProps = {
  status: StatusBadgeStatus;
  /** Shows a leading dot in the status color. */
  dot?: boolean;
  children: React.ReactNode;
  className?: string;
};

/** Tinted pill used for node, sync and snapshot states. */
const StatusBadge: React.FC<StatusBadgeProps> = ({ status, dot = true, children, className }) => (
  <span className={[styles.badge, styles[status], className].filter(Boolean).join(' ')} data-status={status}>
    {dot && <span className={styles.dot} />}
    {children}
  </span>
);

export default StatusBadge;
