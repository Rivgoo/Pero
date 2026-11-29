import { useState, type ReactNode } from 'react';
import {
  IconBooks,
  IconChevronLeft,
  IconChevronRight,
  IconLayoutDashboard,
  IconMicroscope,
  IconSettings
} from '@tabler/icons-react';
import { SIDEBAR_COLLAPSED_STORAGE_KEY } from '@shared/config/constants';
import { PeroLogo, Tooltip } from '@shared/ui';
import { useCatalogStore } from '@app/entities/engine/model/catalogStore';
import { ThemeToggle } from '@app/features/theme-switcher/ui/ThemeToggle';
import styles from './Sidebar.module.css';

export type WorkbenchViewId = 'dashboard' | 'inspector' | 'morphology' | 'settings';

interface SidebarProps {
  readonly currentView: WorkbenchViewId;
  readonly onNavigate: (view: WorkbenchViewId) => void;
}

const NAV_ITEMS: ReadonlyArray<{
  readonly id: WorkbenchViewId;
  readonly label: string;
  readonly icon: ReactNode;
}> = [
  { id: 'dashboard', label: 'Головна', icon: <IconLayoutDashboard size={20} /> },
  { id: 'inspector', label: 'Інспектор рушія', icon: <IconMicroscope size={20} /> },
  { id: 'morphology', label: 'Морфологія', icon: <IconBooks size={20} /> },
  { id: 'settings', label: 'Налаштування', icon: <IconSettings size={20} /> }
];

function readInitialCollapsed(): boolean {
  try {
    return window.localStorage.getItem(SIDEBAR_COLLAPSED_STORAGE_KEY) === 'true';
  } catch {
    return false;
  }
}

export function Sidebar({ currentView, onNavigate }: SidebarProps) {
  const [collapsed, setCollapsed] = useState(readInitialCollapsed);
  const engineVersion = useCatalogStore((s) => s.catalog?.engineVersion);
  const manifestVersion =
    typeof chrome !== 'undefined' && chrome.runtime?.getManifest
      ? chrome.runtime.getManifest().version
      : '0.3.0';

  const handleToggle = () => {
    setCollapsed((prev) => {
      const next = !prev;
      try {
        window.localStorage.setItem(SIDEBAR_COLLAPSED_STORAGE_KEY, String(next));
      } catch {
        // Ignore storage write errors
      }
      return next;
    });
  };

  return (
    <aside className={styles.sidebar} data-collapsed={collapsed || undefined} aria-label="Навігація Pero">
      <div className={styles.header}>
        <PeroLogo size="md" />
        {!collapsed && <span className={styles.brandName}>Pero</span>}
      </div>

      <button
        type="button"
        className={styles.railToggle}
        onClick={handleToggle}
        aria-label={collapsed ? 'Розгорнути бічну панель' : 'Згорнути бічну панель'}
      >
        {collapsed ? <IconChevronRight size={15} /> : <IconChevronLeft size={15} />}
      </button>

      <nav className={styles.nav}>
        {NAV_ITEMS.map((item) => {
          const isActive = currentView === item.id;
          const btn = (
            <button
              key={item.id}
              type="button"
              className={styles.navItem}
              data-active={isActive || undefined}
              aria-current={isActive ? 'page' : undefined}
              onClick={() => onNavigate(item.id)}
            >
              <span className={styles.iconSlot} aria-hidden="true">
                {item.icon}
              </span>
              {!collapsed && <span>{item.label}</span>}
            </button>
          );

          return collapsed ? (
            <Tooltip.Root key={item.id}>
              <Tooltip.Trigger asChild>{btn}</Tooltip.Trigger>
              <Tooltip.Content side="right" sideOffset={12}>
                {item.label}
              </Tooltip.Content>
            </Tooltip.Root>
          ) : (
            btn
          );
        })}
      </nav>

      <footer className={styles.footer}>
        {!collapsed && (
          <span className={styles.versionMeta}>
            v{manifestVersion}
            {engineVersion ? ` · Engine ${engineVersion}` : ''}
          </span>
        )}
        <ThemeToggle variant="icon" />
      </footer>
    </aside>
  );
}
