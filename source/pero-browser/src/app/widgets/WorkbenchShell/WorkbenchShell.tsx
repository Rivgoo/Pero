import type { ReactNode } from 'react';
import { Heading } from '@shared/ui';
import { Sidebar, type WorkbenchViewId } from './Sidebar';
import styles from './WorkbenchShell.module.css';

export interface WorkbenchShellProps {
  readonly currentView: WorkbenchViewId;
  readonly onNavigate: (view: WorkbenchViewId) => void;
  readonly title: string;
  readonly headerActions?: ReactNode;
  readonly children: ReactNode;
}

export function WorkbenchShell({
  currentView,
  onNavigate,
  title,
  headerActions,
  children
}: WorkbenchShellProps) {
  return (
    <div className={styles.layout}>
      <Sidebar currentView={currentView} onNavigate={onNavigate} />
      <main className={styles.main}>
        <header className={styles.header}>
          <Heading as="h1" variant="h3">
            {title}
          </Heading>
          {headerActions && <div className={styles.headerActions}>{headerActions}</div>}
        </header>
        <section className={styles.content}>{children}</section>
      </main>
    </div>
  );
}
