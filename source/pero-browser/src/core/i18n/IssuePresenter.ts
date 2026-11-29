import {
  Diagnostic,
  DiagnosticCategory,
  DiagnosticSeverity,
  HydratedDiagnostic,
  HydratedFix,
  SuggestedFix
} from '../../shared/contracts';
import ukLocale from './locales/uk.json';

interface LocaleRuleDefinition {
  readonly title: string;
  readonly description: string;
}

type LocaleRules = Readonly<Record<string, LocaleRuleDefinition>>;
type LocaleDictionary = Readonly<Record<string, string>>;

export class IssuePresenter {
  static hydrate(diagnostic: Diagnostic): HydratedDiagnostic {
    const rules = ukLocale.rules as LocaleRules;
    const definition = rules[diagnostic.ruleId];

    const rawTitle = definition?.title ?? diagnostic.ruleId;
    const rawDescription = definition?.description ?? `Rule Id: ${diagnostic.ruleId}`;
    const args = diagnostic.messageArgs;

    return {
      ...diagnostic,
      title: IssuePresenter.interpolateArguments(rawTitle, args),
      description: IssuePresenter.interpolateArguments(rawDescription, args),
      hydratedFixes: diagnostic.fixes.map(IssuePresenter.hydrateFix)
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

  static getAddToDictionaryLabel(word: string): string {
    const fixes = ukLocale.fixes as LocaleDictionary;
    const template = fixes['fix.add_to_dictionary'] ?? 'Додати «{word}» до словника';
    return IssuePresenter.interpolateArguments(template, { word });
  }

  private static hydrateFix(fix: SuggestedFix): HydratedFix {
    const fixes = ukLocale.fixes as LocaleDictionary;

    let label: string;
    if (fix.displayLabelKey && fixes[fix.displayLabelKey]) {
      label = fixes[fix.displayLabelKey];
    } else if (fix.kind === 'Delete') {
      label = fixes['fix.delete_symbol'] ?? 'Видалити';
    } else if (fix.kind === 'Insert') {
      const inserted = fix.edits[0]?.replacementText ?? '';
      label = inserted.trim().length > 0 ? inserted : (fixes['fix.insert'] ?? 'Вставити');
    } else {
      label = fix.edits.map(e => e.replacementText).join(' ');
    }

    return {
      ...fix,
      label
    };
  }

  private static interpolateArguments(text: string, args?: Readonly<Record<string, string>>): string {
    if (!args) return text;

    return Object.entries(args).reduce((currentText, [key, value]) => {
      const searchRegex = new RegExp(`\\{${key}\\}`, 'gi');
      return currentText.replace(searchRegex, String(value));
    }, text);
  }
}
