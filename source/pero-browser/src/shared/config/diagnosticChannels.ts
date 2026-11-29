import type { DiagnosticCategory, DiagnosticSeverity } from '../contracts/engine.contracts';

export type DiagnosticChannel = 'spelling' | 'grammar' | 'mechanics' | 'style';

export type UnderlineVariant = 'wavy' | 'dotted' | 'solid' | 'dashed';

export interface DiagnosticChannelMeta {
  readonly channel: DiagnosticChannel;
  readonly colorVar: string;
  readonly bgVar: string;
  readonly hoverBgVar: string;
  readonly defaultUnderline: UnderlineVariant;
  readonly order: number;
}

export const DIAGNOSTIC_CHANNELS: Readonly<Record<DiagnosticChannel, DiagnosticChannelMeta>> = {
  spelling: {
    channel: 'spelling',
    colorVar: 'var(--color-diag-spelling)',
    bgVar: 'var(--color-diag-spelling-bg)',
    hoverBgVar: 'var(--color-diag-spelling-hover)',
    defaultUnderline: 'wavy',
    order: 0
  },
  grammar: {
    channel: 'grammar',
    colorVar: 'var(--color-diag-grammar)',
    bgVar: 'var(--color-diag-grammar-bg)',
    hoverBgVar: 'var(--color-diag-grammar-hover)',
    defaultUnderline: 'solid',
    order: 1
  },
  mechanics: {
    channel: 'mechanics',
    colorVar: 'var(--color-diag-mechanics)',
    bgVar: 'var(--color-diag-mechanics-bg)',
    hoverBgVar: 'var(--color-diag-mechanics-hover)',
    defaultUnderline: 'solid',
    order: 2
  },
  style: {
    channel: 'style',
    colorVar: 'var(--color-diag-style)',
    bgVar: 'var(--color-diag-style-bg)',
    hoverBgVar: 'var(--color-diag-style-hover)',
    defaultUnderline: 'dashed',
    order: 3
  }
};

export function resolveDiagnosticChannel(category: DiagnosticCategory): DiagnosticChannel {
  switch (category) {
    case 'Spelling':
      return 'spelling';
    case 'Grammar':
    case 'Artifact':
      return 'grammar';
    case 'Punctuation':
    case 'Typography':
    case 'Spacing':
      return 'mechanics';
    case 'Style':
    case 'Consistency':
    case 'None':
    default:
      return 'style';
  }
}

export function resolveUnderlineVariant(
  category: DiagnosticCategory,
  severity: DiagnosticSeverity,
  ruleId?: string
): UnderlineVariant {
  if (severity === 'Error') {
    return 'wavy';
  }
  if (ruleId === 'UK_UA_SPELLING_UNKNOWN_WORD') {
    return 'dotted';
  }
  const channel = resolveDiagnosticChannel(category);
  return DIAGNOSTIC_CHANNELS[channel].defaultUnderline;
}

export function getChannelMeta(category: DiagnosticCategory): DiagnosticChannelMeta {
  return DIAGNOSTIC_CHANNELS[resolveDiagnosticChannel(category)];
}
