import { FormEvent, useState } from 'react';
import { IconSearch } from '@tabler/icons-react';
import { EngineClient } from '@core/services/EngineClient';
import { LookupWordResponse } from '@shared/contracts';
import './MorphologyView.css';

export function MorphologyView() {
  const [query, setQuery] = useState('книга');
  const [result, setResult] = useState<LookupWordResponse | null>(null);
  const [isSearching, setIsSearching] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!query.trim()) return;

    setIsSearching(true);
    try {
      const response = await EngineClient.lookupWord(query.trim(), true);
      setResult(response);
    } finally {
      setIsSearching(false);
    }
  };

  return (
    <div className="morphology-view">
      <form className="morph-search-bar" onSubmit={handleSubmit}>
        <input
          className="morph-search-bar__input"
          type="text"
          value={query}
          onChange={e => setQuery(e.target.value)}
          placeholder="Введіть слово українською (наприклад: книга, читаючи, найшвидший)..."
        />
        <button className="morph-search-bar__btn" type="submit" disabled={isSearching}>
          <IconSearch size={18} />
          <span>{isSearching ? 'Пошук...' : 'Аналізувати'}</span>
        </button>
      </form>

      {result && !result.isSuccess && (
        <section className="morph-card">
          <h3 className="morph-card__title">Результат пошуку</h3>
          <p className="morph-status">{result.error?.description ?? 'Слово не знайдено у словнику.'}</p>
        </section>
      )}

      {result?.isSuccess && (
        <>
          <section className="morph-card">
            <h3 className="morph-card__title">
              Розбір слова «{result.queryWord}» ({result.entries.length} варіант(ів))
              {result.isKnownInUserLexicon ? ' · Є у власному словнику' : ''}
            </h3>

            {result.entries.length === 0 ? (
              <p className="morph-status">Знайдено лише у списку користувацьких винятків (без морфологічних тегів).</p>
            ) : (
              <table className="morph-table">
                <thead>
                  <tr>
                    <th>Лема</th>
                    <th>Частина мови</th>
                    <th>Відмінок / Час</th>
                    <th>Рід / Вид</th>
                    <th>Число / Особа</th>
                    <th>Повний тег</th>
                  </tr>
                </thead>
                <tbody>
                  {result.entries.map((entry, idx) => (
                    <tr key={idx}>
                      <td><strong>{entry.lemma}</strong></td>
                      <td>{entry.partOfSpeech ?? '—'}</td>
                      <td>{entry.case ?? entry.tense ?? '—'}</td>
                      <td>{entry.gender ?? entry.aspect ?? '—'}</td>
                      <td>{entry.number ?? entry.person ?? '—'}</td>
                      <td><code>{entry.summary}</code></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </section>

          {result.paradigms.map(paradigm => (
            <section className="morph-card" key={paradigm.lemma}>
              <h3 className="morph-card__title">Парадигма для леми «{paradigm.lemma}» ({paradigm.forms.length} форм)</h3>
              <table className="morph-table">
                <thead>
                  <tr>
                    <th>Словоформа</th>
                    <th>Граматичні ознаки</th>
                  </tr>
                </thead>
                <tbody>
                  {paradigm.forms.map((form, idx) => (
                    <tr key={`${form.form}-${idx}`}>
                      <td><strong>{form.form}</strong></td>
                      <td><code>{form.summary}</code></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </section>
          ))}
        </>
      )}
    </div>
  );
}
