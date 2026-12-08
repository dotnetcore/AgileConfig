import type { DbChipTone } from '@/components/DatabaseStatusBanner/notice';
import type { NodeItem } from '@/pages/Nodes/data';
import type { NodeSyncState } from '@/utils/nodeSync';
import { getManagementNode, getNodeSyncState, getServingNodes } from '@/utils/nodeSync';
import { useIntl } from '@umijs/max';
import React, { useLayoutEffect, useRef, useState } from 'react';
import { shortHash } from '../HashChip/shortHash';
import styles from './index.less';
import { layoutTopology, pillWidth, truncate } from './layout';

export type NodeTopologyProps = {
  nodes: NodeItem[];
  /** Database state of the management node, from /health/status. */
  dbTone: DbChipTone;
  dbLabel: string;
  /** Provider of a database embedded in the management node (sqlite): tagged on that node instead of a database box. */
  embeddedDb?: string;
};

const dotClass: Record<NodeSyncState, string> = {
  synced: styles.ok,
  behind: styles.warn,
  offline: styles.off,
};

const dbDotClass: Record<DbChipTone, string> = {
  ok: styles.ok,
  warn: styles.warn,
  err: styles.err,
  unknown: styles.off,
};

const DbIcon: React.FC<{ x: number; y: number }> = ({ x, y }) => (
  <svg x={x} y={y} width={20} height={20} viewBox="0 0 24 24">
    <g className={styles.icon}>
      <ellipse cx="12" cy="5" rx="8" ry="3" />
      <path d="M4 5v14c0 1.7 3.6 3 8 3s8-1.3 8-3V5" />
      <path d="M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3" />
    </g>
  </svg>
);

