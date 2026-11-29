import { useCallback, useEffect, useState } from 'react';
import {
  IconBooks,
  IconBug,
  IconDatabase,
  IconRefresh,
  IconScale,
  IconSettings
} from '@tabler/icons-react';
import { EngineClient } from '@core/services/EngineClient';
import { StorageKeys } from '@shared/constants';
import { CatalogResponse, LanguageMetadata } from '@shared/contracts';
import './Dashboard.css';

interface DashboardProps {
  readonly onNavigate: (view: string) => void;
}

export function Dashboard({ onNavigate }: DashboardProps) {
  const [catalog, setCatalog] = useState<CatalogResponse | null>(null);
  const [disabledRuleCount, setDisabledRuleCount] = useState(0);
  const [userLexiconCount, setUserLexiconCount] = useState(0);
  const [isLoading, setIsLoading] = useState(true);

  const loadSnapshot = useCallback(async () => {
    setIsLoading(true);
    try {
      const [catalogRes, storage] = await Promise.all([
        EngineClient.getCatalog(),
        chrome.storage.local.get([StorageKeys.DisabledRules, StorageKeys.UserLexicon])
      ]);

      setCatalog(catalogRes);

      const rawDisabled = storage[StorageKeys.DisabledRules];
      setDisabledRuleCount(Array.isArray(rawDisabled) ? rawDisabled.length : 0);

      const rawUserWords = storage[StorageKeys.UserLexicon];
      setUserLexiconCount(Array.isArray(rawUserWords) ? rawUserWords.length : 0);
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    loadSnapshot();
  }, [loadSnapshot]);

  const ukMeta: LanguageMetadata | undefined = catalog?.languages[0];
  const totalRules = ukMeta?.rules.length ?? 0;
  const activeRules = Math.max(0, totalRules - disabledRuleCount);
  const totalNgrams = (ukMeta?.bigramCount ?? 0) + (ukMeta?.trigramCount ?? 0);

  return (
    <div className="dashboard">
      <header className="dashboard__hero">
        <div className="dashboard__hero-row">
          <h2>Вітаємо у Pero 🪶</h2>
          <button className="dashboard__refresh-btn" onClick={loadSnapshot} disabled={isLoading}>
            <IconRefresh size={16} />
            <span>{isLoading ? 'Оновлення...' : 'Оновити метрики'}</span>
          </button>
        </div>
        <p>
          Локальний високошвидкісний рушій перевірки українського тексту
          {catalog?.isSuccess ? ` (Pero Engine v${catalog.engineVersion})` : ''}.
        </p>
      </header>

      {catalog && !catalog.isSuccess && (
        <div className="dashboard__error-banner">
          Не вдалося завантажити каталог рушія: {catalog.error?.description ?? 'WASM worker недоступний.'}
        </div>
      )}

      <section className="dashboard__grid">
        <article className="stat-card">
          <header className="stat-card__header">
            <IconBooks size={24} />
            <h3 className="stat-card__title">Словникова база</h3>
          </header>
          <p className="stat-card__value">
            {ukMeta ? ukMeta.entryCount.toLocaleString('uk-UA') : '—'}
          </p>
          <p className="stat-card__desc">
            {ukMeta
              ? `${ukMeta.lemmaCount.toLocaleString('uk-UA')} лем · Формат v${ukMeta.formatVersion} · Власних винятків: ${userLexiconCount}`
              : 'Завантаження даних словника...'}
          </p>
        </article>

        <article className="stat-card">
          <header className="stat-card__header">
            <IconDatabase size={24} />
            <h3 className="stat-card__title">Модель N-грам</h3>
          </header>
          <p className="stat-card__value">
            {ukMeta ? totalNgrams.toLocaleString('uk-UA') : '—'}
          </p>
          <p className="stat-card__desc">
            {ukMeta
              ? `${ukMeta.bigramCount.toLocaleString('uk-UA')} біграм · ${ukMeta.trigramCount.toLocaleString('uk-UA')} триграм`
              : 'Завантаження контекстної моделі...'}
          </p>
        </article>

        <article className="stat-card">
          <header className="stat-card__header">
            <IconScale size={24} />
            <h3 className="stat-card__title">Активні правила</h3>
          </header>
          <p className="stat-card__value">
            {ukMeta ? `${activeRules}/${totalRules}` : '—'}
          </p>
          <p className="stat-card__desc">
            Орфографія, граматика, типографіка, пунктуація та артефакти.
          </p>
        </article>
      </section>

      <section className="dashboard__grid">
        <button className="action-card" onClick={() => onNavigate('debug')}>
          <div className="action-card__icon">
            <IconBug size={28} />
          </div>
          <h3 className="action-card__title">Debug Engine</h3>
          <p className="action-card__desc">
            Інспектуйте нормалізацію, SourceMap, токени, морфологію, арбітраж та скоринг орфографії.
          </p>
        </button>

        <button className="action-card" onClick={() => onNavigate('morphology')}>
          <div className="action-card__icon">
            <IconBooks size={28} />
          </div>
          <h3 className="action-card__title">Морфологія</h3>
          <p className="action-card__desc">
            Перевіряйте граматичні теги окремих слів та переглядайте повні парадигми відмінювання.
          </p>
        </button>

        <button className="action-card" onClick={() => onNavigate('settings')}>
          <div className="action-card__icon">
            <IconSettings size={28} />
          </div>
          <h3 className="action-card__title">Налаштування</h3>
          <p className="action-card__desc">
            Вмикайте/вимикайте окремі правила перевірки та керуйте власним словником винятків.
          </p>
        </button>
      </section>
    </div>
  );
}
