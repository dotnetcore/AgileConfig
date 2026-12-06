import { KeyOutlined } from '@ant-design/icons';
import { message } from 'antd';
import React, { useEffect } from 'react';
import { ProForm, ProFormText } from '@ant-design/pro-components';
import { useIntl, FormattedMessage, history, getIntl, getLocale } from '@umijs/max';

import styles from '../components/authForm.less';
import type { InitPasswordModel } from './data';
import { initPassword } from './service';

const handleSave = async function name(params: InitPasswordModel) {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({
    id: 'saving'
  }));
  try {
    const result = await initPassword(params);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({
        id: 'pages.initpassword.init_success'
      }));
      history.replace('/user/login');
    } else {
      message.error(result.message);
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({
      id: 'save_fail'
    }));
    return false;
  }
}

const InitPassword: React.FC = () => {
  const intl = useIntl();
  useEffect(() => {
    const msg = intl.formatMessage({
      id: 'pages.initpassword.init_tip',
    })
    message.info(msg);
  }, [])
  return (
    <div className={styles.main}>
      <div className={styles.head}>
        <h3>
          <FormattedMessage id="pages.initpassword.tab" />
        </h3>
        <p>
          <FormattedMessage id="pages.initpassword.subtitle" />
        </p>
      </div>
      <ProForm
        requiredMark={false}
        submitter={{
          render: (_, dom) => dom.pop(),
          submitButtonProps: {
            size: 'large',
            block: true,
            autoInsertSpace: false,
          },
          searchConfig: {
            submitText: intl.formatMessage({
              id: 'pages.initpassword.submit',
            })
          }
        }}
        onFinish={async (values) => {
          await handleSave(values as InitPasswordModel);
        }}
      >
        <ProFormText.Password
          name="password"
          label={intl.formatMessage({ id: 'pages.login.password.placeholder' })}
          fieldProps={{
            size: 'large',
            autoComplete: 'new-password',
            prefix: <KeyOutlined />,
          }}
          placeholder={intl.formatMessage({ id: 'pages.login.password.input' })}
          rules={[
            {
              required: true,
              message: <FormattedMessage id="pages.login.password.required" />,
            },
          ]}
        />
        <ProFormText.Password
          name="confirmPassword"
          label={intl.formatMessage({ id: 'pages.initpassword.ag_password.placeholder' })}
          fieldProps={{
            size: 'large',
            autoComplete: 'new-password',
            prefix: <KeyOutlined />,
          }}
          placeholder={intl.formatMessage({ id: 'pages.initpassword.ag_password.input' })}
          rules={[
            {
              required: true,
              message: <FormattedMessage id="pages.login.password.required" />,
            },
          ]}
        />
      </ProForm>
    </div>
  );
};

export default InitPassword;
