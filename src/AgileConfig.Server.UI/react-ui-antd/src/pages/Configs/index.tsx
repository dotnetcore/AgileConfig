import {
  CheckCircleOutlined,
  DeleteOutlined,
  DiffOutlined,
  DownOutlined,
  HistoryOutlined,
  PlusOutlined,
  RollbackOutlined,
  SendOutlined,
  UploadOutlined,
} from '@ant-design/icons';
import { ActionType, ModalForm, PageContainer, ProColumns, ProFormText, ProFormTextArea, ProTable, TableDropdown } from '@ant-design/pro-components';
import { Button, Drawer, Dropdown, FormInstance, Input, List, message, Modal, Typography } from 'antd';
import React, { useState, useRef, useEffect } from 'react';
import UpdateForm from './comps/updateForm';
import { ConfigListItem, PublishDetialConfig } from './data';
import { queryConfigs, delConfig,delConfigs, addConfig, editConfig, queryConfigPublishedHistory, getWaitPublishStatus, publish, cancelEdit, exportJson, cancelSomeEdit } from './service';
import moment from 'moment';
import styles from './index.less';
import JsonImport from './comps/JsonImport';
import { connect, getIntl, getLocale, useIntl, useParams } from '@umijs/max';
import { checkUserPermission } from '@/components/Authorized/AuthorizedElement';
import { RequireFunction } from '@/utils/permission';
import functionKeys from '@/models/functionKeys';

const { Text } = Typography;
import VersionHistory from './comps/versionHistory';
import { getFunctions } from '@/utils/authority';
import EnvSync from './comps/EnvSync';
import JsonEditor from './comps/JsonEditor';
import TextEditor from './comps/TextEditor';
import { getEnvList } from '@/utils/system';
import { saveVisitApp } from '@/utils/latestVisitApps';
import type { ConnectState } from '@/models/connect';
import PageHeader from '@/components/PageHeader';
import HashChip from '@/components/HashChip';
import StatusBadge from '@/components/StatusBadge';
import EnvTag from '@/components/EnvTag';
import EnvSegmented from '@/components/EnvSegmented';
import { getApp } from '@/pages/Apps/service';
import PendingDiff from './comps/PendingDiff';
import { editStatusBadge, EditStatus } from './editStatus';

const { TextArea } = Input;
const { confirm } = Modal;

const handlePublish = async (appId: string, ids:string[], log:string, env:string) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({id:'pages.configs.publishing'}));
  try {
    const result = await publish(appId, ids, log, env);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({id:'pages.configs.publish_success'}));
    } else {
      message.error(intl.formatMessage({id:'pages.configs.publish_fail'}));
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({id:'pages.configs.publish_fail'}));
    return false;
  }
};

const handleDel = async (fields: ConfigListItem, env:string) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({id:'deleting'}));
  try {
    const result = await delConfig({ ...fields }, env);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({id:'delete_success'}));
    } else {
      message.error(intl.formatMessage({id:'delete_fail'}));
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({id:'delete_fail'}));
    return false;
  }
};
const handleDelSome = async (configs: ConfigListItem[], env: string):Promise<boolean> => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({id:'deleting'}));
  try {
    const result = await delConfigs(configs, env);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({id:'delete_success'}));
    } else {
      message.error(intl.formatMessage({id:'delete_fail'}));
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({id:'delete_fail'}));
    return false;
  }
};
const handleCancelEditSome = async (configs: ConfigListItem[], env: string):Promise<boolean> => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({
    id: 'pages.configs.canceling'
  }));
  try {
    const result = await cancelSomeEdit(configs.map(x=>x.id), env);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({
        id: 'pages.configs.cancel_success'
      }));
    } else {
      message.error(intl.formatMessage({
        id: 'pages.configs.cancel_fail'
      }));
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({
      id: 'pages.configs.cancel_fail'
    }));
    return false;
  }
};
const handleAdd = async (fields: ConfigListItem, env:string) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({id:'saving'}));
  try {
    const result = await addConfig({ ...fields }, env);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({id:'save_success'}));
    } else {
      message.error(result.message);
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({id:'save_fail'}));
    return false;
  }
};
const handleEdit = async (config: ConfigListItem, env:string) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({id:'saving'}));
  try {
    const result = await editConfig({ ...config }, env);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({id:'save_success'}));
    } else {
      message.error(result.message);
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({id:'save_fail'}));
    return false;
  }
};


