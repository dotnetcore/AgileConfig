import {
  DeleteOutlined,
  EditOutlined,
  EllipsisOutlined,
  FolderOutlined,
  TeamOutlined,
} from '@ant-design/icons';
import type { MenuProps, TableProps } from 'antd';
import { Button, Checkbox, Dropdown, Empty, Pagination, Spin, Switch, Tag, Tooltip, Typography } from 'antd';
import React from 'react';
import type { Key } from 'react';
import { history, useIntl } from '@umijs/max';
import { checkUserPermission } from '@/components/Authorized/AuthorizedElement';
import StatusBadge from '@/components/StatusBadge';
import functionKeys from '@/models/functionKeys';
import { getFunctions } from '@/utils/authority';
import { getAppAvatarColor } from '@/utils/latestVisitApps';
import type { AppListItem } from '../data';
import { buildAppSections } from '../viewMode';
import styles from './AppCards.less';

const MAX_LINKED_TAGS = 2;

export type AppCardsProps = {
  /** Data, loading state and pagination handed over by ProTable's `tableViewRender`. */
  tableProps: TableProps<AppListItem>;
  grouped: boolean;
  selectedKeys: Key[];
  onSelect: (app: AppListItem, selected: boolean) => void;
  onEnabledChange: (checked: boolean, app: AppListItem) => void;
  onEdit: (app: AppListItem) => void;
  onAuth: (app: AppListItem) => void;
  onDelete: (app: AppListItem) => void;
  canAuth: (app: AppListItem) => boolean;
};

const AppCard: React.FC<
  Omit<AppCardsProps, 'tableProps' | 'grouped' | 'selectedKeys'> & { app: AppListItem; selected: boolean }
> = ({ app, selected, onSelect, onEnabledChange, onEdit, onAuth, onDelete, canAuth }) => {
  const intl = useIntl();
  const functions = getFunctions();
  const can = (fn: string, appId?: string) => checkUserPermission(functions, fn, appId);
  const name = app.name || app.id;
  const linked = app.inheritanced ? [] : app.inheritancedAppNames ?? [];

  const menuItems: MenuProps['items'] = [];
  if (can(functionKeys.App_Edit)) {
    menuItems.push({
      key: 'edit',
      icon: <EditOutlined />,
      label: intl.formatMessage({ id: 'pages.app.table.cols.action.edit' }),
      onClick: () => onEdit(app),
    });
  }
  if (can(functionKeys.App_Auth, app.id) && canAuth(app)) {
    menuItems.push({
      key: 'auth',
      icon: <TeamOutlined />,
      label: intl.formatMessage({ id: 'pages.app.table.cols.action.auth' }),
      onClick: () => onAuth(app),
    });
  }
  if (can(functionKeys.App_Delete)) {
    if (menuItems.length > 0) {
      menuItems.push({ type: 'divider' });
    }
    menuItems.push({
      key: 'delete',
      icon: <DeleteOutlined />,
      danger: true,
      label: intl.formatMessage({ id: 'pages.app.table.cols.action.delete' }),
      onClick: () => onDelete(app),
    });
  }

  const cardClass = [styles.card, selected && styles.selected, !app.enabled && styles.disabled]
    .filter(Boolean)
    .join(' ');

  return (
    <div className={cardClass} data-testid="app-card" data-app-id={app.id}>
      <div className={styles.head}>
        <span className={styles.avatar} style={{ background: getAppAvatarColor(app.id) }} aria-hidden>
          {name.charAt(0).toUpperCase()}
        </span>
        <div className={styles.title}>
          <Typography.Text className={styles.name} ellipsis={{ tooltip: name }}>
            {name}
          </Typography.Text>
          <Typography.Text className={styles.appId} copyable={{ text: app.id }} ellipsis>
            {app.id}
          </Typography.Text>
        </div>
        <Checkbox
          className={styles.check}
          checked={selected}
          aria-label={intl.formatMessage({ id: 'pages.app.card.select' })}
          onChange={(e) => onSelect(app, e.target.checked)}
        />
      </div>
      <div className={styles.meta}>
        <StatusBadge status={app.inheritanced ? 'processing' : 'default'} dot={false}>
          {intl.formatMessage({ id: app.inheritanced ? 'pages.app.card.public' : 'pages.app.card.private' })}
        </StatusBadge>
        {app.group && (
          <span className={styles.group} title={app.group}>
            <FolderOutlined />
            <span className={styles.groupName}>{app.group}</span>
          </span>
        )}
        {linked.length > 0 && (
          <span className={styles.linked}>
            <span className={styles.linkedLabel}>{intl.formatMessage({ id: 'pages.app.card.linked' })}</span>
            {linked.slice(0, MAX_LINKED_TAGS).map((linkedName) => (
              <Tag key={linkedName} className={styles.linkedTag}>
                {linkedName}
              </Tag>
            ))}
            {linked.length > MAX_LINKED_TAGS && (
              <Tooltip title={linked.slice(MAX_LINKED_TAGS).join(', ')}>
                <Tag className={styles.linkedTag}>+{linked.length - MAX_LINKED_TAGS}</Tag>
              </Tooltip>
            )}
          </span>
        )}
      </div>
      <div className={styles.foot}>
        {can(functionKeys.App_Edit) ? (
          <label className={styles.enabled}>
            <Switch size="small" checked={app.enabled} onChange={(checked) => onEnabledChange(checked, app)} />
            <span>
              {intl.formatMessage({ id: app.enabled ? 'pages.app.card.enabled' : 'pages.app.card.disabled' })}
            </span>
          </label>
        ) : (
          <StatusBadge status={app.enabled ? 'success' : 'default'}>
            {intl.formatMessage({ id: app.enabled ? 'pages.app.card.enabled' : 'pages.app.card.disabled' })}
          </StatusBadge>
        )}
        <div className={styles.actions}>
          {menuItems.length > 0 && (
            <Dropdown menu={{ items: menuItems }} trigger={['click']} placement="bottomRight">
              <Button
                type="text"
                size="small"
                icon={<EllipsisOutlined />}
                aria-label={intl.formatMessage({ id: 'pages.app.card.more' })}
              />
            </Dropdown>
          )}
          {can(functionKeys.Config_Read, app.id) && (
            <Button
              type="primary"
              size="small"
              onClick={() => history.push(`/app/config/${app.id}/${app.name}`)}
            >
              {intl.formatMessage({ id: 'pages.app.table.cols.action.configs' })}
            </Button>
          )}
        </div>
      </div>
    </div>
  );
};

