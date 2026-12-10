import { getDbChipState } from '@/components/DatabaseStatusBanner/notice';
import useNodeStatus from '@/components/DatabaseStatusBanner/useNodeStatus';
import KpiCard from '@/components/KpiCard';
import NodeTopology from '@/components/NodeTopology';
import type { NodeClients } from '@/components/NodeTopology/clients';
import { TOPOLOGY_CLIENTS_PER_NODE } from '@/components/NodeTopology/clients';
import type { NodeItem } from '@/pages/Nodes/data';
import { getUserInfo } from '@/utils/authority';
import { summarizeNodes } from '@/utils/nodeSync';
import { getDbProvider, getEnvList } from '@/utils/system';
import {
  ApiOutlined,
  AppstoreOutlined,
  CloudOutlined,
  DatabaseOutlined,
  ReloadOutlined,
  RightOutlined,
  TableOutlined,
} from '@ant-design/icons';
import { PageContainer } from '@ant-design/pro-components';
import { Link, useIntl } from '@umijs/max';
import { Button } from 'antd';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import LatestVisitApps from './comps/latestVisitApps';
import RecentPublishes from './comps/recentPublishes';
import SnapshotCard from './comps/snapshotCard';
import { getGreetingId } from './greeting';
import styles from './index.less';
import {
  queryAppcount,
  queryConfigcount,
  queryNodeClients,
  queryServerNodeStatus,
  queryServiceCount,
} from './service';

const POLL_INTERVAL = 5000;

/** First clients of every node with clients, for the topology; a node whose request fails is left out. */
async function loadNodeClients(nodes: NodeItem[]): Promise<Record<string, NodeClients>> {
  const entries = await Promise.all(
    nodes.map(async (node): Promise<[string, NodeClients] | undefined> => {
      if (!node.online || !node.clientCount) return [node.id, { items: [], total: 0 }];
      try {
        const result = await queryNodeClients(node.id, TOPOLOGY_CLIENTS_PER_NODE);
        if (!result?.success) return undefined;
        return [node.id, { items: result.data ?? [], total: result.total ?? 0 }];
      } catch {
        return undefined;
      }
    }),
  );
  return Object.fromEntries(entries.filter((entry): entry is [string, NodeClients] => !!entry));
}

