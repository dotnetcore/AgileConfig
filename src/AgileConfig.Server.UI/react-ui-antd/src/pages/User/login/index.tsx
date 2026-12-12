import { KeyOutlined, SafetyCertificateOutlined, UserOutlined } from '@ant-design/icons';
import React, { useEffect, useState } from 'react';
import { ProForm, ProFormText } from '@ant-design/pro-components';
import { useIntl, connect, FormattedMessage, history } from '@umijs/max';
import type { Dispatch } from '@umijs/max';
import { Button } from 'antd';
import type { StateType } from '@/models/login';
import type { LoginParamsType } from '@/services/login';
import type { ConnectState } from '@/models/connect';
import { sys } from '@/services/system';
import styles from '../components/authForm.less';

export type LoginProps = {
  dispatch: Dispatch;
  userLogin: StateType;
  submitting?: boolean;
};

const Login: React.FC<LoginProps> = (props) => {
  const { submitting } = props;
  const [type] = useState<string>('account');
  const [ssoEnabled, setSsoEnabled] = useState<boolean>(false);
  const [ssoLoginButtonText, setSsoLoginButtonText] = useState<string>();
  const intl = useIntl();

  useEffect(() => {
    sys().then((resp) => {
      if (!resp.passwordInited) {
        history.replace('/user/initPassword');
      }
      setSsoEnabled(resp.ssoEnabled);
      if (resp.ssoButtonText) {
        setSsoLoginButtonText(resp.ssoButtonText);
      }
    });
  }, []);

  const handleSubmit = (values: LoginParamsType) => {
    const { dispatch } = props;
    dispatch({
      type: 'login/login',
      payload: { ...values, type },
    });
  };
  return (
    <div className={styles.main}>
      <div className={styles.head}>
        <h3>
          <FormattedMessage id="pages.login.welcome" />
        </h3>
        <p>
          <FormattedMessage id="pages.login.subtitle" />
        </p>
      </div>
      <ProForm
        isKeyPressSubmit
        requiredMark={false}
        submitter={{
          render: (_, dom) => dom.pop(),
          submitButtonProps: {
            loading: submitting,
            size: 'large',
            block: true,
            autoInsertSpace: false,
          },
          searchConfig: {
            submitText: intl.formatMessage({
              id: 'pages.login.submit',
            }),
          },
        }}
        onFinish={(values) => {
          handleSubmit(values as LoginParamsType);
          return Promise.resolve();
        }}
      >
        <ProFormText
          name="userName"
          label={intl.formatMessage({ id: 'pages.login.username.placeholder' })}
          fieldProps={{
            size: 'large',
            autoComplete: 'username',
            prefix: <UserOutlined />,
          }}
          placeholder={intl.formatMessage({ id: 'pages.login.username.input' })}
          rules={[
            {
              required: true,
              message: <FormattedMessage id="pages.login.username.required" />,
            },
          ]}
        />
        <ProFormText.Password
          name="password"
          label={intl.formatMessage({ id: 'pages.login.password.placeholder' })}
          fieldProps={{
            size: 'large',
            autoComplete: 'current-password',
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
      </ProForm>
      {ssoEnabled && (
        <>
          <div className={styles.or}>
            <FormattedMessage id="pages.login.or" />
          </div>
          <Button size="large" block icon={<SafetyCertificateOutlined />} href="/sso/login">
            {ssoLoginButtonText || intl.formatMessage({ id: 'pages.login.sso' })}
          </Button>
        </>
      )}
    </div>
  );
};

export default connect(({ login, loading }: ConnectState) => ({
  userLogin: login,
  submitting: loading.effects['login/login'],
}))(Login);
