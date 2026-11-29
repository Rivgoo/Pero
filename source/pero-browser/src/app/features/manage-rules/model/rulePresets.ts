import type { DiagnosticCategory } from '@shared/contracts/engine.contracts';

export interface RulePreset {
  readonly id: string;
  readonly label: string;
  readonly description: string;
  readonly disabledCategories: ReadonlyArray<DiagnosticCategory>;
  readonly disabledRules: ReadonlyArray<string>;
}

export const RULE_PRESETS: ReadonlyArray<RulePreset> = [
  {
    id: 'standard',
    label: 'Стандартний (усі 41)',
    description: 'Повна перевірка орфографії, граматики, пунктуації, типографіки й артефактів.',
    disabledCategories: [],
    disabledRules: []
  },
  {
    id: 'spelling-only',
    label: 'Лише орфографія',
    description: 'Перевіряє лише орфографічні помилки та невідомі слова.',
    disabledCategories: ['Grammar', 'Punctuation', 'Typography', 'Spacing', 'Style', 'Artifact'],
    disabledRules: []
  },
  {
    id: 'no-style',
    label: 'Без стилістики',
    description: 'Вимикає м’які рекомендації стилістики та регістру.',
    disabledCategories: ['Style'],
    disabledRules: []
  }
];