const Home: React.FC = () => {
  const { formatMessage } = useIntl();
  const { loaded, status } = useNodeStatus();
  const [nodes, setNodes] = useState<NodeItem[]>([]);
  const [nodeClients, setNodeClients] = useState<Record<string, NodeClients>>();
  const [appCount, setAppCount] = useState<number>();
  const [configCount, setConfigCount] = useState<number>();
  const [services, setServices] = useState<{ serviceCount: number; serviceOnCount: number }>();
  const [refreshing, setRefreshing] = useState(false);

  const loadLive = useCallback(
    () =>
      Promise.all([
        queryServerNodeStatus().then(async (list: NodeItem[]) => {
          setNodes(list ?? []);
          setNodeClients(await loadNodeClients(list ?? []));
        }),
        queryServiceCount().then((x) => x && setServices(x)),
      ]),
    [],
  );
  const loadCounts = useCallback(
    () =>
      Promise.all([
        queryAppcount().then((x) => setAppCount(x)),
        queryConfigcount().then((x) => setConfigCount(x)),
      ]),
    [],
  );

  useEffect(() => {
    loadCounts();
    loadLive();
    const id = setInterval(loadLive, POLL_INTERVAL);
    return () => clearInterval(id);
  }, [loadCounts, loadLive]);

  const refresh = () => {
    setRefreshing(true);
    Promise.allSettled([loadCounts(), loadLive()]).finally(() => setRefreshing(false));
  };

  const summary = useMemo(() => summarizeNodes(nodes), [nodes]);
  const chip = getDbChipState(loaded, status);
  const dbTone = chip?.tone ?? 'unknown';
  const dbLabel = formatMessage({ id: `component.nodeTopology.db.${dbTone}` });
  const embeddedDb = getDbProvider() === 'sqlite' ? 'sqlite' : undefined;
  const clientCount = nodes.reduce((count, node) => count + (node.clientCount ?? 0), 0);
  const offline = summary.total - summary.online;
  const envCount = getEnvList()?.length ?? 0;
  const userName = getUserInfo()?.name || 'admin';

  let serviceSub: string | undefined;
  let serviceTone: 'ok' | 'warn' | undefined;
  if (services) {
    const unhealthy = services.serviceCount - services.serviceOnCount;
    if (services.serviceCount === 0) {
      serviceSub = formatMessage({ id: 'pages.home.kpi.noService' });
    } else if (unhealthy > 0) {
      serviceSub = formatMessage({ id: 'pages.home.kpi.unhealthy' }, { count: unhealthy });
      serviceTone = 'warn';
    } else {
      serviceSub = formatMessage({ id: 'pages.home.kpi.allHealthy' });
      serviceTone = 'ok';
    }
  }

  return (
    <PageContainer pageHeaderRender={false}>
      <div className={styles.home}>
        <div className={styles.pageHead}>
          <h1>{formatMessage({ id: getGreetingId(new Date().getHours()) }, { name: userName })}</h1>
          <Button icon={<ReloadOutlined />} loading={refreshing} onClick={refresh}>
            {formatMessage({ id: 'pages.home.refresh' })}
          </Button>
        </div>

        <div className={styles.kpis}>
          <KpiCard
            to="/node"
            icon={<DatabaseOutlined />}
            label={formatMessage({ id: 'pages.home.summary.node' })}
            value={summary.online}
            suffix={`/ ${summary.total}`}
            sub={
              offline > 0
                ? formatMessage({ id: 'pages.home.kpi.offline' }, { count: offline })
                : formatMessage({ id: 'pages.home.kpi.allOnline' })
            }
            subTone={offline > 0 ? 'err' : 'ok'}
          />
          <KpiCard
            to="/app"
            icon={<AppstoreOutlined />}
            label={formatMessage({ id: 'pages.home.summary.app' })}
            value={appCount ?? '-'}
            sub={
              <>
                {formatMessage({ id: 'pages.home.kpi.manageApps' })}
                <RightOutlined style={{ fontSize: 10 }} />
              </>
            }
          />
          <KpiCard
            to="/app"
            icon={<TableOutlined />}
            label={formatMessage({ id: 'pages.home.summary.config' })}
            value={configCount ?? '-'}
            sub={formatMessage({ id: 'pages.home.kpi.envs' }, { count: envCount })}
          />
          <KpiCard
            to="/client"
            icon={<ApiOutlined />}
            label={formatMessage({ id: 'pages.home.summary.client' })}
            value={clientCount}
            sub={formatMessage({ id: 'pages.home.kpi.realtime' })}
            subTone="ok"
          />
          <KpiCard
            to="/service"
            icon={<CloudOutlined />}
            label={formatMessage({ id: 'pages.home.summary.service' })}
            value={services ? services.serviceOnCount : '-'}
            suffix={services ? `/ ${services.serviceCount}` : undefined}
            sub={serviceSub}
            subTone={serviceTone}
          />
        </div>

        <div className={styles.g21}>
          <section className={styles.card}>
            <header className={styles.cardHead}>
              <h3>{formatMessage({ id: 'pages.home.topology.title' })}</h3>
              <div className={styles.cardExtra}>
                <Link to="/node" className={styles.textLink}>
                  {formatMessage({ id: 'pages.home.topology.viewNodes' })}
                  <RightOutlined style={{ fontSize: 10 }} />
                </Link>
              </div>
            </header>
            <div className={`${styles.cardBody} ${styles.topologyBody}`}>
              <NodeTopology
                nodes={nodes}
                dbTone={dbTone}
                dbLabel={dbLabel}
                embeddedDb={embeddedDb}
                clients={nodeClients}
              />
            </div>
          </section>
          <SnapshotCard
            management={summary.management}
            ready={loaded && status ? status.snapshotReady : undefined}
            servingTotal={summary.serving.length}
            servingSynced={summary.synced}
          />
        </div>

        <div className={styles.g21}>
          <RecentPublishes />

          <LatestVisitApps />
        </div>
      </div>
    </PageContainer>
  );
};

export default Home;