const handleCancelEdit = async (id: string, env:string) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({
    id: 'pages.configs.canceling'
  }));
  try {
    const result = await cancelEdit(id, env);
    hide();
    const success = result.success;
    if (success) {
      message.success(intl.formatMessage({
        id: 'pages.configs.cancel_success'
      }));
    } else {
      message.error(result.message);
    }
    return success;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({
      id: 'pages.configs.cancel_fail'
    }));
    return false;
  }
}

const handleExportJson = async (appId: string, env:string) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({id:'pages.configs.exporting'}));
  try {
    const file = await exportJson(appId, env);
    hide();
    var fileURL = URL.createObjectURL(file);
    var a = document.createElement('a');
    a.href = fileURL;
    a.target = '_blank';
    a.download = appId+'.jsonc';
    document.body.appendChild(a);
    a.click();
    URL.revokeObjectURL(a.href);
    document.body.removeChild(a);
    return true;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({id:'pages.configs.export_fail'}));
    return false;
  }
}

type ConfigsProps = {
  darkMode: boolean;
};

const Configs: React.FC<ConfigsProps> = (props) => {
  const { darkMode } = props;
  const { app_id: appId = '', app_name: appName = '' } = useParams<{
    app_id: string;
    app_name: string;
  }>();
  useEffect(()=>{
    saveVisitApp(appId,appName);
  },[appId, appName]);
  const [createModalVisible, setCreateModalVisible] = useState<boolean>(false);
  const [updateModalVisible, setUpdateModalVisible] = useState<boolean>(false);
  const [modifyLogsModalVisible, setmodifyLogsModalVisible] = useState<boolean>(false);
  const [jsonImportFormModalVisible, setjsonImportFormModalVisible] = useState<boolean>(false);
  const [versionHistoryFormModalVisible, setVersionHistoryFormModalVisible] = useState<boolean>(false);
  const [jsonEditorVisible, setJsonEditorVisible] = useState<boolean>(false);
  const [textEditorVisible, setTextEditorVisible] = useState<boolean>(false);
  const [EnvSyncModalVisible, setEnvSyncModalVisible] = useState<boolean>(false);
  const [currentRow, setCurrentRow] = useState<ConfigListItem>();
  const [selectedRowsState, setSelectedRows] = useState<ConfigListItem[]>([]);
  const [configPublishedHistory, setModifyLogs] = useState<PublishDetialConfig[]>([]);
  const [waitPublishStatus, setWaitPublishStatus] = useState<{
    addCount: number,
    editCount: number,
    deleteCount: number
  }>({
    addCount: 0,
    editCount: 0,
    deleteCount: 0
  });
  const envList = getEnvList();
  const [currentEnv, setCurrentEnv] = useState<string>(envList[0]);
  const [tableData, setTableData] = useState<ConfigListItem[]>([]);
  const [diffVisible, setDiffVisible] = useState<boolean>(false);
  const [appPublic, setAppPublic] = useState<boolean>();
  const actionRef = useRef<ActionType>();
  const addFormRef = useRef<FormInstance>();
  const envChanged = useRef(false);
  let _publishLog:string = '';
  const intl = useIntl();
  const canPublish = checkUserPermission(getFunctions(), functionKeys.Config_Publish, appId);
  useEffect(() => {
    getWaitPublishStatus(appId, currentEnv).then(x => {
      if (x.success) {
        setWaitPublishStatus(x.data);
      }      
    })
  }, [tableData]);
  useEffect(() => {
    // app/get answers 403 without App_Read, and the request helper redirects to login on 403.
    if (!checkUserPermission(getFunctions(), functionKeys.App_Read, appId)) {
      return;
    }
    getApp(appId).then((x) => {
      if (x?.success && x.data) {
        setAppPublic(!!x.data.inheritanced);
      }
    });
  }, [appId]);
  useEffect(() => {
    // Reload after the render that switched the environment, so the table request sees the new one.
    if (!envChanged.current) {
      return;
    }
    envChanged.current = false;
    setSelectedRows([]);
    actionRef.current?.reloadAndRest?.();
  }, [currentEnv]);
  const pendingCount =
    waitPublishStatus.addCount + waitPublishStatus.editCount + waitPublishStatus.deleteCount;
  const selectedPending = selectedRowsState.filter((x) => x.editStatus !== EditStatus.Commit);

  const publish = (appId: string, all = false) => {
    const rows = all ? [] : selectedPending.map(x=>x.id);
    const isPublishAll = rows.length === 0;
    const msg = isPublishAll ? intl.formatMessage({id:'pages.configs.table.cols.action.publish'}) : intl.formatMessage({id:'pages.configs.confirm_publish_current'});
    _publishLog = '';
    confirm({
      content: <div>
        {
          intl.formatMessage({id:'pages.configs.confirm_publish_current'}) + `【${msg}】` + intl.formatMessage({id:'pages.configs.confirm_publish_wait_items'})
        }
        <br />
        <br />
        {/* showCount is positioned below the textarea; keep room for it above the buttons. */}
        <div style={{ marginBottom: 24 }}>
         <TextArea autoSize placeholder={intl.formatMessage({
           id: 'pages.configs.publish_log_placeholder'
         })} maxLength={50} showCount={true}
          onChange={(e)=>{
            _publishLog = e.target.value;
          }}
         >
         </TextArea>
        </div>
      </div>,
      onOk: async () => {

        const result = await handlePublish(appId, rows, _publishLog, currentEnv);
        if (result && actionRef.current) {
          setDiffVisible(false);
          if (actionRef.current?.clearSelected){
            actionRef.current?.clearSelected();
          }
          actionRef.current?.reload();
        }
      }
    });
  }

  const delConfig = (config: ConfigListItem) => {
    const confirmMsg = intl.formatMessage({id:'pages.config.confirm_delete'});
    confirm({
      content: confirmMsg + `【${config.key}】？`,
      onOk: async () => {
        const result = await handleDel(config, currentEnv);
        if (result) {
          actionRef.current?.reload();
        }
      }
    });
  }

  const columns: ProColumns<ConfigListItem>[] = [
 
    {
      title: intl.formatMessage({id:'pages.configs.table.cols.g'}),
      dataIndex: 'group',
      className: styles.mono,
      copyable: true,
      sorter: true,
    },
    {
      title: intl.formatMessage({id:'pages.configs.table.cols.k'}),
      dataIndex: 'key',
      className: styles.mono,
      copyable: true
    },
    {
      title: intl.formatMessage({id:'pages.configs.table.cols.v'}),
      dataIndex: 'value',
      className: `${styles.mono} ${styles.val}`,
      search: false,
      ellipsis: true,
      copyable: true,
      tooltip: intl.formatMessage({id:'pages.configs.table.cols.v.tip'})
    },
    {
      title: intl.formatMessage({id:'pages.configs.table.cols.desc'}),
      dataIndex: 'description',
      className: styles.muted,
      search: false,
      ellipsis: true,
    },
    {
      title: intl.formatMessage({id:'pages.configs.table.cols.status'}),
      dataIndex: 'editStatus',
      search: false,
      width: 100,
      render: (_, record) => {
        const badge = editStatusBadge(record.editStatus);
        return <StatusBadge status={badge.status}>{intl.formatMessage({ id: badge.labelId })}</StatusBadge>;
      },
    },
    {
      title: intl.formatMessage({id:'pages.configs.table.cols.create_time'}),
      dataIndex: 'createTime',
      className: styles.muted,
      search: false,
      valueType: 'dateTime',
      width: 170,
      sorter: true,
    },
    {
      // Kept as a search filter; the status column above already tells pending items apart.
      title: intl.formatMessage({id:'pages.configs.publish_status'}),
      dataIndex: 'onlineStatus',
      hideInTable: true,
      valueEnum: {
        0: {
          text: intl.formatMessage({id:'pages.configs.table.cols.status.0'}),
          status: 'warning'
        },
        1: {
          text: intl.formatMessage({id:'pages.configs.table.cols.status.1'}),
          status: 'Processing'
        }
      },
    },
    {
      title: intl.formatMessage({id:'pages.configs.table.cols.action'}),
      width: 150,
      valueType: 'option',
      render: (text, record, _, action) => [
        <RequireFunction fn={functionKeys.Config_Edit} key="edit" fallback={null} appId={appId}>
          <a
            onClick={() => {
              setCurrentRow(record);
              setUpdateModalVisible(true);
            }}
          >
            {intl.formatMessage({ id: 'pages.configs.table.cols.action.edit' })}
          </a>
        </RequireFunction>,
        <RequireFunction fn={functionKeys.Config_Delete} key="delete" fallback={null} appId={appId}>
          <a
            onClick={() => {
              delConfig(record);
            }}
          >
            {intl.formatMessage({ id: 'pages.configs.table.cols.action.delete' })}
          </a>
        </RequireFunction>,
        <RequireFunction fn={functionKeys.Config_Delete} key="dropdown" fallback={null} appId={appId}>
          <TableDropdown
            key="actionGroup"
            onSelect={async (item) => {
              if (item == 'history') {
                setCurrentRow(record);
                setmodifyLogsModalVisible(true);
                const result = await queryConfigPublishedHistory(record, currentEnv);
                if (result.success) {
                  setModifyLogs(result.data);
                }
              }
              if (item == 'cancelEdit') {
                confirm({
                  content:
                    intl.formatMessage({ id: 'pages.configs.confirm_cancel_edit' }) +
                    `【${record.group ? record.group : ''}${record.group ? ':' : ''}${record.key}】` +
                    intl.formatMessage({ id: 'pages.configs.confirm_cancel_edit_suffix' }),
                  onOk: async () => {
                    const result = await handleCancelEdit(record.id, currentEnv);
                    if (result) {
                      actionRef.current?.reload();
                    }
                  },
                });
              }
            }}
            menus={
              record.editStatus === 10
                ? [
                    {
                      key: 'history',
                      name: intl.formatMessage({ id: 'pages.configs.table.cols.action.history' }),
                    },
                  ]
                : [
                    {
                      key: 'cancelEdit',
                      name: intl.formatMessage({ id: 'pages.configs.table.cols.action.cancel_edit' }),
                    },
                    {
                      key: 'history',
                      name: intl.formatMessage({ id: 'pages.configs.table.cols.action.history' }),
                    },
                  ]
            }
          />
        </RequireFunction>,
      ]
    },
  ];
  const canAdd = checkUserPermission(getFunctions(), functionKeys.Config_Add, appId);
  const visibility =
    appPublic === undefined ? null : (
      <StatusBadge status={appPublic ? 'processing' : 'default'} dot={false}>
        {intl.formatMessage({ id: `pages.app.inheritanced.${appPublic}` })}
      </StatusBadge>
    );
  const pendingBar =
    pendingCount > 0 ? (
      <div className={styles.pending} data-testid="config-pending-bar">
        <SendOutlined className={styles.pendingIcon} />
        <span>
          <b>{intl.formatMessage({ id: 'pages.configs.pending.count' }, { count: pendingCount })}</b>
          {intl.formatMessage({ id: 'pages.configs.pending.to' })}
          <EnvTag env={currentEnv} />
        </span>
        <span className={styles.pendingSummary}>
          {intl.formatMessage(
            { id: 'pages.configs.pending.summary' },
            {
              add: waitPublishStatus.addCount,
              edit: waitPublishStatus.editCount,
              del: waitPublishStatus.deleteCount,
            },
          )}
        </span>
        <span className={styles.grow} />
        <Button icon={<DiffOutlined />} onClick={() => setDiffVisible(true)}>
          {intl.formatMessage({ id: 'pages.configs.pending.view_diff' })}
        </Button>
        <RequireFunction fn={functionKeys.Config_Publish} fallback={null} appId={appId}>
          <Button
            data-testid="config-publish-all"
            type="primary"
            icon={<SendOutlined />}
            onClick={() => {
              publish(appId);
            }}
          >
            {selectedPending.length > 0
              ? intl.formatMessage(
                  { id: 'pages.configs.pending.publish_selected_to' },
                  { count: selectedPending.length, env: currentEnv },
                )
              : intl.formatMessage({ id: 'pages.configs.pending.publish_to' }, { env: currentEnv })}
          </Button>
        </RequireFunction>
      </div>
    ) : (
      <div className={styles.published}>
        <CheckCircleOutlined className={styles.publishedIcon} />
        <EnvTag env={currentEnv} />
        <span>{intl.formatMessage({ id: 'pages.configs.pending.none' })}</span>
      </div>
    );
  return (
    <PageContainer pageHeaderRender={false}>
      <div className={styles.page}>
      <PageHeader
        avatar={appName}
        title={appName}
        meta={
          <>
            <HashChip value={appId} length={appId.length} copyable />
            {visibility}
          </>
        }
        actions={
          <>
            {canPublish && (
              <Button icon={<HistoryOutlined />} onClick={() => setVersionHistoryFormModalVisible(true)}>
                {intl.formatMessage({ id: 'pages.config.history.title' })}
              </Button>
            )}
            {canAdd && (
              <Button icon={<UploadOutlined />} onClick={() => setjsonImportFormModalVisible(true)}>
                {intl.formatMessage({ id: 'pages.configs.table.cols.action.importfromjosnfile' })}
              </Button>
            )}
            {canAdd && (
              <Button
                data-testid="config-create"
                type="primary"
                icon={<PlusOutlined />}
                onClick={() => {
                  setCreateModalVisible(true);
                }}
              >
                {intl.formatMessage({ id: 'pages.configs.from.title.add' })}
              </Button>
            )}
          </>
        }
      />
      <div>
        <EnvSegmented
          envs={envList}
          value={currentEnv}
          onChange={(env) => {
            envChanged.current = true;
            setCurrentEnv(env);
          }}
        />
      </div>
      {pendingBar}
      <ProTable
        className={styles.table}
        cardBordered
        actionRef={actionRef}
        rowKey="id"
        options={
          false
        }
        columns={columns}
        search={{
          labelWidth: 'auto',
        }}
        rowClassName={(record: ConfigListItem) => {
          const row = editStatusBadge(record.editStatus).rowClass;
          return row ? styles[row] : '';
        }}
        request={(params, sorter, filter) => {
          let sortField = 'createTime';
          let ascOrDesc = 'descend';
          for (const key in sorter) {
            sortField = key;
            const val = sorter[key];
            if (val) {
              ascOrDesc = val;
            }
          }
          return queryConfigs(appId, currentEnv, { sortField, ascOrDesc, ...params })
        }}
        toolBarRender={() => [
          <RequireFunction fn={functionKeys.Config_Publish} key="cancelEdit" fallback={null} appId={appId}>
            {selectedPending.length > 0 ? (
              <Button
                icon={<RollbackOutlined />}
                onClick={() => {
                  confirm({
                    content: intl.formatMessage({ id: 'pages.configs.confirm_cancel_selected_edit' }),
                    onOk: async () => {
                      const result = await handleCancelEditSome(
                        selectedPending,
                        currentEnv
                      );
                      if (result) {
                        if (actionRef.current?.clearSelected) {
                          actionRef.current?.clearSelected();
                        }
                        actionRef.current?.reload();
                      }
                    },
                  });
                }}
              >
                {intl.formatMessage({ id: 'pages.configs.table.cols.action.cancel_edit' })}
              </Button>
            ) : null}
          </RequireFunction>
        ,
        <RequireFunction fn={functionKeys.Config_Edit} key="deleteSelected" fallback={null} appId={appId}>
          {selectedRowsState.length > 0 ? (
            <Button
              danger
              icon={<DeleteOutlined />}
              onClick={() => {
                confirm({
                  content: intl.formatMessage({ id: 'pages.configs.confirm_delete_selected' }),
                  onOk: async () => {
                    const result = await handleDelSome(selectedRowsState, currentEnv);
                    if (result) {
                      if (actionRef.current?.clearSelected) {
                        actionRef.current?.clearSelected();
                      }
                      actionRef.current?.reload();
                    }
                  },
                });
              }}
            >
              {intl.formatMessage({ id: 'pages.configs.table.cols.action.delete' })}
            </Button>
          ) : null}
        </RequireFunction>
        ,
         <RequireFunction fn={functionKeys.Config_Edit} key="editJson" fallback={null} appId={appId}>
          <Button onClick={() => { setJsonEditorVisible(true); }}>
            {intl.formatMessage({ id: 'pages.configs.table.cols.action.edit_json' })}
          </Button>
        </RequireFunction>
          ,
         <RequireFunction fn={functionKeys.Config_Edit} key="editText" fallback={null} appId={appId}>
          <Button onClick={() => { setTextEditorVisible(true); }}>
            {intl.formatMessage({ id: 'pages.configs.table.cols.action.edit_text' })}
          </Button>
        </RequireFunction>
          ,
          <Dropdown
            key="more"
            menu={{
              items: [
                canAdd
                  ? { key: 'syncEnv', label: intl.formatMessage({ id: 'pages.configs.env_sync' }) }
                  : null,
                { key: 'export', label: intl.formatMessage({ id: 'pages.configs.table.cols.action.exportJson' }) },
              ],
              onClick: ({ key }) => {
                if (key === 'syncEnv') setEnvSyncModalVisible(true);
                if (key === 'export') handleExportJson(appId, currentEnv);
              },
            }}
          >
          <Button>
            {intl.formatMessage({id: 'pages.configs.more'})} <DownOutlined />
          </Button>
        </Dropdown>
        ]}
        rowSelection={{
          onChange: (_, selectedRows) => {
            setSelectedRows(selectedRows);
          },
        }}
        postData={
          (data:ConfigListItem[])=>{
            setTableData(data);
            return data;
          }
        }
      />
      </div>
      <PendingDiff
        open={diffVisible}
        appId={appId}
        env={currentEnv}
        onClose={() => setDiffVisible(false)}
        onPublish={canPublish ? () => publish(appId, true) : undefined}
      />
      {
        jsonImportFormModalVisible&&
        <JsonImport
          onSaveSuccess={
            ()=>{
              setjsonImportFormModalVisible(false);
              actionRef.current?.reload();
            }
          }
        onCancel={
          ()=>{
            setjsonImportFormModalVisible(false);
          }
        }
          appId={appId}
          appName={appName}
          jsonImportModalVisible={jsonImportFormModalVisible}
          env={currentEnv}
          > 
        </JsonImport>
      }
      {
        versionHistoryFormModalVisible&&
        <VersionHistory
          onSaveSuccess={
            ()=>{
              setVersionHistoryFormModalVisible(false);
              actionRef.current?.reload();
            }
          }
        onCancel={
          (reload)=>{
            setVersionHistoryFormModalVisible(false);
            if (reload) {
              actionRef.current?.reload();
            }
          }
        }
          env={currentEnv}
          appId={appId}
          appName={appName}
          versionHistoryModalVisible ={versionHistoryFormModalVisible}> 
        </VersionHistory>
      }
      {
        EnvSyncModalVisible&&
        <EnvSync currentEnv={currentEnv}
                appId={appId} 
                ModalVisible={EnvSyncModalVisible}
                onSaveSuccess={
                  ()=>{
                    setEnvSyncModalVisible(false);
                    actionRef.current?.reload();
                  }
                }
                onCancel={
                  ()=>{
                    setEnvSyncModalVisible(false);
                  }
                } >
        </EnvSync>
      }
      <ModalForm
        modalProps= {
          {
            maskClosable:false
          }
        }
        submitter={{
          submitButtonProps: { 'data-testid': 'config-create-submit' },
        }}
        formRef={addFormRef}
        title={intl.formatMessage({id:'pages.configs.from.title.add'})}
        open={createModalVisible}
        onOpenChange={setCreateModalVisible}
        onFinish={
          async (value) => {
            const success = await handleAdd(value as ConfigListItem, currentEnv);
            if (success) {
              setCreateModalVisible(false);
              if (actionRef.current) {
                actionRef.current.reload();
              }
            }
            addFormRef.current?.resetFields();
          }
        }
      >
        <ProFormText
          initialValue={appName}
          rules={[
            {
            },
          ]}
          readonly={true}
          label={intl.formatMessage({id:'pages.configs.from.add.app'})}
          name="appName"
        />
        <ProFormText
          initialValue={appId}
          rules={[
            {
            },
          ]}
          readonly={true}
          label="appId"
          name="appId"
          hidden={true}
        />
        <ProFormText
          rules={[
            {
            },
          ]}
          label={intl.formatMessage({id:'pages.configs.table.cols.g'})}
          name="group"
        />
        <ProFormText
          fieldProps={{ id: 'config-create-key' }}
          rules={[
            {
              required: true,
            },
          ]}
          label={intl.formatMessage({id:'pages.configs.table.cols.k'})}
          name="key"
        />
        <ProFormTextArea
          rules={[
            {
              required: false,
            },
          ]}
          label={intl.formatMessage({id:'pages.configs.table.cols.v'})}
          name="value"
          fieldProps={
            {
              id: 'config-create-value',
              autoSize: {
                minRows: 3, maxRows: 12
              }
            }
          }
        />
        <ProFormTextArea
          rules={[
            {
            },
          ]}
          label={intl.formatMessage({id:'pages.configs.table.cols.desc'})}
          name="description"
        />
      </ModalForm>
      {
        updateModalVisible &&
        <UpdateForm
          appId={appId}
          appName={appName}
          value={currentRow}
          setValue={setCurrentRow}
          updateModalVisible={updateModalVisible}
          onCancel={
            () => {
              setCurrentRow(undefined);
              setUpdateModalVisible(false);
              console.log('set currentrow undefined');
            }
          }
          onSubmit={
            async (value) => {
              setCurrentRow(undefined);
              const success = await handleEdit(value, currentEnv);
              if (success) {
                setUpdateModalVisible(false);
                if (actionRef.current) {
                  actionRef.current.reload();
                }
              }
              addFormRef.current?.resetFields();
            }
          } />
      }
      {
        jsonEditorVisible && 
        <JsonEditor 
        appId={appId}
        appName={appName}
        darkMode={darkMode}
        env={currentEnv}
        ModalVisible={jsonEditorVisible}
        onCancel={
          () => {
            setJsonEditorVisible(false)
          }
        }
        onSaveSuccess={
          async () => {
            setJsonEditorVisible(false)
            if (actionRef.current) {
              actionRef.current.reload();
            }
          }
        }
        >
        </JsonEditor>
      }
      {
        textEditorVisible && 
        <TextEditor 
        appId={appId}
        appName={appName}
        darkMode={darkMode}
        env={currentEnv}
        ModalVisible={textEditorVisible}
        onCancel={
          () => {
            setTextEditorVisible(false)
          }
        }
        onSaveSuccess={
          async () => {
            setTextEditorVisible(false)
            if (actionRef.current) {
              actionRef.current.reload();
            }
          }
        }
        >
        </TextEditor>
      }

      <Drawer title={intl.formatMessage({id:'pages.config.history.title'})} open={modifyLogsModalVisible} width="400" onClose={() => { setmodifyLogsModalVisible(false); setModifyLogs([]); }} >
        <List
          className={styles.history}
          header={false}
          itemLayout="horizontal"
          dataSource={configPublishedHistory}
          renderItem={(item, index) => (
            <List.Item className={styles.listitem}  >
              <List.Item.Meta
                title={

                  <div>
                    <Text style={{marginRight:'20px'}}>{moment(item.timelineNode?.publishTime).format('YYYY-MM-DD HH:mm:ss')}</Text>
                  </div>
                }
                description={
                  <div>
                    <div>
                      {
                          intl.formatMessage({id:'pages.configs.table.cols.g'})
                      }
                      ：{item.config.group}</div>
                    <div>
                      {
                          intl.formatMessage({id:'pages.configs.table.cols.k'})
                      }
                      ：{item.config.key}</div>
                    <div>
                      {
                          intl.formatMessage({id:'pages.configs.table.cols.v'})
                      }：{item.config.value}</div>
                  </div>
                }
              />
            </List.Item>
          )}
        />
      </Drawer>
    </PageContainer>
  );
}
export default connect(({ settings }: ConnectState) => ({
  darkMode: !!settings.darkMode,
}))(Configs);
