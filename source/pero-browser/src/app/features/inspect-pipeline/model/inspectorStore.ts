import { create } from 'zustand';
import { EngineClient } from '@core/services/EngineClient';
import type {
  AnalysisProfileOverrides,
  DiagnosticCategory,
  InspectResponse
} from '@shared/contracts/engine.contracts';
import { INSPECTOR_PRESETS } from './samplePresets';

export type InspectorTabId =
  | 'diagnostics'
  | 'arbitration'
  | 'sourcemap'
  | 'structure'
  | 'morphology'
  | 'energy'
  | 'telemetry';

export interface InspectorSandboxProfile {
  readonly useCustomOverrides: boolean;
  readonly enableDeepFuzzy: boolean;
  readonly maxSuggestions: number;
  readonly disabledCategories: ReadonlyArray<DiagnosticCategory>;
  readonly sessionIgnoredWordsRaw: string;
}

export interface InspectorState {
  readonly inputText: string;
  readonly activeTab: InspectorTabId;
  readonly selectedDiagnosticIndex: number | null;
  readonly selectedTokenDocIndex: number | null;
  readonly report: InspectResponse | null;
  readonly isRunning: boolean;
  readonly sandbox: InspectorSandboxProfile;

  setInputText: (text: string) => void;
  setActiveTab: (tab: InspectorTabId) => void;
  setSelectedDiagnosticIndex: (idx: number | null) => void;
  setSelectedTokenDocIndex: (docIdx: number | null) => void;
  updateSandbox: (patch: Partial<InspectorSandboxProfile>) => void;
  resetSandbox: () => void;
  loadPreset: (presetId: string) => Promise<void>;
  runInspection: (textOverride?: string) => Promise<void>;
}

const DEFAULT_SANDBOX: InspectorSandboxProfile = {
  useCustomOverrides: false,
  enableDeepFuzzy: true,
  maxSuggestions: 5,
  disabledCategories: [],
  sessionIgnoredWordsRaw: ''
};

function buildSandboxOverrides(sandbox: InspectorSandboxProfile): AnalysisProfileOverrides | undefined {
  if (!sandbox.useCustomOverrides) {
    return undefined;
  }

  const ignoredWords = sandbox.sessionIgnoredWordsRaw
    .split(/[,\n]+/)
    .map((w) => w.trim())
    .filter((w) => w.length > 0);

  return {
    disabledCategories: sandbox.disabledCategories,
    maxSuggestionsPerDiagnostic: sandbox.maxSuggestions,
    sessionIgnoredWords: ignoredWords.length > 0 ? ignoredWords : undefined,
    languageOptions: {
      enableDeepFuzzy: String(sandbox.enableDeepFuzzy)
    }
  };
}

export const useInspectorStore = create<InspectorState>((set, get) => ({
  inputText: INSPECTOR_PRESETS[0]?.text ?? '',
  activeTab: 'diagnostics',
  selectedDiagnosticIndex: null,
  selectedTokenDocIndex: null,
  report: null,
  isRunning: false,
  sandbox: DEFAULT_SANDBOX,

  setInputText: (text) => set({ inputText: text }),
  setActiveTab: (tab) => set({ activeTab: tab }),
  setSelectedDiagnosticIndex: (idx) => set({ selectedDiagnosticIndex: idx }),
  setSelectedTokenDocIndex: (docIdx) => set({ selectedTokenDocIndex: docIdx }),

  updateSandbox: (patch) =>
    set((state) => ({
      sandbox: { ...state.sandbox, ...patch }
    })),

  resetSandbox: () => set({ sandbox: DEFAULT_SANDBOX }),

  loadPreset: async (presetId) => {
    const preset = INSPECTOR_PRESETS.find((p) => p.id === presetId);
    if (!preset) return;
    set({ inputText: preset.text, selectedDiagnosticIndex: null, selectedTokenDocIndex: null });
    await get().runInspection(preset.text);
  },

  runInspection: async (textOverride) => {
    const text = textOverride ?? get().inputText;
    set({ isRunning: true });
    const response = await EngineClient.inspectText(text, {
      profileOverrides: buildSandboxOverrides(get().sandbox)
    });
    set({
      report: response,
      isRunning: false,
      selectedDiagnosticIndex: response.diagnostics.length > 0 ? 0 : null
    });
  }
}));
