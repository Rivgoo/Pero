import { useEffect, useState, type FormEvent } from 'react';
import { IconBook2, IconPlus, IconSearch, IconTrash } from '@tabler/icons-react';
import { MorphologyPresenter } from '@core/i18n/MorphologyPresenter';
import { EngineClient } from '@core/services/EngineClient';
import type { LookupWordResponse } from '@shared/contracts/engine.contracts';
import {
  Badge,
  Button,
  EmptyState,
  Input,
  SectionCard,
  Text,
  useToastStore
} from '@shared/ui';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';
import { ParadigmMatrix } from '@app/features/explore-morphology/ui/ParadigmMatrix';
import styles from './MorphologyPage.module.css';

interface MorphologyPageProps {
  readonly initialQuery?: string;
  readonly onQueryChange?: (q: string) => void;
}

const EXAMPLE_WORDS = ['книга', 'читати', 'найшвидший', 'двадцять', "м'яч", 'український'];

export function MorphologyPage({ initialQuery, onQueryChange }: MorphologyPageProps) {
  const [query, setQuery] = useState(initialQuery || 'книга');
  const [result, setResult] = useState<LookupWordResponse | null>(null);
  const [isSearching, setIsSearching] = useState(false);

  const addUserWord = usePreferencesStore((s) => s.addUserWord);
  const removeUserWord = usePreferencesStore((s) => s.removeUserWord);
  const addToast = useToastStore((s) => s.addToast);

  const performLookup = async (wordToLookup: string) => {
    const trimmed = wordToLookup.trim();
    if (!trimmed) return;
    setQuery(trimmed);
    onQueryChange?.(trimmed);
    setIsSearching(true);
    try {
      const response = await EngineClient.lookupWord(trimmed, true);
      setResult(response);
    } finally {
      setIsSearching(false);
    }
  };

  useEffect(() => {
    void performLookup(initialQuery || 'книга');
  }, []);

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();
    void performLookup(query);
  };

  const handleToggleUserLexicon = async (word: string, currentlyInLexicon: boolean) => {
    if (currentlyInLexicon) {
      await removeUserWord(word);
      addToast({ variant: 'info', message: `Слово «${word}» видалено з власного словника.` });
    } else {
      await addUserWord(word);
      addToast({ variant: 'success', message: `Слово «${word}» додано до власного словника.` });
    }
    await performLookup(word);
  };

  return (
    <div className={styles.page}>
      <form className={styles.searchForm} onSubmit={handleSubmit}>
        <Input
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Введіть слово українською (наприклад: книзі, читати, найшвидший)…"
          aria-label="Слово для морфологічного аналізу"
          leftSlot={<IconSearch size={18} />}
        />
        <Button type="submit" variant="primary" isLoading={isSearching}>
          Аналізувати
        </Button>
      </form>

      <div className={styles.examplesRow}>
        <Text as="span" variant="micro">
          Приклади:
        </Text>
        {EXAMPLE_WORDS.map((word) => (
          <Button
            key={word}
            variant="outline"
            size="sm"
            onClick={() => {
              void performLookup(word);
            }}
          >
            {word}
          </Button>
        ))}
      </div>

      {result && !result.isSuccess && (
        <EmptyState
          icon={<IconBook2 size={28} />}
          title={`Слово «${result.queryWord}» не знайдено у словнику`}
          description={result.error?.description ?? 'Словник FST не містить цієї словоформи.'}
          action={
            <Button
              variant="primary"
              size="sm"
              leftSlot={<IconPlus size={15} />}
              onClick={() => {
                void handleToggleUserLexicon(result.queryWord, false);
              }}
            >
              Додати «{result.queryWord}» до власного словника
            </Button>
          }
        />
      )}

      {result?.isSuccess && (
        <>
          <SectionCard
            title={`Морфологічний розбір «${result.queryWord}»`}
            badge={
              <div style={{ display: 'flex', gap: 'var(--space-2)' }}>
                <Badge variant="accent">{result.entries.length} інтерпрет.</Badge>
                {result.isKnownInUserLexicon && <Badge variant="success">У власному словнику</Badge>}
              </div>
            }
            headerActions={
              <Button
                variant={result.isKnownInUserLexicon ? 'outline' : 'secondary'}
                size="sm"
                leftSlot={
                  result.isKnownInUserLexicon ? <IconTrash size={14} /> : <IconPlus size={14} />
                }
                onClick={() => {
                  void handleToggleUserLexicon(result.queryWord, result.isKnownInUserLexicon);
                }}
              >
                {result.isKnownInUserLexicon ? 'Видалити зі словника' : 'Додати до словника'}
              </Button>
            }
          >
            {result.entries.length === 0 ? (
              <Text variant="body-sm">
                Слово наявне лише у власному списку винятків (без морфологічних тегів FST).
              </Text>
            ) : (
              <div className={styles.tableWrap}>
                <table className={styles.table}>
                  <thead>
                    <tr>
                      <th>Лема</th>
                      <th>Частина мови</th>
                      <th>Відмінок / Час</th>
                      <th>Рід / Вид</th>
                      <th>Число / Особа</th>
                      <th>Повна характеристика</th>
                    </tr>
                  </thead>
                  <tbody>
                    {result.entries.map((entry, idx) => {
                      const loc = MorphologyPresenter.localizeEntry(entry);
                      return (
                        <tr key={`${entry.lemma}-${idx}`}>
                          <td>
                            <button
                              type="button"
                              className={styles.lemmaLink}
                              onClick={() => {
                                void performLookup(entry.lemma);
                              }}
                            >
                              {entry.lemma}
                            </button>
                          </td>
                          <td>
                            <Badge variant="secondary">{loc.partOfSpeech}</Badge>
                          </td>
                          <td>{loc.caseLabel ?? loc.tenseLabel ?? '—'}</td>
                          <td>{loc.genderLabel ?? loc.aspectLabel ?? '—'}</td>
                          <td>{loc.numberLabel ?? loc.personLabel ?? '—'}</td>
                          <td>{loc.localizedSummary}</td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}
          </SectionCard>

          {result.paradigms.map((paradigm) => (
            <ParadigmMatrix
              key={paradigm.lemma}
              paradigm={paradigm}
              queriedForm={result.normalizedWord}
            />
          ))}
        </>
      )}
    </div>
  );
}
