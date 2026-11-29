import {
  resolveDiagnosticChannel,
  resolveUnderlineVariant
} from '../../shared/config/diagnosticChannels';
import type {
  AnalysisScope,
  Diagnostic,
  DiagnosticCategory,
  DiagnosticSeverity,
  FixIconHint,
  FixKind,
  FixVisualTone,
  PresentedDiagnostic,
  PresentedFix,
  SuggestedFix
} from '../../shared/contracts/engine.contracts';
import ukLocale from './locales/uk.json';

export interface LocaleRuleDefinition {
  readonly title: string;
  readonly description: string;
}

type LocaleRules = Readonly<Record<string, LocaleRuleDefinition>>;
type LocaleDictionary = Readonly<Record<string, string>>;

const EN_DASH_RULES = new Set(['UK_UA_NUM_WRONG_DASH_RANGE', 'UK_UA_NUM_SPACED_RANGE']);
const EM_DASH_RULES = new Set([
  'UK_UA_PUNCT_HYPHEN_FOR_DASH',
  'UK_UA_PUNCT_DOUBLE_HYPHEN',
  'UK_UA_PUNCT_MISSING_SPACE_DASH'
]);
const SUBTLE_DIFF_RULES = new Set([
  'UK_UA_NUM_WRONG_DASH_RANGE',
  'UK_UA_NUM_SPACED_RANGE',
  'UK_UA_PUNCT_HYPHEN_FOR_DASH',
  'UK_UA_PUNCT_DOUBLE_HYPHEN'
]);

const WHITESPACE_ONLY_REGEX = /^[ \t]+$/;

export class IssuePresenter {
  static hydrate(diagnostic: Diagnostic): PresentedDiagnostic {
    const rules = ukLocale.rules as LocaleRules;
    const definition = rules[diagnostic.ruleId];

    const rawTitle = definition?.title ?? diagnostic.ruleId;
    const rawDescription = definition?.description ?? `Правило: ${diagnostic.ruleId}`;
    const args = diagnostic.messageArgs;

    return {
      ...diagnostic,
      title: IssuePresenter.interpolateArguments(rawTitle, args),
      description: IssuePresenter.interpolateArguments(rawDescription, args),
      channel: resolveDiagnosticChannel(diagnostic.category),
      underlineVariant: resolveUnderlineVariant(
        diagnostic.category,
        diagnostic.severity,
        diagnostic.ruleId
      ),
      hydratedFixes: diagnostic.fixes.map((fix, index) =>
        IssuePresenter.hydrateFix(fix, diagnostic, index)
      )
    };
  }

  static getRuleMetadata(ruleId: string): LocaleRuleDefinition | undefined {
    const rules = ukLocale.rules as LocaleRules;
    return rules[ruleId];
  }

  static getCategoryLabel(category: DiagnosticCategory): string {
    const categories = ukLocale.categories as LocaleDictionary;
    return categories[category] ?? category;
  }

  static getSeverityLabel(severity: DiagnosticSeverity): string {
    const severities = ukLocale.severities as LocaleDictionary;
    return severities[severity] ?? severity;
  }

  static getScopeLabel(scope: AnalysisScope): string {
    const scopes = ukLocale.scopes as LocaleDictionary;
    return scopes[scope] ?? scope;
  }

  static getFixKindLabel(kind: FixKind): string {
    const kinds = ukLocale.fixKinds as LocaleDictionary;
    return kinds[kind] ?? kind;
  }

  static getAddToDictionaryLabel(word: string): string {
    const fixes = ukLocale.fixes as LocaleDictionary;
    const template = fixes['fix.add_to_dictionary'] ?? 'Додати «{word}» до словника';
    return IssuePresenter.interpolateArguments(template, { word });
  }

  static getIgnoreSessionLabel(word?: string): string {
    const fixes = ukLocale.fixes as LocaleDictionary;
    if (word && word.trim().length > 0) {
      const template = fixes['fix.ignore_session'] ?? 'Пропустити «{word}» у цій сесії';
      return IssuePresenter.interpolateArguments(template, { word: word.trim() });
    }
    return fixes['fix.ignore_once'] ?? 'Пропустити це зауваження';
  }

