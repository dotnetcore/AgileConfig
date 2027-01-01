import {
  AppstoreOutlined,
  DownloadOutlined,
  ExclamationCircleOutlined,
  PlusOutlined,
  UnorderedListOutlined,
  UploadOutlined,
} from '@ant-design/icons';
import {
  ModalForm,
  ProFormDependency,
  ProFormSelect,
  ProFormSwitch,
  ProFormText,
  ActionType,
  PageContainer,
  ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import {
  Button,
  Checkbox,
  Divider,
  FormInstance,
  Input,
  message,
  Modal,
  Segmented,
  Space,
  Switch,
  Tag,
} from 'antd';
import React, { Key, useState, useRef, useEffect } from 'react';
import { getIntl, getLocale, Link, useIntl } from '@umijs/max';
import UpdateForm from './comps/updateForm';
import AppImport from './comps/AppImport';
import AppCards from './comps/AppCards';
import type { AppViewMode } from './viewMode';
import { getStoredAppViewMode, storeAppViewMode } from './viewMode';
import { AppListItem, AppListParams, AppListResult, UserAppAuth } from './data';
import {
  addApp,
  editApp,
  delApp,
  queryApps,
  inheritancedApps,
  enableOrdisableApp,
  saveAppAuth,
  getAppGroups,
  exportApps,
} from './service';
import UserAuth from './comps/userAuth';
import AuthorizedEle from '@/components/Authorized/AuthorizedElement';
import functionKeys from '@/models/functionKeys';
import { current } from '@/services/user';
import { getAuthority, getUserInfo, setAuthority, setFunctions } from '@/utils/authority';
import { RequireFunction } from '@/utils/permission';
import PageHeader from '@/components/PageHeader';
import styles from './index.less';

const { confirm } = Modal;

const fetchSystemInfo = async () => {
  const result = await current();
  setAuthority(result.currentUser.currentAuthority);
  setFunctions(result.currentUser.currentFunctions);
};

const handleAdd = async (fields: AppListItem) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(
    intl.formatMessage({
      id: 'saving',
    }),
  );
  try {
    const result = await addApp({ ...fields });
    hide();
    const success = result.success;
    if (success) {
      fetchSystemInfo();
      message.success(
        intl.formatMessage({
          id: 'save_success',
        }),
      );
    } else {
      message.error(result.message);
    }
    return success;
  } catch (error) {
    hide();
    message.error(
      intl.formatMessage({
        id: 'save_fail',
      }),
    );
    return false;
  }
};
const handleEdit = async (app: AppListItem) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(
    intl.formatMessage({
      id: 'saving',
    }),
  );
  try {
    const result = await editApp({ ...app });
    hide();
    const success = result.success;
    if (success) {
      fetchSystemInfo();
      message.success(
        intl.formatMessage({
          id: 'save_success',
        }),
      );
    } else {
      message.error(result.message);
    }
    return success;
  } catch (error) {
    hide();
    message.error(
      intl.formatMessage({
        id: 'save_fail',
      }),
    );
    return false;
  }
};
const handleDel = async (fields: AppListItem) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(
    intl.formatMessage({
      id: 'deleting',
    }),
  );
  try {
    const result = await delApp({ ...fields });
    hide();
    const success = result.success;
    if (success) {
      fetchSystemInfo();
      message.success(
        intl.formatMessage({
          id: 'delete_success',
        }),
      );
    } else {
      message.error(
        intl.formatMessage({
          id: 'delete_fail',
        }),
      );
    }
    return success;
  } catch (error) {
    hide();
    message.error(
      intl.formatMessage({
        id: 'delete_fail',
      }),
    );
    return false;
  }
};
const handleUserAppAuth = async (model: UserAppAuth) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(
    intl.formatMessage({
      id: 'saving',
    }),
  );
  try {
    const result = await saveAppAuth({ ...model });
    hide();
    const success = result.success;
    if (success) {
      fetchSystemInfo();
      message.success(
        intl.formatMessage({
          id: 'save_success',
        }),
      );
    } else {
      message.error(result.message);
    }
    return success;
  } catch (error) {
    hide();
    message.error(
      intl.formatMessage({
        id: 'save_fail',
      }),
    );
    return false;
  }
};

