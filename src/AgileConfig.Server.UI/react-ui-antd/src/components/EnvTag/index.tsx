import { getEnvColor, withAlpha } from '@/utils/envColor';
import { useDarkMode } from '@/utils/theme';
import React from 'react';
import styles from './index.less';

export type EnvTagProps = {
  env: string;
  className?: string;
};

/** Environment name in its environment color, e.g. on the pending-publish bar. */
const EnvTag: React.FC<EnvTagProps> = ({ env, className }) => {
  const color = getEnvColor(env, useDarkMode());
  return (
    <span
      className={[styles.tag, className].filter(Boolean).join(' ')}
      style={{ color, background: withAlpha(color, 0.12) }}
      data-env={env}
    >
      <i className={styles.dot} style={{ background: color }} />
      {env}
    </span>
  );
};

export default EnvTag;
