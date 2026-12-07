import { getEnvColor } from '@/utils/envColor';
import { useDarkMode } from '@/utils/theme';
import { ConfigProvider, Segmented } from 'antd';
import React from 'react';
import styles from './index.less';

export type EnvSegmentedProps = {
  envs: string[];
  value: string;
  onChange: (env: string) => void;
};

/** Environment switcher; the selected segment is filled with the environment color. */
const EnvSegmented: React.FC<EnvSegmentedProps> = ({ envs, value, onChange }) => {
  const dark = useDarkMode();
  // The dark palette is light enough that dark text reads better on the selected segment.
  const selectedText = dark ? '#0f0e14' : '#fff';
  return (
    <ConfigProvider
      theme={{
        components: {
          Segmented: { itemSelectedBg: getEnvColor(value, dark), itemSelectedColor: selectedText },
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
              <i
                className={styles.dot}
                style={{ background: env === value ? selectedText : getEnvColor(env, dark) }}
              />
              {env}
            </span>
          ),
        }))}
      />
    </ConfigProvider>
  );
};

export default EnvSegmented;