/** Content width of the element behind the returned ref, kept current with a ResizeObserver. */
function useContainerWidth<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  const [width, setWidth] = useState<number>();

  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) return undefined;
    setWidth(element.clientWidth);
    if (typeof ResizeObserver === 'undefined') return undefined;
    const observer = new ResizeObserver((entries) => {
      const entry = entries[entries.length - 1];
      if (entry) setWidth(entry.contentRect.width);
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  return [ref, width] as const;
}

/** SVG topology: database (or an embedded sqlite tag) → management node → service nodes, colored by snapshot sync state. */
const NodeTopology: React.FC<NodeTopologyProps> = ({ nodes, dbTone, dbLabel, embeddedDb }) => {
  const { formatMessage } = useIntl();
  const [wrapRef, containerWidth] = useContainerWidth<HTMLDivElement>();
  const management = getManagementNode(nodes);
  const items = getServingNodes(nodes);
  // Drawn 1:1 up to the maximum canvas width (then centered); narrower containers scale it down.
  const layout = layoutTopology(items.length, containerWidth, { database: !embeddedDb });
  const { db, management: mgmt, centerY } = layout;
  const badgeLabel = formatMessage({ id: 'component.nodeTopology.management' });
  const badgeWidth = pillWidth(badgeLabel);
  const embeddedX = mgmt.x + 16 + badgeWidth + 8;
  // Room for the status dot in front of the provider name.
  const embeddedWidth = embeddedDb ? pillWidth(embeddedDb) + 10 : 0;
  const managementVersion = management?.snapshotVersion;
  const stateLabel = (state: NodeSyncState) => formatMessage({ id: `component.nodeSync.${state}` });

  return (
    <div className={styles.wrap} ref={wrapRef}>
      <div className={styles.canvas} style={{ maxWidth: layout.width }}>
        <svg
          className={styles.topology}
          viewBox={`0 0 ${layout.width} ${layout.height}`}
          role="img"
          aria-label={formatMessage({ id: 'pages.home.topology.title' })}
          data-testid="node-topology"
        >
          {layout.dbLink && <path className={`${styles.link} ${styles[`db-${dbTone}`]}`} d={layout.dbLink} />}
          {layout.dbLink && dbTone === 'ok' && (
            <path className={`${styles.flow} ${styles.flowPrimary}`} d={layout.dbLink} data-testid="topology-flow" />
          )}
          {items.length === 0 ? (
            <path className={`${styles.link} ${styles.placeholderLink}`} d={layout.serviceLinks[0]} />
          ) : (
            items.map((node, index) => {
              const state = getNodeSyncState(node, managementVersion);
              return (
                <React.Fragment key={`link-${node.id}`}>
                  <path className={`${styles.link} ${styles[state]}`} d={layout.serviceLinks[index]} />
                  {state !== 'offline' && (
                    <path
                      className={`${styles.flow} ${state === 'behind' ? styles.flowWarning : ''}`}
                      d={layout.serviceLinks[index]}
                      data-testid="topology-flow"
                    />
                  )}
                </React.Fragment>
              );
            })
          )}
          {items.length > 0 && !layout.compact && (
            <text
              className={styles.sub}
              x={mgmt.x + mgmt.width + 14}
              y={centerY - 10}
              style={{ fontSize: 11, paintOrder: 'stroke', stroke: 'var(--ant-color-bg-container, #fff)', strokeWidth: 4 }}
            >
              {formatMessage({ id: 'component.nodeTopology.sync' })}
            </text>
          )}

          {db && (
            <g data-testid="topology-db">
              <rect className={styles.box} x={db.x} y={db.y} width={db.width} height={db.height} rx={10} />
              <DbIcon x={db.x + 14} y={db.y + 12} />
              <text className={styles.title} x={db.x + 42} y={db.y + 27}>
                {formatMessage({ id: 'component.nodeTopology.database' })}
              </text>
              <circle className={dbDotClass[dbTone]} cx={db.x + 18} cy={db.y + 47} r={4} />
              <text className={styles.sub} x={db.x + 28} y={db.y + 51}>
                {dbLabel}
              </text>
            </g>
          )}

          <g data-testid="topology-management">
            {management && <title>{management.id}</title>}
            <rect
              className={`${styles.box} ${styles.mgmt}`}
              x={mgmt.x}
              y={mgmt.y}
              width={mgmt.width}
              height={mgmt.height}
              rx={12}
            />
            <rect className={styles.primaryFill} x={mgmt.x + 16} y={mgmt.y + 14} width={badgeWidth} height={20} rx={6} />
            <text className={styles.badgeText} x={mgmt.x + 16 + badgeWidth / 2} y={mgmt.y + 28} textAnchor="middle">
              {badgeLabel}
            </text>
            {embeddedDb && (
              <g data-testid="topology-embedded-db">
                <title>{`${formatMessage({ id: 'component.nodeTopology.database' })}: ${embeddedDb} · ${dbLabel}`}</title>
                <rect className={styles.embeddedPill} x={embeddedX} y={mgmt.y + 14} width={embeddedWidth} height={20} rx={6} />
                <circle className={dbDotClass[dbTone]} cx={embeddedX + 10} cy={mgmt.y + 24} r={3} />
                <text className={styles.embeddedText} x={embeddedX + 18} y={mgmt.y + 28}>
                  {embeddedDb}
                </text>
              </g>
            )}
            <text className={styles.title} x={mgmt.x + 16} y={mgmt.y + 56}>
              {management ? truncate(management.id, 22) : '-'}
            </text>
          </g>

          {items.length === 0 && (
            <g data-testid="topology-empty">
              <rect
                className={`${styles.box} ${styles.placeholder}`}
                x={layout.services[0].x}
                y={layout.services[0].y}
                width={layout.services[0].width}
                height={layout.services[0].height}
                rx={10}
              />
              <text
                className={styles.sub}
                x={layout.services[0].x + layout.services[0].width / 2}
                y={layout.services[0].y + 36}
                textAnchor="middle"
              >
                {formatMessage({ id: 'component.nodeTopology.noServiceNodes' })}
              </text>
            </g>
          )}

          {items.map((node, index) => {
            const box = layout.services[index];
            const state = getNodeSyncState(node, managementVersion);
            const titleY = box.y + (layout.compact ? box.height / 2 + 5 : 27);
            return (
              <g
                key={node.id}
                className={styles[`node-${state}`]}
                data-testid="topology-service"
                data-state={state}
                data-role={node.role}
              >
                <title>{`${node.id} · ${stateLabel(state)}${node.snapshotVersion ? ` · ${node.snapshotVersion}` : ''}`}</title>
                <rect className={styles.box} x={box.x} y={box.y} width={box.width} height={box.height} rx={10} />
                <circle className={dotClass[state]} cx={box.x + 16} cy={titleY - 5} r={4} />
                <text className={styles.title} x={box.x + 28} y={titleY}>
                  {truncate(node.id, 14)}
                </text>
                <text className={`${styles.hash} ${styles.serviceHash}`} x={box.x + box.width - 14} y={titleY} textAnchor="end">
                  {shortHash(node.snapshotVersion) || '-'}
                </text>
                {!layout.compact && (
                  <text className={styles.sub} x={box.x + 16} y={box.y + 50}>
                    {stateLabel(state)}
                  </text>
                )}
              </g>
            );
          })}
        </svg>
        <div className={styles.legend}>
          <span>
            <i className={`${styles.dot} ${styles.okBg}`} />
            {stateLabel('synced')}
          </span>
          <span>
            <i className={`${styles.dot} ${styles.warnBg}`} />
            {stateLabel('behind')}
          </span>
          <span>
            <i className={`${styles.dot} ${styles.offBg}`} />
            {stateLabel('offline')}
          </span>
          <span className={styles.note}>{formatMessage({ id: 'component.nodeTopology.transport' })}</span>
        </div>
      </div>
    </div>
  );
};

export default NodeTopology;
