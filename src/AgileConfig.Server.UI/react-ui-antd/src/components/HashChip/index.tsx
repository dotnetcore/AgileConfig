import { Tooltip, Typography } from 'antd';
import React from 'react';
import styles from './index.less';
import { shortHash } from './shortHash';

export { shortHash };

/** Inline text in the code font, for ids, hashes and file names. */
export const MonoText: React.FC<React.HTMLAttributes<HTMLSpanElement>> = ({ className, ...rest }) => (
  <span className={[styles.mono, className].filter(Boolean).join(' ')} {...rest} />
);

export type HashChipProps = {
  value?: string | null;
  /** Number of leading characters shown; the full value is in the tooltip. */
  length?: number;
  copyable?: boolean;
};

/** Short hash in a bordered mono chip; hover shows the full value. */
const HashChip: React.FC<HashChipProps> = ({ value, length = 7, copyable }) => {
  if (!value) {
    return <span className={styles.empty}>-</span>;
  }
  const chip = (
    <Tooltip title={<span className={styles.full}>{value}</span>}>
      <span className={styles.chip}>{shortHash(value, length)}</span>
    </Tooltip>
  );
  if (!copyable) {
    return chip;
  }
  return (
    <Typography.Text className={styles.copy} copyable={{ text: value }}>
      {chip}
    </Typography.Text>
  );
};

export default HashChip;
