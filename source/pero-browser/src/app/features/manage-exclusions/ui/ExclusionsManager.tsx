import { useState, type FormEvent } from 'react';
import {
  IconEyeOff,
  IconPlus,
  IconRotateClockwise,
  IconShieldCheck,
  IconTrash,
  IconWorldOff
} from '@tabler/icons-react';
import type { SiteRuleScope } from '@shared/contracts/storage.contracts';
import {
  Badge,
  Button,
  EmptyState,
  IconButton,
  Input,
  SectionCard,
  SegmentedControl,
  Switch,
  Text,
  useToastStore
} from '@shared/ui';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';
import styles from './ExclusionsManager.module.css';

export function ExclusionsManager() {
  const exclusions = usePreferencesStore((s) => s.exclusions);
  const toggleSiteDisabled = usePreferencesStore((s) => s.toggleSiteDisabled);
  const removeMutedField = usePreferencesStore((s) => s.removeMutedField);
  const clearMutedFields = usePreferencesStore((s) => s.clearMutedFields);
  const updateExclusions = usePreferencesStore((s) => s.updateExclusions);
  const addToast = useToastStore((s) => s.addToast);

  const [siteInput, setSiteInput] = useState('');
  const [scope, setScope] = useState<SiteRuleScope>('host');

  const handleAddSite = async (event: FormEvent) => {
    event.preventDefault();
    const trimmed = siteInput.trim();
    if (!trimmed) return;

    await toggleSiteDisabled(trimmed, true, scope);
    setSiteInput('');
    addToast({ variant: 'success', message: `Перевірку призупинено для ${trimmed}.` });
  };

  return (
    <div className={styles.stack}>
      <SectionCard
        title="Вимкнені сайти"
        description="Pero не активуватиметься на зазначених хостах або піддоменах."
        icon={<IconWorldOff size={18} />}
        iconTone="warning"
        badge={<Badge variant="default">{exclusions.disabledSites.length}</Badge>}
      >
        <form
          className={styles.addRow}
          onSubmit={(e) => {
            void handleAddSite(e);
          }}
        >
          <Input
            value={siteInput}
            onChange={(e) => setSiteInput(e.target.value)}
            placeholder="Наприклад: github.com або docs.google.com…"
            aria-label="Домен або хост для виключення"
          />
          <SegmentedControl<SiteRuleScope>
            size="sm"
            ariaLabel="Область виключення сайту"
            value={scope}
            onChange={setScope}
            options={[
              { value: 'host', label: 'Точний хост' },
              { value: 'domain', label: 'З піддоменами' }
            ]}
          />
          <Button type="submit" variant="primary" leftSlot={<IconPlus size={15} />}>
            Додати
          </Button>
        </form>

        {exclusions.disabledSites.length === 0 ? (
          <EmptyState
            icon={<IconWorldOff size={24} />}
            title="Немає вимкнених сайтів"
            description="Ви можете призупинити перевірку на будь-якому сайті прямо з Popup або кутової кнопки у полі введення."
          />
        ) : (
          <div className={styles.list}>
            {exclusions.disabledSites.map((rule) => (
              <div className={styles.listRow} key={rule.id}>
                <div className={styles.rowLeft}>
                  <Text as="span" variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
                    {rule.scope === 'domain' ? `*.${rule.pattern}` : rule.pattern}
                  </Text>
                  <Badge variant="default">
                    {rule.scope === 'domain' ? 'Домен + піддомени' : 'Точний хост'}
                  </Badge>
                </div>
                <IconButton
                  icon={<IconTrash size={15} />}
                  aria-label={`Увімкнути перевірку на ${rule.pattern}`}
                  variant="ghost"
                  size="sm"
                  onClick={() => {
                    void toggleSiteDisabled(rule.pattern, false, rule.scope).then(() => {
                      addToast({ variant: 'info', message: `Перевірку відновлено для ${rule.pattern}.` });
                    });
                  }}
                />
              </div>
            ))}
          </div>
        )}
      </SectionCard>

      <SectionCard
        title="Запам’ятовані вимкнені поля"
        description="Окремі поля введення, для яких ви зберегли вимкнення перевірки."
        icon={<IconEyeOff size={18} />}
        iconTone="default"
        badge={<Badge variant="default">{exclusions.mutedFields.length}</Badge>}
        headerActions={
          exclusions.mutedFields.length > 0 ? (
            <Button
              variant="outline"
              size="sm"
              leftSlot={<IconRotateClockwise size={14} />}
              onClick={() => {
                void clearMutedFields().then(() => {
                  addToast({ variant: 'success', message: 'Усі вимкнені поля відновлено.' });
                });
              }}
            >
              Відновити всі
            </Button>
          ) : undefined
        }
      >
        {exclusions.mutedFields.length === 0 ? (
          <Text variant="micro">Немає збережених вимкнених полів.</Text>
        ) : (
          <div className={styles.list}>
            {exclusions.mutedFields.map((field) => (
              <div className={styles.listRow} key={`${field.hostname}::${field.fingerprint}`}>
                <div className={styles.rowLeft}>
                  <Badge variant="secondary">{field.hostname}</Badge>
                  <Text as="span" variant="body-sm" color="primary" truncate>
                    {field.label}
                  </Text>
                </div>
                <IconButton
                  icon={<IconTrash size={15} />}
                  aria-label={`Відновити поле ${field.label}`}
                  variant="ghost"
                  size="sm"
                  onClick={() => {
                    void removeMutedField(field.hostname, field.fingerprint);
                  }}
                />
              </div>
            ))}
          </div>
        )}
      </SectionCard>

      <SectionCard
        title="Автоматичне виключення чутливих полів"
        description="Поля паролів, email, телефонів, OTP, карток та редакторів коду завжди ігноруються автоматично."
        icon={<IconShieldCheck size={18} />}
        iconTone="success"
      >
        <div className={styles.switchRow}>
          <div>
            <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
              Ігнорувати поля пошуку (type="search")
            </Text>
            <Text variant="micro">Не підкреслювати короткі пошукові запити та фільтри</Text>
          </div>
          <Switch
            checked={exclusions.autoExclude.ignoreSearchInputs}
            onCheckedChange={(checked) => {
              void updateExclusions({
                autoExclude: { ...exclusions.autoExclude, ignoreSearchInputs: checked }
              });
            }}
            aria-label="Ігнорувати поля пошуку"
          />
        </div>

        <div className={styles.switchRow}>
          <div>
            <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
              Поважати атрибут spellcheck="false"
            </Text>
            <Text variant="micro">Пропускати технічні поля, де сайт явно вимкнув перевірку орфографії</Text>
          </div>
          <Switch
            checked={exclusions.autoExclude.respectSpellcheckFalse}
            onCheckedChange={(checked) => {
              void updateExclusions({
                autoExclude: { ...exclusions.autoExclude, respectSpellcheckFalse: checked }
              });
            }}
            aria-label="Поважати атрибут spellcheck=false"
          />
        </div>

        <div className={styles.switchRow}>
          <div>
            <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
              Перевіряти форматовані редактори (contenteditable)
            </Text>
            <Text variant="micro">Підтримка Gmail, Notion, Telegram Web та сучасних CMS без зміни DOM</Text>
          </div>
          <Switch
            checked={exclusions.autoExclude.enableContentEditable}
            onCheckedChange={(checked) => {
              void updateExclusions({
                autoExclude: { ...exclusions.autoExclude, enableContentEditable: checked }
              });
            }}
            aria-label="Перевіряти форматовані редактори"
          />
        </div>
      </SectionCard>
    </div>
  );
}
