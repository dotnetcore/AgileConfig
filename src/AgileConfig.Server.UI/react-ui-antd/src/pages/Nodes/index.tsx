import { ExclamationCircleOutlined } from '@ant-design/icons';
import type { ActionType, ProColumns } from '@ant-design/pro-components';
import { PageContainer, ProTable } from '@ant-design/pro-components';
import { Button, message, Modal } from 'antd';
import HashChip from '@/components/HashChip';
import StatusBadge from '@/components/StatusBadge';
import { RequireFunction } from '@/utils/permission';
import React, { useRef } from 'react';
import type { NodeItem } from './data';
import { queryNodes, allClientReload } from './service';
import { useIntl } from '@umijs/max';

const { confirm } = Modal;

const NodeList: React.FC = () => {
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
        id: 'pages.nodes.management',
      }),
      dataIndex: 'role',
      render: (_, record) =>
        record.role === 'management' ? (
          <StatusBadge status="processing" dot={false}>
            {intl.formatMessage({ id: 'pages.nodes.management.yes' })}
          </StatusBadge>
        ) : (
          <StatusBadge status="default" dot={false}>
            {intl.formatMessage({ id: 'pages.nodes.management.no' })}
          </StatusBadge>
        ),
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
        id: 'pages.nodes.snapshotVersion',
      }),
      dataIndex: 'snapshotVersion',
      render: (_, record) => <HashChip value={record.snapshotVersion} copyable />,
    },
    {
      title: intl.formatMessage({
        id: 'pages.nodes.status',
      }),
      dataIndex: 'online',
      // Only online or offline here; the home page topology shows the snapshot sync state.
      render: (_, record) => (
        <span data-testid="node-status" data-online={record.online}>
          <StatusBadge status={record.online ? 'success' : 'default'}>
            {intl.formatMessage({ id: record.online ? 'pages.nodes.statusOnline' : 'pages.nodes.statusOffline' })}
          </StatusBadge>
        </span>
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

export default NodeList;