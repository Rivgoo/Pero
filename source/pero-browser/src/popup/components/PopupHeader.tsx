import { IconMoon, IconSun } from '@tabler/icons-react';
import type { EngineStatusResponse } from '@shared/contracts/engine.contracts';
import type { ResolvedTheme } from '@shared/contracts/storage.contracts';
import { Badge, IconButton, PeroLogo, Tooltip } from '@shared/ui';
import styles from '../PopupApp.module.css';

interface PopupHeaderProps {
  readonly version: string;
  readonly engineStatus: EngineStatusResponse;
  readonly resolvedTheme: ResolvedTheme;
  readonly onToggleTheme: () => void;
}

export function PopupHeader({
  version,
  engineStatus,
  resolvedTheme,
  onToggleTheme
}: PopupHeaderProps) {
  const statusBadge = (() => {
    switch (engineStatus.state) {
      case 'ready':
        return <Badge variant="success">Готовий</Badge>;
      case 'initializing':
        return <Badge variant="warning">Запуск…</Badge>;
      case 'sleeping':
        return <Badge variant="default">Очікування</Badge>;
      case 'error':
        return <Badge variant="error">Помилка</Badge>;
      default:
        return <Badge variant="default">Вимкнено</Badge>;
    }
  })();

  return (
    <header className={styles.header}>
      <div className={styles.brandGroup}>
        <PeroLogo size="sm" />
        <span className={styles.brandTitle}>Pero</span>
        <span className={styles.versionTag}>v{version}</span>
      </div>

      <div className={styles.headerControls}>
        {statusBadge}
        <Tooltip.Root>
          <Tooltip.Trigger asChild>
            <IconButton
              icon={resolvedTheme === 'dark' ? <IconSun size={17} /> : <IconMoon size={17} />}
              aria-label={resolvedTheme === 'dark' ? 'Увімкнути світлу тему' : 'Увімкнути темну тему'}
              size="sm"
              variant="ghost"
              onClick={onToggleTheme}
            />
          </Tooltip.Trigger>
          <Tooltip.Content side="bottom">
            {resolvedTheme === 'dark' ? 'Світла тема' : 'Темна тема'}
          </Tooltip.Content>
        </Tooltip.Root>
      </div>
    </header>
  );
}