const buildExportFileName = () => {
  const date = new Date();
  const pad = (value: number) => value.toString().padStart(2, '0');
  return `agileconfig-export-${date.getFullYear()}${pad(date.getMonth() + 1)}${pad(
    date.getDate(),
  )}${pad(date.getHours())}${pad(date.getMinutes())}${pad(date.getSeconds())}.json`;
};

const handleExportApps = async (apps: AppListItem[]) => {
  const intl = getIntl(getLocale());
  const hide = message.loading(intl.formatMessage({ id: 'pages.app.export.exporting' }));
  try {
    const file = await exportApps(apps.map((item) => item.id));
    hide();
    const fileURL = URL.createObjectURL(file);
    const a = document.createElement('a');
    a.href = fileURL;
    a.target = '_blank';
    a.download = buildExportFileName();
    document.body.appendChild(a);
    a.click();
    URL.revokeObjectURL(a.href);
    document.body.removeChild(a);
    message.success(intl.formatMessage({ id: 'pages.app.export.success' }));
    return true;
  } catch (error) {
    hide();
    message.error(intl.formatMessage({ id: 'save_fail' }));
    return false;
  }
};

const AppList: React.FC = (props) => {
  const actionRef = useRef<ActionType>();
  const addFormRef = useRef<FormInstance>();

  const intl = useIntl();

  const [createModalVisible, setCreateModalVisible] = useState<boolean>(false);
  const [updateModalVisible, setUpdateModalVisible] = useState<boolean>(false);
  const [userAuthModalVisible, setUserAuthModalVisible] = useState<boolean>(false);
  const [importModalVisible, setImportModalVisible] = useState<boolean>(false);
  const [currentRow, setCurrentRow] = useState<AppListItem>();
  const [dataSource, setDataSource] = useState<AppListResult>();
  const [selectedRowKeysState, setSelectedRowKeys] = useState<Key[]>([]);
  const [selectedRowsState, setSelectedRows] = useState<AppListItem[]>([]);
  const [appGroups, setAppGroups] = useState<{ label: string; value: string }[]>([]);
  const [newAppGroupName, setNewAppGroupName] = useState<string>('');
  const [appGroupsEnums, setAppGroupsEnums] = useState<{}>({});
  const [tableGrouped, setTableGrouped] = useState<boolean>(false);
  const [viewMode, setViewMode] = useState<AppViewMode>(getStoredAppViewMode);
  const currentUser = getUserInfo();
  const isAdmin = () => {
    const roles = getAuthority();
    if (!roles) return false;
    if (Array.isArray(roles)) return roles.some(r => typeof r === 'string' && r.toLowerCase().includes('admin'));
    if (typeof roles === 'string') return roles.toLowerCase().includes('admin');
    return false;
  };
  const canAuth = (record: AppListItem) => {
    return isAdmin() || (!!currentUser?.userid && record.creator === currentUser.userid);
  };

  useEffect(() => {
    getAppGroups().then((x) => {
      if (x.success) {
        const groups: { label: string; value: string }[] = [];
        const groupEnums: any = {};
        x.data.forEach((i: any) => {
          groups.push({
            label: i,
            value: i,
          });
          groupEnums[i] = { text: i };
        });
        setAppGroups(groups);
        setAppGroupsEnums(groupEnums);
      }
    });
  }, [dataSource]);

  const handleQuery = async (params: AppListParams) => {
    const result = await queryApps(params);
    setDataSource(result);
    return result;
  };
  const handleEnabledChange = async (checked: boolean, entity: AppListItem) => {
    const result = await enableOrdisableApp(entity.id);
    const qiyong = intl.formatMessage({
      id: 'enabled.1',
    });
    const jinyong = intl.formatMessage({
      id: 'enabled.0',
    });
    const success = intl.formatMessage({
      id: 'success',
    });
    const failed = intl.formatMessage({
      id: 'failed',
    });
    if (result.success) {
      const msg = (checked ? qiyong : jinyong) + success;
      message.success(msg);
      // The record is the object shown by the table and the cards, children of grouped rows included.
      entity.enabled = checked;
      if (dataSource) {
        setDataSource({ ...dataSource });
      }
    } else {
      message.error((checked ? qiyong : jinyong) + failed);
    }
  };
  const openEdit = (record: AppListItem) => {
    setUpdateModalVisible(true);
    setCurrentRow(record);
  };
  const openAuth = (record: AppListItem) => {
    setUserAuthModalVisible(true);
    setCurrentRow(record);
  };
  const confirmDelete = (record: AppListItem) => {
    const msg =
      intl.formatMessage({
        id: 'pages.app.delete_msg',
      }) + `【${record.name}】?`;
    confirm({
      icon: <ExclamationCircleOutlined />,
      content: msg,
      async onOk() {
        console.log('delete app ' + record.name);
        const success = await handleDel(record);
        if (success) {
          actionRef.current?.reload();
        }
      },
      onCancel() {
        console.log('Cancel');
      },
    });
  };
  const clearSelection = () => {
    setSelectedRowKeys([]);
    setSelectedRows([]);
  };
  const handleCardSelect = (app: AppListItem, selected: boolean) => {
    if (selected) {
      setSelectedRowKeys([...selectedRowKeysState.filter((key) => key !== app.id), app.id]);
      setSelectedRows([...selectedRowsState.filter((row) => row.id !== app.id), app]);
    } else {
      setSelectedRowKeys(selectedRowKeysState.filter((key) => key !== app.id));
      setSelectedRows(selectedRowsState.filter((row) => row.id !== app.id));
    }
  };
  const handleViewModeChange = (mode: AppViewMode) => {
    setViewMode(mode);
    storeAppViewMode(mode);
    clearSelection();
  };
  const columns: ProColumns<AppListItem>[] = [
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.appname',
      }),
      dataIndex: 'name',
      className: styles.name,
      sorter: true,
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.appid',
      }),
      dataIndex: 'id',
      className: styles.mono,
      copyable: true,
      sorter: true,
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.secret',
      }),
      dataIndex: 'secret',
      valueType: 'password',
      search: false,
      copyable: true,
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.group',
      }),
      sorter: true,
      valueType: 'select',
      dataIndex: 'group',
      valueEnum: appGroupsEnums,
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.create_time',
      }),
      dataIndex: 'createTime',
      className: styles.muted,
      valueType: 'dateTime',
      search: false,
      sorter: true,
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.public',
      }),
      dataIndex: 'inheritanced',
      search: false,
      valueEnum: {
        false: {
          text: intl.formatMessage({
            id: 'pages.app.inheritanced.false',
          }),
          status: 'default',
        },
        true: {
          text: intl.formatMessage({
            id: 'pages.app.inheritanced.true',
          }),
          status: 'success',
        },
      },
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.link',
      }),
      dataIndex: 'inheritancedApps',
      search: false,
      formItemRender: (_, { defaultRender }) => {
        return defaultRender(_);
      },
      render: (_, record) => (
        <Space>
          {record.inheritancedAppNames?.map((name: string) => (
            <Tag key={name}>
              {name}
            </Tag>
          ))}
        </Space>
      ),
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.enabled',
      }),
      dataIndex: 'enabled',
      render: (dom, entity) => {
        return (
          <RequireFunction
            fn={functionKeys.App_Edit}
          >
            <Switch
              checked={entity.enabled}
              size="small"
              onChange={(e) => {
                handleEnabledChange(e, entity);
              }}
            />
          </RequireFunction>
        );
      },
      search: false,
    },
    {
      title: intl.formatMessage({
        id: 'pages.app.table.cols.action',
      }),
      valueType: 'option',
      render: (text, record, _, action) => [
        <RequireFunction key="0" fn={functionKeys.Config_Read} fallback={null} appId={record.id}>
          <Link
            
            to={{ pathname: '/app/config/' + record.id + '/' + record.name }}
          >
            {intl.formatMessage({ id: 'pages.app.table.cols.action.configs' })}
          </Link>
        </RequireFunction>,
        <RequireFunction key="1" fn={functionKeys.App_Edit}>
          <a
            onClick={() => {
              openEdit(record);
            }}
          >
            {intl.formatMessage({
              id: 'pages.app.table.cols.action.edit',
            })}
          </a>
        </RequireFunction>,
        <RequireFunction key="2" fn={functionKeys.App_Auth} fallback={null} appId={record.id} extraCheck={() => canAuth(record)}>
          <a
            
            onClick={() => {
              openAuth(record);
            }}
          >
            {intl.formatMessage({ id: 'pages.app.table.cols.action.auth' })}
          </a>
        </RequireFunction>,
        <RequireFunction key="3" fn={functionKeys.App_Delete}>
          <Button
            type="link"
            danger
            onClick={() => {
              confirmDelete(record);
            }}
          >
            {intl.formatMessage({
              id: 'pages.app.table.cols.action.delete',
            })}
          </Button>
        </RequireFunction>,
      ],
    },
  ];
  return (
    <PageContainer pageHeaderRender={false}>
      <div className={styles.page}>
      <PageHeader
        title={intl.formatMessage({ id: 'pages.app.title' })}
        description={intl.formatMessage({ id: 'pages.app.description' })}
        actions={
          <>
            <Segmented<AppViewMode>
              data-testid="app-view-toggle"
              aria-label={intl.formatMessage({ id: 'pages.app.view.label' })}
              value={viewMode}
              onChange={handleViewModeChange}
              options={[
                {
                  value: 'card',
                  icon: <AppstoreOutlined />,
                  label: intl.formatMessage({ id: 'pages.app.view.card' }),
                },
                {
                  value: 'list',
                  icon: <UnorderedListOutlined />,
                  label: intl.formatMessage({ id: 'pages.app.view.list' }),
                },
              ]}
            />
            <AuthorizedEle judgeKey={functionKeys.App_Add}>
              <Button
                icon={<UploadOutlined />}
                onClick={() => {
                  setImportModalVisible(true);
                }}
              >
                {intl.formatMessage({ id: 'pages.app.import.button' })}
              </Button>
            </AuthorizedEle>
            <AuthorizedEle judgeKey={functionKeys.App_Add}>
              <Button
                data-testid="app-create"
                icon={<PlusOutlined />}
                type="primary"
                onClick={() => {
                  setCreateModalVisible(true);
                }}
              >
                {intl.formatMessage({
                  id: 'pages.app.table.cols.action.add',
                })}
              </Button>
            </AuthorizedEle>
          </>
        }
      />
      <ProTable
        cardBordered
        actionRef={actionRef}
        options={false}
        rowSelection={{
          selectedRowKeys: selectedRowKeysState,
          onChange: (selectedRowKeys, selectedRows) => {
            setSelectedRowKeys(selectedRowKeys);
            setSelectedRows(selectedRows as AppListItem[]);
          },
        }}
        search={{
          labelWidth: 'auto',
        }}
        rowKey={(row) => row.id}
        columns={columns}
        tableViewRender={
          viewMode === 'card'
            ? (tableProps) => (
                <AppCards
                  tableProps={tableProps}
                  grouped={tableGrouped}
                  selectedKeys={selectedRowKeysState}
                  onSelect={handleCardSelect}
                  onEnabledChange={handleEnabledChange}
                  onEdit={openEdit}
                  onAuth={openAuth}
                  onDelete={confirmDelete}
                  canAuth={canAuth}
                />
              )
            : undefined
        }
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
          return handleQuery({ tableGrouped, sortField, ascOrDesc, ...params });
        }}
        headerTitle={
          <Checkbox
            onChange={(e) => {
              setTableGrouped(e.target.checked);
              actionRef.current?.reload();
            }}
          >
            {intl.formatMessage({
              id: 'pages.app.table.group_aggregation',
            })}
          </Checkbox>
        }
        toolBarRender={() => {
          return [
            <AuthorizedEle key="export" judgeKey={functionKeys.App_Read}>
              <Button
                icon={<DownloadOutlined />}
                disabled={selectedRowsState.length === 0}
                onClick={async () => {
                  const success = await handleExportApps(selectedRowsState);
                  if (success) {
                    clearSelection();
                  }
                }}
              >
                {intl.formatMessage({ id: 'pages.app.export.button' })}
              </Button>
            </AuthorizedEle>,
          ];
        }}
      />
      </div>
      <ModalForm
        modalProps={{
          maskClosable: false,
        }}
        submitter={{
          submitButtonProps: { 'data-testid': 'app-create-submit' },
        }}
        formRef={addFormRef}
        title={intl.formatMessage({
          id: 'pages.app.form.title.add',
        })}
        open={createModalVisible}
        onOpenChange={setCreateModalVisible}
        onFinish={async (value) => {
          const success = await handleAdd(value as AppListItem);
          if (success) {
            setCreateModalVisible(false);
            if (actionRef.current) {
              actionRef.current.reload();
            }
          }
          addFormRef.current?.resetFields();
        }}
      >
        <ProFormText
          fieldProps={{ id: 'app-create-name' }}
          rules={[
            {
              required: true,
            },
          ]}
          label={intl.formatMessage({
            id: 'pages.app.form.name',
          })}
          name="name"
        />
        <ProFormText
          fieldProps={{ id: 'app-create-id' }}
          rules={[
            {
              required: true,
            },
          ]}
          label={intl.formatMessage({
            id: 'pages.app.form.id',
          })}
          name="id"
        />
        <ProFormText.Password
          fieldProps={{ id: 'app-create-secret' }}
          rules={[{}]}
          label={intl.formatMessage({
            id: 'pages.app.form.secret',
          })}
          name="secret"
        />
        <ProFormSelect
          placeholder={intl.formatMessage({
            id: 'pages.app.form.group.placeholder',
          })}
          label={intl.formatMessage({
            id: 'pages.app.form.group',
          })}
          name="group"
          options={appGroups}
          fieldProps={{
            popupRender: (menu) => (
              <div>
                {menu}
                <Divider style={{ margin: '4px 0' }} />
                <div style={{ display: 'flex', flexWrap: 'nowrap', padding: 8 }}>
                  <Input
                    placeholder={intl.formatMessage({
                      id: 'pages.app.form.group.input.placeholder',
                    })}
                    style={{ flex: 'auto' }}
                    value={newAppGroupName}
                    onChange={(e) => {
                      setNewAppGroupName(e.target.value);
                    }}
                  />
                  <a
                    style={{ flex: 'none', padding: '8px', display: 'block', cursor: 'pointer' }}
                    onClick={() => {
                      if (newAppGroupName) {
                        setAppGroups([
                          ...appGroups,
                          {
                            label: newAppGroupName,
                            value: newAppGroupName,
                          },
                        ]);
                        setNewAppGroupName('');
                      }
                    }}
                  >
                    <PlusOutlined />
                  </a>
                </div>
              </div>
            ),
          }}
        ></ProFormSelect>
        <ProFormSwitch
          tooltip={intl.formatMessage({
            id: 'pages.app.form.public.tooltip',
          })}
          label={intl.formatMessage({
            id: 'pages.app.form.public',
          })}
          name="inheritanced"
          checkedChildren={true}
          unCheckedChildren={false}
        ></ProFormSwitch>
        <ProFormDependency name={['inheritanced']}>
          {(e) => {
            return !e.inheritanced ? (
              <ProFormSelect
                tooltip={intl.formatMessage({
                  id: 'pages.app.form.connected.tooltip',
                })}
                label={intl.formatMessage({
                  id: 'pages.app.form.connected',
                })}
                name="inheritancedApps"
                mode="multiple"
                request={async () => {
                  const result = await inheritancedApps('');
                  return result.data.map((x: { name: string; id: string }) => {
                    console.log(x);
                    return { label: x.name, value: x.id };
                  });
                }}
              ></ProFormSelect>
            ) : null;
          }}
        </ProFormDependency>
        <ProFormSwitch
          label={intl.formatMessage({
            id: 'pages.app.form.enabled',
          })}
          name="enabled"
          initialValue={true}
          checkedChildren={true}
          unCheckedChildren={false}
        ></ProFormSwitch>
      </ModalForm>
      {updateModalVisible && (
        <UpdateForm
          value={currentRow}
          setValue={setCurrentRow}
          updateModalVisible={updateModalVisible}
          onCancel={() => {
            setCurrentRow(undefined);
            setUpdateModalVisible(false);
            console.log('set currentrow undefined');
          }}
          onSubmit={async (value) => {
            setCurrentRow(undefined);
            const success = await handleEdit(value);
            if (success) {
              setUpdateModalVisible(false);
              if (actionRef.current) {
                actionRef.current.reload();
              }
            }
            addFormRef.current?.resetFields();
          }}
        />
      )}
      {userAuthModalVisible && (
        <UserAuth
          value={currentRow}
          userAuthModalVisible={userAuthModalVisible}
          onCancel={() => {
            setUserAuthModalVisible(false);
          }}
          onSubmit={async (value) => {
            const success = await handleUserAppAuth(value);
            if (success) {
              setUserAuthModalVisible(false);
            }
          }}
        ></UserAuth>
      )}
      {importModalVisible && (
        <AppImport
          open={importModalVisible}
          onCancel={() => {
            setImportModalVisible(false);
          }}
          onSuccess={() => {
            setImportModalVisible(false);
            actionRef.current?.reload();
          }}
        />
      )}
    </PageContainer>
  );
};
export default AppList;
