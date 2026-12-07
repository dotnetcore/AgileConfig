import React from 'react';
import styles from './index.less';

export type PageHeaderProps = {
  title: React.ReactNode;
  /** Text for a square initial avatar before the title; its first character is shown. */
  avatar?: string;
  /** Inline items after the title, e.g. an id chip or a visibility badge. */
  meta?: React.ReactNode;
  /** Secondary line under the title. */
  description?: React.ReactNode;
  /** Buttons on the right. */
  actions?: React.ReactNode;
};

/** Page title row shared by the management pages: avatar, title, meta, description and actions. */
const PageHeader: React.FC<PageHeaderProps> = ({ title, avatar, meta, description, actions }) => {
  const initial = avatar?.trim().charAt(0).toUpperCase();
  return (
    <div className={styles.head}>
      {initial && (
        <span className={styles.avatar} aria-hidden>
          {initial}
        </span>
      )}
      <div className={styles.main}>
        <div className={styles.titleRow}>
          <h1 className={styles.title}>{title}</h1>
          {meta}
        </div>
        {description && <div className={styles.description}>{description}</div>}
      </div>
      {actions && <div className={styles.actions}>{actions}</div>}
    </div>
  );
};

export default PageHeader;
