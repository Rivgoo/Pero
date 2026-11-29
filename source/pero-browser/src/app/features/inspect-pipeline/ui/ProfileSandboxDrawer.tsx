import { IssuePresenter } from '@core/i18n/IssuePresenter';
import type { DiagnosticCategory } from '@shared/contracts/engine.contracts';
import { Button, Drawer, Input, SliderField, Switch, Text } from '@shared/ui';
import { useInspectorStore } from '../model/inspectorStore';

interface ProfileSandboxDrawerProps {
  readonly open: boolean;
  readonly onOpenChange: (open: boolean) => void;
}

const ALL_CATEGORIES: ReadonlyArray<DiagnosticCategory> = [
  'Spelling',
  'Grammar',
  'Punctuation',
  'Typography',
  'Spacing',
  'Artifact',
  'Style'
];

export function ProfileSandboxDrawer({ open, onOpenChange }: ProfileSandboxDrawerProps) {
  const sandbox = useInspectorStore((s) => s.sandbox);
  const updateSandbox = useInspectorStore((s) => s.updateSandbox);
  const resetSandbox = useInspectorStore((s) => s.resetSandbox);
  const runInspection = useInspectorStore((s) => s.runInspection);

  const toggleCategory = (cat: DiagnosticCategory, enabled: boolean) => {
    const next = new Set(sandbox.disabledCategories);
    if (enabled) next.delete(cat);
    else next.add(cat);
    updateSandbox({ disabledCategories: Array.from(next), useCustomOverrides: true });
  };

  return (
    <Drawer.Root
      open={open}
      onOpenChange={onOpenChange}
      title="Пісочниця профілю"
      description="Тимчасові параметри AnalysisProfile лише для Інспектора (не змінюють глобальні налаштування)."
    >
      <Drawer.Body>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          <div>
            <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
              Активувати перевизначення
            </Text>
            <Text variant="micro">Інакше використовується глобальний профіль розширення</Text>
          </div>
          <Switch
            checked={sandbox.useCustomOverrides}
            onCheckedChange={(checked) => updateSandbox({ useCustomOverrides: checked })}
            aria-label="Активувати пісочницю профілю"
          />
        </div>

        <SliderField
          label="Максимум варіантів на помилку"
          min={1}
          max={10}
          step={1}
          value={sandbox.maxSuggestions}
          disabled={!sandbox.useCustomOverrides}
          onChange={(val) => updateSandbox({ maxSuggestions: val })}
        />

        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          <div>
            <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
              Глибокий нечіткий пошук (Deep Fuzzy)
            </Text>
            <Text variant="micro">Опція languageOptions.enableDeepFuzzy</Text>
          </div>
          <Switch
            checked={sandbox.enableDeepFuzzy}
            disabled={!sandbox.useCustomOverrides}
            onCheckedChange={(checked) => updateSandbox({ enableDeepFuzzy: checked })}
            aria-label="Глибокий нечіткий пошук"
          />
        </div>

        <Input
          label="Ігноровані слова сесії (через кому)"
          value={sandbox.sessionIgnoredWordsRaw}
          disabled={!sandbox.useCustomOverrides}
          onChange={(e) => updateSandbox({ sessionIgnoredWordsRaw: e.target.value })}
          placeholder="првит, Docker, Петренко…"
        />

        <div style={{ display: 'flex', flexDirection: 'column', gap: 'var(--space-2)' }}>
          <Text variant="eyebrow">Активні категорії у пісочниці</Text>
          {ALL_CATEGORIES.map((cat) => {
            const enabled = !sandbox.disabledCategories.includes(cat);
            return (
              <div
                key={cat}
                style={{
                  display: 'flex',
                  justifyContent: 'space-between',
                  alignItems: 'center',
                  padding: '6px 0'
                }}
              >
                <Text as="span" variant="body-sm" color="primary">
                  {IssuePresenter.getCategoryLabel(cat)}
                </Text>
                <Switch
                  size="sm"
                  checked={enabled}
                  disabled={!sandbox.useCustomOverrides}
                  onCheckedChange={(c) => toggleCategory(cat, c)}
                  aria-label={IssuePresenter.getCategoryLabel(cat)}
                />
              </div>
            );
          })}
        </div>
      </Drawer.Body>

      <Drawer.Footer>
        <Button
          variant="outline"
          size="sm"
          onClick={() => {
            resetSandbox();
            void runInspection();
          }}
        >
          Скинути
        </Button>
        <Button
          variant="primary"
          size="sm"
          onClick={() => {
            void runInspection();
            onOpenChange(false);
          }}
        >
          Застосувати й перевірити
        </Button>
      </Drawer.Footer>
    </Drawer.Root>
  );
}
