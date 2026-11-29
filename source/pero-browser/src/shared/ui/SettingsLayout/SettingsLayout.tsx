import { createContext, use, type ReactNode } from 'react';
import styles from './SettingsLayout.module.css';

export interface SettingsNavItem<T extends string = string> {
  readonly id: T;
  readonly label: string;
  readonly icon: ReactNode;
  readonly badge?: ReactNode;
}

interface SettingsContextValue {
  readonly activeTab: string;
  readonly setActiveTab: (id: string) => void;
}

const SettingsContext = createContext<SettingsContextValue | null>(null);

function useSettingsLayout(): SettingsContextValue {
  const ctx = use(SettingsContext);
  if (!ctx) {
    throw new Error('SettingsLayout subcomponents must be rendered inside SettingsLayout.Root');
  }
  return ctx;
}

export const SettingsLayout = {
  Root<T extends string>({
    activeTab,
    onTabChange,
    children
  }: {
    readonly activeTab: T;
    readonly onTabChange: (id: T) => void;
    readonly children: ReactNode;
  }) {
    return (
      <SettingsContext
        value={{
          activeTab,
          setActiveTab: (id) => onTabChange(id as T)
        }}
      >
        <div className={styles.root}>{children}</div>
      </SettingsContext>
    );
  },

  Sidebar<T extends string>({ items }: { readonly items: ReadonlyArray<SettingsNavItem<T>> }) {
    const { activeTab, setActiveTab } = useSettingsLayout();

    return (
      <nav className={styles.sidebar} aria-label="Розділи налаштувань">
        {items.map((item) => {
          const isActive = activeTab === item.id;
          return (
            <button
              key={item.id}
              type="button"
              className={styles.navItem}
              data-active={isActive || undefined}
              aria-current={isActive ? 'page' : undefined}
              onClick={() => setActiveTab(item.id)}
            >
              <span className={styles.navItemLeft}>
                <span aria-hidden="true">{item.icon}</span>
                <span>{item.label}</span>
              </span>
              {item.badge}
            </button>
          );
        })}
      </nav>
    );
  },

  Content({ children }: { readonly children: ReactNode }) {
    return <div className={styles.content}>{children}</div>;
  }
};
