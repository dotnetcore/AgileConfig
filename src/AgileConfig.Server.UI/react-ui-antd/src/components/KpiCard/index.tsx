import { Link } from '@umijs/max';
import React from 'react';
import styles from './index.less';

export type KpiCardProps = {
  icon: React.ReactNode;
  label: React.ReactNode;
  value: React.ReactNode;
  /** Smaller text after the value, e.g. "/ 4". */
  suffix?: React.ReactNode;
  /** Secondary line under the value, e.g. "all online". */
  sub?: React.ReactNode;
  /** Status dot before the secondary line. */
  subTone?: 'ok' | 'warn' | 'err';
  to?: string;
};

/** White summary card with a primary-tinted icon block. */
const KpiCard: React.FC<KpiCardProps> = ({ icon, label, value, suffix, sub, subTone, to }) => {
  const body = (
    <>
      <div className={styles.head}>
        <span className={styles.label}>{label}</span>
        <span className={styles.icon}>{icon}</span>
      </div>
      <div className={styles.value}>
        {value}
        {suffix !== undefined && <small>{suffix}</small>}
      </div>
      {sub !== undefined && (
        <div className={styles.sub}>
          {subTone && <span className={`${styles.dot} ${styles[subTone]}`} />}
          {sub}
        </div>
      )}
    </>
  );
  return to ? (
    <Link to={to} className={`${styles.card} ${styles.link}`}>
      {body}
    </Link>
  ) : (
    <div className={styles.card}>{body}</div>
  );
};

export default KpiCard;
