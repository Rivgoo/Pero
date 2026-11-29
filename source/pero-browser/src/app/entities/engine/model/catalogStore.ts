import { create } from 'zustand';
import { EngineClient } from '@core/services/EngineClient';
import { storageRepository } from '@core/services/StorageRepository';
import type {
  CatalogResponse,
  EngineStatusResponse
} from '@shared/contracts/engine.contracts';

export interface CatalogStoreState {
  readonly catalog: CatalogResponse | null;
  readonly status: EngineStatusResponse;
  readonly isLoading: boolean;

  hydrate: () => Promise<void>;
  refresh: () => Promise<void>;
  refreshStatus: () => Promise<void>;
  restartWorker: () => Promise<boolean>;
}

export const useCatalogStore = create<CatalogStoreState>((set) => ({
  catalog: null,
  status: {
    state: 'sleeping',
    hasOffscreenDocument: false
  },
  isLoading: true,

  hydrate: async () => {
    set({ isLoading: true });
    const cached = await storageRepository.getCatalogCache();
    if (cached?.catalog) {
      set({ catalog: cached.catalog });
    }

    const [freshCatalog, freshStatus] = await Promise.all([
      EngineClient.getCatalog(),
      EngineClient.getEngineStatus()
    ]);

    set({
      catalog: freshCatalog,
      status: freshStatus,
      isLoading: false
    });
  },

  refresh: async () => {
    set({ isLoading: true });
    const [freshCatalog, freshStatus] = await Promise.all([
      EngineClient.getCatalog(),
      EngineClient.getEngineStatus()
    ]);
    set({
      catalog: freshCatalog,
      status: freshStatus,
      isLoading: false
    });
  },

  refreshStatus: async () => {
    const freshStatus = await EngineClient.getEngineStatus();
    set({ status: freshStatus });
  },

  restartWorker: async () => {
    set({ isLoading: true });
    const ok = await EngineClient.restartWorker();
    const [freshCatalog, freshStatus] = await Promise.all([
      EngineClient.getCatalog(),
      EngineClient.getEngineStatus()
    ]);
    set({
      catalog: freshCatalog,
      status: freshStatus,
      isLoading: false
    });
    return ok;
  }
}));