  static getDisableRuleLabel(): string {
    const fixes = ukLocale.fixes as LocaleDictionary;
    return fixes['fix.disable_rule'] ?? 'Вимкнути правило';
  }

  private static hydrateFix(
    fix: SuggestedFix,
    diagnostic: Diagnostic,
    index: number
  ): PresentedFix {
    const fixes = ukLocale.fixes as LocaleDictionary;
    const joinedReplacement = fix.edits.map((edit) => edit.replacementText).join(' ');

    let label: string;
    let iconHint: FixIconHint = 'none';
    let tone: FixVisualTone = index === 0 ? 'primary' : 'secondary';
    let secondaryHint: string | undefined;
    let previewBefore: string | undefined;

    if (fix.kind === 'Delete') {
      tone = 'destructive';
      iconHint = 'delete';
      const customKey = fix.displayLabelKey ? fixes[fix.displayLabelKey] : undefined;

      if (fix.displayLabelKey === 'fix.delete_whitespace' && customKey) {
        label = customKey;
      } else if (
        fix.displayLabelKey === 'fix.delete_symbol' &&
        diagnostic.originalText.length === 1
      ) {
        const charTemplate = fixes['fix.delete_symbol_char'] ?? 'Видалити «{char}»';
        label = IssuePresenter.interpolateArguments(charTemplate, {
          char: diagnostic.originalText
        });
      } else {
        label = customKey ?? fixes['fix.delete_symbol'] ?? 'Видалити';
      }
    } else if (fix.displayLabelKey && fixes[fix.displayLabelKey]) {
      label = fixes[fix.displayLabelKey] ?? joinedReplacement;
      iconHint = fix.kind === 'Insert' ? 'insert' : 'none';
    } else if (fix.kind === 'Insert') {
      const inserted = fix.edits[0]?.replacementText ?? '';
      if (WHITESPACE_ONLY_REGEX.test(inserted)) {
        label = fixes['fix.insert_space'] ?? 'Додати пробіл';
        iconHint = 'space';
      } else if (inserted.trim().length > 0) {
        label = inserted;
        iconHint = 'insert';
      } else {
        label = fixes['fix.insert'] ?? 'Вставити';
        iconHint = 'insert';
      }
    } else if (WHITESPACE_ONLY_REGEX.test(joinedReplacement)) {
      label = fixes['fix.single_space'] ?? 'Один пробіл';
      iconHint = 'space';
    } else {
      label = joinedReplacement;
      if (fix.kind === 'Split') {
        iconHint = 'split';
      } else if (fix.kind === 'Merge') {
        iconHint = 'merge';
      }
    }

    if (EN_DASH_RULES.has(diagnostic.ruleId)) {
      secondaryHint = fixes['hint.en_dash'] ?? 'коротке тире';
    } else if (EM_DASH_RULES.has(diagnostic.ruleId)) {
      secondaryHint = fixes['hint.em_dash'] ?? 'тире';
    }

    if (
      SUBTLE_DIFF_RULES.has(diagnostic.ruleId) &&
      diagnostic.originalText.length > 0 &&
      diagnostic.originalText.length <= 24 &&
      label.length <= 24 &&
      diagnostic.originalText !== label
    ) {
      previewBefore = diagnostic.originalText;
    }

    return {
      ...fix,
      label,
      secondaryHint,
      previewBefore,
      tone,
      iconHint
    };
  }

  private static interpolateArguments(
    text: string,
    args?: Readonly<Record<string, string>>
  ): string {
    if (!args) return text;

    let result = text;
    for (const [key, value] of Object.entries(args)) {
      const escapedKey = key.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
      const regex = new RegExp(`\\{${escapedKey}\\}`, 'gi');
      const safeReplacement = String(value);
      result = result.replace(regex, () => safeReplacement);
    }

    return result;
  }
}
