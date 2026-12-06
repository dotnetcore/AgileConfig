import { getEnvColor } from '@/utils/envColor';
import { ConfigProvider, Segmented } from 'antd';
import React from 'react';
import styles from './index.less';

export type EnvSegmentedProps = {
  envs: string[];
  value: string;
  onChange: (env: string) => void;
};

/** Environment switcher; the selected segment is filled with the environment color. */
const EnvSegmented: React.FC<EnvSegmentedProps> = ({ envs, value, onChange }) => (
  <ConfigProvider
    theme={{
      components: {
        Segmented: { itemSelectedBg: getEnvColor(value), itemSelectedColor: '#fff' },
      },
    }}
  >
    <Segmented
      className={styles.segmented}
      data-testid="env-switch"
      value={value}
      onChange={(env) => onChange(env as string)}
      options={envs.map((env) => ({
        value: env,
        label: (
          <span className={styles.item}>
            <i className={styles.dot} style={{ background: env === value ? '#fff' : getEnvColor(env) }} />
            {env}
          </span>
        ),
      }))}
    />
  </ConfigProvider>
);

export default EnvSegmented;
