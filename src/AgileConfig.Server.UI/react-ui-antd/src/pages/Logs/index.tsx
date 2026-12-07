import PageHeader from '@/components/PageHeader';
import StatusBadge from '@/components/StatusBadge';
import listStyles from '@/styles/listPage.less';
import { RequireFunction } from '@/utils/permission';
import { PageContainer, ProColumns, ProTable } from '@ant-design/pro-components';
import { useIntl } from '@umijs/max';
import React, { useEffect, useState } from 'react';
import { queryApps } from '../Apps/service';
import { queryLogs } from './service';

const logs: React.FC = () => {
  const intl = useIntl();
  const [appEnums, setAppEnums] = useState<Record<string, { text: string }>>();
  const getAppEnums = async () => {
    const result = await queryApps({ sortField: 'createTime', ascOrDesc: 'descend', tableGrouped: false });
    const obj: Record<string, { text: string }> = {};
    result.data.forEach((x: any) => {
      if (x.id && x.name) {
        obj[x.id] = { text: x.name };
      }
    });
    return obj;
  };
  useEffect(() => {
    getAppEnums().then((x) => setAppEnums({ ...x }));
  }, []);

  const columns: ProColumns[] = [
    {
      title: intl.formatMessage({ id: 'pages.logs.table.appname' }),
      dataIndex: 'appId',
      valueType: 'select',
      valueEnum: appEnums,
      render: (_, record) =>
        record.appId ? (
          <div className={listStyles.stack}>
            <span className={listStyles.name}>{appEnums?.[record.appId]?.text ?? record.appId}</span>
            <span className={`${listStyles.mono} ${listStyles.muted}`}>{record.appId}</span>
          </div>
        ) : (
          '-'
        ),
    },
    {
      title: intl.formatMessage({ id: 'pages.logs.table.type' }),
      dataIndex: 'logType',
      valueType: 'select',
      valueEnum: {
        0: {
          text: intl.formatMessage({ id: 'pages.logs.table.type.0' }),
        },
        1: {
          text: intl.formatMessage({ id: 'pages.logs.table.type.1' }),
        },
      },
      render: (_, record) => (
        <StatusBadge status={record.logType === 1 ? 'warning' : 'default'}>
          {intl.formatMessage({ id: `pages.logs.table.type.${record.logType === 1 ? 1 : 0}` })}
        </StatusBadge>
      ),
    },
    {
      title: intl.formatMessage({ id: 'pages.logs.table.time' }),
      dataIndex: 'logTime',
      valueType: 'dateTime',
      search: false,
      className: listStyles.mono,
    },
    {
      title: intl.formatMessage({ id: 'pages.logs.table.time' }),
      dataIndex: 'logTime',
      valueType: 'dateRange',
      hideInTable: true,
      search: {
        transform: (value) => {
          return {
            startTime: value[0],
            endTime: value[1],
          };
        },
      },
    },
    {
      title: intl.formatMessage({ id: 'pages.logs.table.content' }),
      dataIndex: 'logText',
      search: false,
    },
  ];
  return (
    <PageContainer pageHeaderRender={false}>
      <div className={listStyles.page}>
        <PageHeader
          title={intl.formatMessage({ id: 'menu.list.logs-list' })}
          description={intl.formatMessage({ id: 'pages.logs.description' })}
        />
        <RequireFunction
          fn="LOG_READ"
          fallback={
            <div>
              {intl.formatMessage({ id: 'pages.role.permissions.LOG_READ', defaultMessage: 'No log permission' })}
            </div>
          }
        >
          <ProTable
            cardBordered
            options={false}
            search={{ labelWidth: 'auto' }}
            rowKey="id"
            columns={columns}
            request={(params) => queryLogs({ ...params })}
          />
        </RequireFunction>
      </div>
    </PageContainer>
  );
};
export default logs;