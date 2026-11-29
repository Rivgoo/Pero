import { useEffect, type ReactNode } from 'react';
import { bindExtensionPageTheme } from '@core/services/ThemeService';
import { ToastContainer, Tooltip } from '@shared/ui';
import { useCatalogStore } from '@app/entities/engine/model/catalogStore';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';
import { ErrorBoundary } from './ErrorBoundary';

export interface AppProvidersProps {
  readonly children: ReactNode;
}

export function AppProviders({ children }: AppProvidersProps) {
  const hydratePreferences = usePreferencesStore((s) => s.hydrate);
  const subscribeStorage = usePreferencesStore((s) => s.subscribeStorage);
  const hydrateCatalog = useCatalogStore((s) => s.hydrate);

  useEffect(() => {
    const unbindTheme = bindExtensionPageTheme();
    const unsubStorage = subscribeStorage();

    void Promise.all([hydratePreferences(), hydrateCatalog()]);

    return () => {
      unbindTheme();
      unsubStorage();
    };
  }, [hydratePreferences, subscribeStorage, hydrateCatalog]);

  return (
    <ErrorBoundary>
      <Tooltip.Provider delayDuration={400}>
        {children}
        <ToastContainer />
      </Tooltip.Provider>
    </ErrorBoundary>
  );
}
