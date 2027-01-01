// migrated to RequireFunction for permission gating
import EnvTag from '@/components/EnvTag';
import PageHeader from '@/components/PageHeader';
import listStyles from '@/styles/listPage.less';
import { RequireFunction } from '@/utils/permission';
import { ExclamationCircleOutlined } from '@ant-design/icons';
import { ActionType, PageContainer, ProColumns, ProTable } from '@ant-design/pro-components';
import { Button, message, Modal } from 'antd';
import React, { useRef } from 'react';
import { useIntl } from '@umijs/max';
import { queryNodes } from '../Nodes/service';
import { NodeItem } from '../Nodes/data';
import { queryClients, reloadClientConfigs, clientOffline } from './service';
const { confirm } = Modal;

const clients: React.FC = () => {
  const intl = useIntl();
  const actionRef = useRef<ActionType>();

  const handleClientReload = async (client: any) => {
    const hide = message.loading(intl.formatMessage({ id: 'refreshing' }));
    try {
      const result = await reloadClientConfigs(client.address, client.id);
      hide();
      const success = result.success;
      if (success) {
        message.success(intl.formatMessage({ id: 'refresh_success' }));
      } else {
        message.error(result.message);
      }
      return success;
    } catch (error) {
      hide();
      message.error(intl.formatMessage({ id: 'refresh_fail' }));
      return false;
    }
  };

  const handleClientOffline = async (client: any) => {
    const hide = message.loading(intl.formatMessage({ id: 'disconnecting' }));
    try {
      const result = await clientOffline(client.address, client.id);
      hide();
      const success = result.success;
      if (success) {
        message.success(intl.formatMessage({ id: 'disconnect_success' }));
      } else {
        message.error(result.message);
      }
      return success;
    } catch (error) {
      hide();
      message.error(intl.formatMessage({ id: 'disconnect_fail' }));
      return false;
    }
  };

  const getNodesForSelect = async () => {
    const result = await queryNodes();
    return (result.data as NodeItem[]).map((x) => ({
      value: x.id,
      label: x.role === 'management'
        ? `${x.id} (${intl.formatMessage({ id: 'pages.nodes.roleManagement' })})`
        : x.id,
    }));
  };

  const columns: ProColumns[] = [
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.id',
      }),
      dataIndex: 'id',
      search: false,
      ellipsis: true,
      className: listStyles.mono,
    },
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.node',
      }),
      dataIndex: 'address',
      valueType: 'select',
      request: getNodesForSelect,
      ellipsis: true,
      className: listStyles.mono,
    },
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.env',
      }),
      dataIndex: 'env',
      render: (_, record) => (record.env ? <EnvTag env={record.env} /> : '-'),
    },
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.appid',
      }),
      dataIndex: 'appId',
      className: listStyles.mono,
    },
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.ip',
      }),
      dataIndex: 'ip',
      search: false,
      className: listStyles.mono,
    },
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.name',
      }),
      dataIndex: 'name',
      search: false,
    },
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.tag',
      }),
      dataIndex: 'tag',
      search: false,
    },
    {
      title: intl.formatMessage({
        id: 'pages.client.table.cols.lastRefreshTime',
      }),
      dataIndex: 'lastRefreshTime',
      search: false,
      valueType: 'dateTime',
      tooltip: intl.formatMessage({
        id: 'pages.client.table.cols.lastRefreshTime.tooltip',
      }),
    },
    {
      title: intl.formatMessage({ id: 'pages.client.table.cols.action' }),
      valueType: 'option',
      width: 180,
      render: (text, record) => [
        <RequireFunction fn="CLIENT_REFRESH" key="refresh" fallback={null}>
          <a
            onClick={() => {
              handleClientReload(record);
            }}
          >
            {intl.formatMessage({ id: 'pages.client.table.cols.action.refresh' })}
          </a>
        </RequireFunction>,
        <RequireFunction fn="CLIENT_DISCONNECT" key="disconnect" fallback={null}>
          <Button
            type="link"
            danger
            onClick={() => {
              const msg = intl.formatMessage({ id: 'pages.client.disconnect_message' }) + `【${record.id}】`;
              confirm({
                icon: <ExclamationCircleOutlined />,
                content: msg,
                async onOk() {
                  const success = await handleClientOffline(record);
                  if (success) {
                    actionRef.current?.reload();
                  }
                },
              });
            }}
          >
            {intl.formatMessage({ id: 'pages.client.table.cols.action.disconnect' })}
          </Button>
        </RequireFunction>,
      ],
    },
  ];
  return (
    <PageContainer pageHeaderRender={false}>
      <div className={listStyles.page}>
        <PageHeader
          title={intl.formatMessage({ id: 'pages.client.header.title' })}
          description={intl.formatMessage({ id: 'pages.client.description' })}
        />
        <ProTable
          cardBordered
          search={{
            labelWidth: 'auto',
          }}
          actionRef={actionRef}
          options={false}
          rowKey="id"
          columns={columns}
          request={(params) => queryClients(params)}
        />
      </div>
    </PageContainer>
  );
};
export default clients;
