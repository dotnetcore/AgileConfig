import { PageContainer } from '@ant-design/pro-components';
import React, { useEffect, useState } from 'react';
import { queryServerNodeStatus } from './service';
import Summary, { summaryProps } from './comps/summary';
import { NodeItem } from './../Nodes/data';
import LatestVisitApps from './comps/latestVisitApps';

const home: React.FC = () => {
  const [serverNodeStatus, setServerNodeStatus] = useState<summaryProps>({
    clientCount: 0,
    nodeCount: 0,
    nodeOnCount: 0
  });
  const getServerNodeClientInfos = () => {
    queryServerNodeStatus().then((nodes: NodeItem[]) => {
      const list = nodes ?? [];
      setServerNodeStatus({
        clientCount: list.reduce((count, node) => count + (node.clientCount ?? 0), 0),
        nodeCount: list.length,
        nodeOnCount: list.filter(node => node.online).length
      });
    });
  }

  useEffect(() => {
    getServerNodeClientInfos();
    const id = setInterval(() => {
      getServerNodeClientInfos();
    }, 5000);
    return () => clearInterval(id);
  }, []);
  return (
    <PageContainer pageHeaderRender={false}>
      <Summary clientCount={serverNodeStatus.clientCount} nodeCount={serverNodeStatus.nodeCount} nodeOnCount={serverNodeStatus.nodeOnCount}></Summary>
      <LatestVisitApps />
    </PageContainer>
  );
}
export default home;