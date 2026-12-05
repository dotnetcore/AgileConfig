import { ExclamationCircleOutlined } from '@ant-design/icons';
import { ActionType, PageContainer, ProColumns, ProTable } from '@ant-design/pro-components';
import { Badge, Button, message, Modal } from 'antd';
import { RequireFunction } from '@/utils/permission';
import React, { useRef } from 'react';
import { NodeItem } from './data';
import { queryNodes, allClientReload } from './service';
import { useIntl } from '@umijs/max';

const { confirm } = Modal;

const nodeList: React.FC = () => {
  const intl = useIntl();
  const actionRef = useRef<ActionType>();

  const handleReload = async (nodeId?: string) => {
    const hide = message.loading(intl.formatMessage({
      id: 'refreshing'
    }));
    try {
      const result = await allClientReload(nodeId);
      hide();
      const success = result.success;
      if (success) {
        message.success(intl.formatMessage({
          id: 'refresh_success'
        }));
      } else {
        message.error(result.message);
      }
      return success;
    } catch (error) {
      hide();
      message.error(intl.formatMessage({
        id: 'refresh_fail'
      }));
      return false;
    }
  };

  const columns: ProColumns<NodeItem>[] = [
    {
      title: intl.formatMessage({
        id: 'pages.nodes.role',
      }),
      dataIndex: 'role',
      valueEnum: {
        management: {
          text: intl.formatMessage({
            id: 'pages.nodes.roleManagement',
          }),
        },
        service: {
          text: intl.formatMessage({
            id: 'pages.nodes.roleService',
          }),
        },
      },
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.id',
      }),
      dataIndex: 'id',
      copyable: true,
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.address',
      }),
      dataIndex: 'address',
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.snapshotVersion',
      }),
      dataIndex: 'snapshotVersion',
      ellipsis: true,
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.clientCount',
      }),
      dataIndex: 'clientCount',
      tooltip: intl.formatMessage({
        id: 'pages.nodes.clientCountTooltip',
      }),
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.connectedAt',
      }),
      dataIndex: 'connectedAt',
      valueType: 'dateTime',
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.lastHeartbeatAt',
      }),
      dataIndex: 'lastHeartbeatAt',
      valueType: 'dateTime',
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.lastReportAt',
      }),
      dataIndex: 'lastReportAt',
      valueType: 'dateTime',
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.status',
      }),
      dataIndex: 'online',
      render: (_, record) => (
        <Badge
          status={record.online ? 'processing' : 'default'}
          text={intl.formatMessage({
            id: record.online ? 'pages.nodes.statusOnline' : 'pages.nodes.statusOffline',
          })}
        />
      ),
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.operation',
      }),
      dataIndex: 'option',
      valueType: 'option',
      render: (_, record) => [
        <RequireFunction fn="CLIENT_REFRESH" key="reload" fallback={null}>
          <a
            onClick={() => {
              confirm({
                title: intl.formatMessage({ id: 'pages.nodes.reload' }),
                icon: <ExclamationCircleOutlined />,
                content: intl.formatMessage({ id: 'pages.nodes.reloadContent' }) + `【${record.id}】`,
                onOk() {
                  handleReload(record.id);
                },
              });
            }}
          >
            {intl.formatMessage({ id: 'pages.nodes.reload' })}
          </a>
        </RequireFunction>,
      ],
    },
  ];

  return (
    <PageContainer>
      <ProTable<NodeItem>
        headerTitle={intl.formatMessage({
          id: 'pages.nodes.title',
        })}
        tooltip={intl.formatMessage({
          id: 'pages.nodes.tooltip',
        })}
        actionRef={actionRef}
        rowKey="id"
        search={false}
        pagination={false}
        toolBarRender={() => [
          <RequireFunction fn="CLIENT_REFRESH" key="reload" fallback={null}>
            <RequireFunction fn="NODE_READ" fallback={null}>
              <Button type="primary" onClick={() => {
                confirm({
                  title: intl.formatMessage({ id: 'pages.nodes.reloadAll' }),
                  icon: <ExclamationCircleOutlined />,
                  content: intl.formatMessage({ id: 'pages.nodes.reloadAllContent' }),
                  onOk() { handleReload(); },
                });
              }}>
                {intl.formatMessage({ id: 'pages.nodes.reloadAll' })}
              </Button>
            </RequireFunction>
          </RequireFunction>,
        ]}
        request={queryNodes}
        columns={columns}
      />
    </PageContainer>
  );
};

export default nodeList;