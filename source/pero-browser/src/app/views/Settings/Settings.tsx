import { ChangeEvent, FormEvent, useEffect, useMemo, useState } from 'react';
import { IconBug, IconPlus, IconTrash } from '@tabler/icons-react';
import { IssuePresenter } from '@core/i18n/IssuePresenter';
import { EngineClient } from '@core/services/EngineClient';
import { StorageKeys } from '@shared/constants';
import { DiagnosticCategory, RuleDescriptor } from '@shared/contracts';
import './Settings.css';

export function Settings() {
  const [isDebugEnabled, setIsDebugEnabled] = useState(false);
  const [rules, setRules] = useState<ReadonlyArray<RuleDescriptor>>([]);
  const [disabledRules, setDisabledRules] = useState<Set<string>>(new Set());
  const [userWords, setUserWords] = useState<ReadonlyArray<string>>([]);
  const [newWord, setNewWord] = useState('');

  useEffect(() => {
    let cancelled = false;

    async function loadSettings() {
      const [storage, catalog] = await Promise.all([
        chrome.storage.local.get([
          StorageKeys.DebugMode,
          StorageKeys.DisabledRules,
          StorageKeys.UserLexicon
        ]),
        EngineClient.getCatalog()
      ]);

      if (cancelled) return;

      setIsDebugEnabled(Boolean(storage[StorageKeys.DebugMode]));

      const rawDisabled = storage[StorageKeys.DisabledRules];
      if (Array.isArray(rawDisabled)) {
        setDisabledRules(new Set(rawDisabled.filter((id): id is string => typeof id === 'string')));
      }

      const rawWords = storage[StorageKeys.UserLexicon];
      if (Array.isArray(rawWords)) {
        setUserWords(rawWords.filter((w): w is string => typeof w === 'string' && w.trim().length > 0));
      }

      if (catalog.isSuccess && catalog.languages.length > 0) {
        setRules(catalog.languages[0].rules);
      }
    }

    loadSettings();
    return () => {
      cancelled = true;
    };
  }, []);

  const groupedRules = useMemo(() => {
    const groups = new Map<DiagnosticCategory, RuleDescriptor[]>();
    for (const rule of rules) {
      const list = groups.get(rule.category) ?? [];
      list.push(rule);
      groups.set(rule.category, list);
    }
    return Array.from(groups.entries());
  }, [rules]);

  const handleDebugToggle = (e: ChangeEvent<HTMLInputElement>) => {
    const isChecked = e.target.checked;
    setIsDebugEnabled(isChecked);
    chrome.storage.local.set({ [StorageKeys.DebugMode]: isChecked });
  };

  const handleRuleToggle = (ruleId: string, enabled: boolean) => {
    const next = new Set(disabledRules);
    if (enabled) {
      next.delete(ruleId);
    } else {
      next.add(ruleId);
    }
    setDisabledRules(next);
    chrome.storage.local.set({ [StorageKeys.DisabledRules]: Array.from(next) });
  };

  const handleAddWord = async (e: FormEvent) => {
    e.preventDefault();
    const trimmed = newWord.trim();
    if (!trimmed) return;

    const alreadyExists = userWords.some(
      w => w.localeCompare(trimmed, 'uk', { sensitivity: 'accent' }) === 0
    );
    if (alreadyExists) {
      setNewWord('');
      return;
    }

    const updated = [...userWords, trimmed];
    setUserWords(updated);
    setNewWord('');

    await chrome.storage.local.set({ [StorageKeys.UserLexicon]: updated });
    await EngineClient.updateUserLexicon(updated, 'ReplaceAll');
  };

  const handleRemoveWord = async (wordToRemove: string) => {
    const updated = userWords.filter(w => w !== wordToRemove);
    setUserWords(updated);

    await chrome.storage.local.set({ [StorageKeys.UserLexicon]: updated });
    await EngineClient.updateUserLexicon(updated, 'ReplaceAll');
  };

  return (
    <div className="settings-view">
      <section className="settings-group">
        <h2 className="settings-group__title">Розробка та Діагностика</h2>

        <article className="settings-card">
          <div className="settings-card__icon">
            <IconBug size={24} />
          </div>
          <div className="settings-card__info">
            <label htmlFor="debugToggle" className="settings-card__name">Режим розробника (Debug Engine)</label>
            <span className="settings-card__desc">
              Виводить сирі запити, відповіді та телеметрію .NET рушія у консоль Offscreen документа.
            </span>
          </div>
          <label className="settings-toggle">
            <input
              type="checkbox"
              id="debugToggle"
              className="settings-toggle__input"
              checked={isDebugEnabled}
              onChange={handleDebugToggle}
            />
            <span className="settings-toggle__slider"></span>
          </label>
        </article>
      </section>

      <section className="settings-group">
        <h2 className="settings-group__title">Власний словник винятків ({userWords.length})</h2>

        <article className="settings-card settings-card--column">
          <form className="lexicon-form" onSubmit={handleAddWord}>
            <input
              type="text"
              className="lexicon-form__input"
              value={newWord}
              onChange={e => setNewWord(e.target.value)}
              placeholder="Додати слово чи термін (наприклад: Петренко, Docker, ґаджети)..."
            />
            <button type="submit" className="lexicon-form__btn">
              <IconPlus size={16} />
              <span>Додати</span>
            </button>
          </form>

          {userWords.length === 0 ? (
            <span className="settings-card__desc">
              Список порожній. Додавайте слова тут або безпосередньо з підказки у текстовому полі.
            </span>
          ) : (
            <div className="lexicon-words">
              {userWords.map(word => (
                <span className="lexicon-word-pill" key={word}>
                  <span>{word}</span>
                  <button
                    type="button"
                    className="lexicon-word-pill__remove"
                    onClick={() => handleRemoveWord(word)}
                    title="Видалити зі словника"
                  >
                    <IconTrash size={14} />
                  </button>
                </span>
              ))}
            </div>
          )}
        </article>
      </section>

      <section className="settings-group">
        <h2 className="settings-group__title">Правила перевірки ({rules.length})</h2>

        {rules.length === 0 && (
          <span className="settings-card__desc">Завантаження каталогу правил з рушія...</span>
        )}

        {groupedRules.map(([category, categoryRules]) => (
          <div className="rule-category" key={category}>
            <h3 className="rule-category__header">
              {IssuePresenter.getCategoryLabel(category)} ({categoryRules.length})
            </h3>
            {categoryRules.map(rule => {
              const locale = IssuePresenter.getRuleMetadata(rule.id);
              const isEnabled = !disabledRules.has(rule.id);

              return (
                <div className="rule-row" key={rule.id}>
                  <div className="settings-card__info">
                    <label htmlFor={`rule-${rule.id}`} className="settings-card__name">
                      {locale?.title ?? rule.id}
                    </label>
                    <span className="settings-card__desc">{locale?.description ?? rule.id}</span>
                    <span className="rule-row__id">
                      {rule.id} · {IssuePresenter.getSeverityLabel(rule.defaultSeverity)} · P{rule.arbitrationPriority}
                    </span>
                  </div>
                  <label className="settings-toggle">
                    <input
                      type="checkbox"
                      id={`rule-${rule.id}`}
                      className="settings-toggle__input"
                      checked={isEnabled}
                      onChange={e => handleRuleToggle(rule.id, e.target.checked)}
                    />
                    <span className="settings-toggle__slider"></span>
                  </label>
                </div>
              );
            })}
          </div>
        ))}
      </section>
    </div>
  );
}