/** Card view of the app list, rendered in place of the table by ProTable. */
const AppCards: React.FC<AppCardsProps> = ({ tableProps, grouped, selectedKeys, ...cardProps }) => {
  const intl = useIntl();
  const rows = (tableProps.dataSource ?? []) as AppListItem[];
  const { loading, pagination } = tableProps;
  const spinning = typeof loading === 'object' ? !!loading.spinning : !!loading;

  const renderGrid = (apps: AppListItem[]) => (
    <div className={styles.grid}>
      {apps.map((app) => (
        <AppCard key={app.id} app={app} selected={selectedKeys.includes(app.id)} {...cardProps} />
      ))}
    </div>
  );

  let content: React.ReactNode;
  if (rows.length === 0) {
    content = spinning ? <div className={styles.placeholder} /> : <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} />;
  } else if (grouped) {
    content = buildAppSections(rows).map((section) => (
      <section key={section.key} className={styles.section} data-testid="app-group-section">
        <div className={styles.sectionHead}>
          <FolderOutlined />
          <span className={styles.sectionTitle}>
            {section.group || intl.formatMessage({ id: 'pages.app.group.ungrouped' })}
          </span>
          <span className={styles.sectionCount}>
            {intl.formatMessage({ id: 'pages.app.group.count' }, { count: section.apps.length })}
          </span>
        </div>
        {renderGrid(section.apps)}
      </section>
    ));
  } else {
    content = renderGrid(rows);
  }

  let pager: React.ReactNode = null;
  if (pagination && (pagination.total ?? 0) > 0) {
    const { position, ...pagerProps } = pagination;
    pager = (
      <div className={styles.pager}>
        <Pagination {...pagerProps} />
      </div>
    );
  }

  return (
    <Spin spinning={spinning}>
      <div className={styles.cards}>
        {content}
        {pager}
      </div>
    </Spin>
  );
};

export default AppCards;
