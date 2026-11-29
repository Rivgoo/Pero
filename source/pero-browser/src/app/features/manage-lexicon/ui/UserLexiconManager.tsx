import { useDeferredValue, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import {
  IconBook2,
  IconDownload,
  IconPlus,
  IconTrash,
  IconUpload,
  IconX
} from '@tabler/icons-react';
import {
  Button,
  ConfirmDialog,
  EmptyState,
  Input,
  SearchInput,
  useToastStore
} from '@shared/ui';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';
import styles from './UserLexiconManager.module.css';

export function UserLexiconManager() {
  const words = usePreferencesStore((s) => s.userLexicon.words);
  const addUserWord = usePreferencesStore((s) => s.addUserWord);
  const removeUserWord = usePreferencesStore((s) => s.removeUserWord);
  const replaceUserWords = usePreferencesStore((s) => s.replaceUserWords);
  const addToast = useToastStore((s) => s.addToast);

  const [newWord, setNewWord] = useState('');
  const [filter, setFilter] = useState('');
  const [confirmClearOpen, setConfirmClearOpen] = useState(false);
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const deferredFilter = useDeferredValue(filter.trim().toLowerCase());
  const visibleWords = deferredFilter
    ? words.filter((w) => w.toLowerCase().includes(deferredFilter))
    : words;

  const handleAdd = async (event: FormEvent) => {
    event.preventDefault();
    const trimmed = newWord.trim();
    if (!trimmed) return;

    const added = await addUserWord(trimmed);
    setNewWord('');
    addToast({
      variant: added ? 'success' : 'info',
      message: added
        ? `Слово «${trimmed}» додано до словника.`
        : `Слово «${trimmed}» уже є у словнику.`
    });
  };

  const handleExport = () => {
    const blob = new Blob([words.join('\n') + '\n'], { type: 'text/plain;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = 'pero-user-lexicon.txt';
    link.click();
    URL.revokeObjectURL(url);
  };

  const handleImportFile = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    if (!file) return;
    event.target.value = '';

    try {
      const text = await file.text();
      let imported: string[] = [];

      if (file.name.toLowerCase().endsWith('.json')) {
        const parsed: unknown = JSON.parse(text);
        if (Array.isArray(parsed)) {
          imported = parsed.filter((x): x is string => typeof x === 'string');
        }
      } else {
        imported = text.split(/[\r\n,;]+/).map((s) => s.trim()).filter(Boolean);
      }

      await replaceUserWords([...words, ...imported]);
      addToast({
        variant: 'success',
        message: `Імпортовано слів: ${imported.length}.`
      });
    } catch {
      addToast({
        variant: 'error',
        message: 'Не вдалося прочитати файл. Підтримуються .txt та .json.'
      });
    }
  };

  return (
    <div className={styles.stack}>
      <form className={styles.addForm} onSubmit={(e) => { void handleAdd(e); }}>
        <Input
          value={newWord}
          onChange={(e) => setNewWord(e.target.value)}
          placeholder="Наприклад: Петренко, Docker, ґаджети…"
          aria-label="Додати нове слово до власного словника"
        />
        <Button type="submit" variant="primary" leftSlot={<IconPlus size={16} />}>
          Додати
        </Button>
      </form>

      <div className={styles.toolbar}>
        <div style={{ flex: 1, minWidth: '200px' }}>
          <SearchInput
            value={filter}
            onChangeValue={setFilter}
            placeholder="Фільтрувати власний словник…"
          />
        </div>

        <input
          ref={fileInputRef}
          type="file"
          accept=".txt,.json"
          className={styles.hiddenInput}
          onChange={(e) => {
            void handleImportFile(e);
          }}
        />

        <Button
          variant="outline"
          size="sm"
          leftSlot={<IconUpload size={15} />}
          onClick={() => fileInputRef.current?.click()}
        >
          Імпорт
        </Button>

        <Button
          variant="outline"
          size="sm"
          leftSlot={<IconDownload size={15} />}
          disabled={words.length === 0}
          onClick={handleExport}
        >
          Експорт
        </Button>

        <Button
          variant="destructive"
          size="sm"
          leftSlot={<IconTrash size={15} />}
          disabled={words.length === 0}
          onClick={() => setConfirmClearOpen(true)}
        >
          Очистити
        </Button>
      </div>

      {visibleWords.length === 0 ? (
        <EmptyState
          icon={<IconBook2 size={28} />}
          title={words.length === 0 ? 'Власний словник порожній' : 'Збігів не знайдено'}
          description={
            words.length === 0
              ? 'Додавайте власні терміни, імена чи абревіатури тут або з підказки у текстовому полі.'
              : 'Спробуйте інший запит пошуку.'
          }
        />
      ) : (
        <div className={styles.wordsGrid}>
          {visibleWords.map((word) => (
            <span className={styles.wordPill} key={word}>
              <span>{word}</span>
              <button
                type="button"
                className={styles.removeBtn}
                aria-label={`Видалити «${word}»`}
                onClick={() => {
                  void removeUserWord(word).then(() => {
                    addToast({ variant: 'info', message: `Слово «${word}» видалено.` });
                  });
                }}
              >
                <IconX size={13} aria-hidden="true" />
              </button>
            </span>
          ))}
        </div>
      )}

      <ConfirmDialog
        open={confirmClearOpen}
        onOpenChange={setConfirmClearOpen}
        tone="danger"
        title="Очистити власний словник?"
        description={`Усі збережені слова (${words.length}) буде видалено без можливості відновлення.`}
        confirmLabel="Очистити словник"
        onConfirm={async () => {
          await replaceUserWords([]);
          addToast({ variant: 'success', message: 'Власний словник очищено.' });
        }}
      />
    </div>
  );
}
