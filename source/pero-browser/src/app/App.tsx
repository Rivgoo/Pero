import { IconRefresh } from '@tabler/icons-react';
import { useHashRoute } from '@shared/lib/hooks/useHashRoute';
import { Button } from '@shared/ui';
import { useCatalogStore } from './entities/engine/model/catalogStore';
import { EngineStatusBadge } from './entities/engine/ui/EngineStatusBadge';
import { DashboardPage } from './pages/dashboard/DashboardPage';
import { PipelineInspectorPage } from './pages/inspector/PipelineInspectorPage';
import { MorphologyPage } from './pages/morphology/MorphologyPage';
import { SettingsPage, type SettingsTabId } from './pages/settings/SettingsPage';
import type { WorkbenchViewId } from './widgets/WorkbenchShell/Sidebar';
import { WorkbenchShell } from './widgets/WorkbenchShell/WorkbenchShell';

const VALID_VIEWS = new Set<WorkbenchViewId>(['dashboard', 'inspector', 'morphology', 'settings']);
const VALID_SETTINGS_TABS = new Set<SettingsTabId>([
  'general',
  'rules',
  'dictionary',
  'exclusions',
  'engine'
]);

const VIEW_TITLES: Readonly<Record<WorkbenchViewId, string>> = {
  dashboard: 'Панель огляду',
  inspector: 'Інспектор рушія',
  morphology: 'Морфологічний довідник',
  settings: 'Налаштування'
};

export function App() {
  const { view, params, navigate, setSearchParams } = useHashRoute('dashboard');
  const catalog = useCatalogStore((s) => s.catalog);
  const status = useCatalogStore((s) => s.status);
  const isLoading = useCatalogStore((s) => s.isLoading);
  const refresh = useCatalogStore((s) => s.refresh);

  const normalizedView: WorkbenchViewId =
    view === 'debug'
      ? 'inspector'
      : VALID_VIEWS.has(view as WorkbenchViewId)
        ? (view as WorkbenchViewId)
        : 'dashboard';

  const rawSettingsTab = params.get('tab') as SettingsTabId | null;
  const activeSettingsTab: SettingsTabId =
    rawSettingsTab && VALID_SETTINGS_TABS.has(rawSettingsTab) ? rawSettingsTab : 'general';

  const headerActions = (
    <>
      <EngineStatusBadge status={status} engineVersion={catalog?.engineVersion} />
      {normalizedView === 'dashboard' && (
        <Button
          variant="outline"
          size="sm"
          isLoading={isLoading}
          leftSlot={<IconRefresh size={15} />}
          onClick={() => {
            void refresh();
          }}
        >
          Оновити
        </Button>
      )}
    </>
  );

  return (
    <WorkbenchShell
      currentView={normalizedView}
      onNavigate={(nextView) => navigate(nextView)}
      title={VIEW_TITLES[normalizedView]}
      headerActions={headerActions}
    >
      {normalizedView === 'dashboard' && (
        <DashboardPage onNavigate={(nextView) => navigate(nextView)} />
      )}
      {normalizedView === 'inspector' && <PipelineInspectorPage />}
      {normalizedView === 'morphology' && (
        <MorphologyPage
          initialQuery={params.get('q') ?? undefined}
          onQueryChange={(q) => setSearchParams({ q })}
        />
      )}
      {normalizedView === 'settings' && (
        <SettingsPage
          activeTab={activeSettingsTab}
          onTabChange={(tab) => setSearchParams({ tab })}
        />
      )}
    </WorkbenchShell>
  );
}
