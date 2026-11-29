import { useEffect, useState } from 'react';
import { IconArrowRight, IconCheck, IconWand } from '@tabler/icons-react';
import { IssuePresenter } from '@core/i18n/IssuePresenter';
import { EngineClient } from '@core/services/EngineClient';
import type { PresentedDiagnostic, PresentedFix } from '@shared/contracts/engine.contracts';
import { useDebounce } from '@shared/lib/hooks/useDebounce';
import { applyEditsToText } from '@shared/lib/text/editApplier';
import { Badge, Button, SectionCard, Text } from '@shared/ui';
import { CategoryBadge } from '@app/entities/diagnostic/ui/DiagnosticBadge';
import { useInspectorStore } from '@app/features/inspect-pipeline/model/inspectorStore';
import styles from './QuickPlayground.module.css';

interface QuickPlaygroundProps {
  readonly onOpenInInspector: () => void;
}

const DEFAULT_PLAYGROUND_TEXT = 'Привіт , це швдка перевірка українського тексту - усе працює.';

export function QuickPlayground({ onOpenInInspector }: QuickPlaygroundProps) {
  const [text, setText] = useState(DEFAULT_PLAYGROUND_TEXT);
  const [diagnostics, setDiagnostics] = useState<ReadonlyArray<PresentedDiagnostic>>([]);
  const [latencyMs, setLatencyMs] = useState<number | null>(null);
  const [isChecking, setIsChecking] = useState(false);

  const setInspectorText = useInspectorStore((s) => s.setInputText);
  const runInspection = useInspectorStore((s) => s.runInspection);

  const debouncedText = useDebounce(text, 300);

  useEffect(() => {
    let cancelled = false;
    if (!debouncedText.trim()) {
      setDiagnostics([]);
      setLatencyMs(null);
      return;
    }

    setIsChecking(true);
    void EngineClient.analyzeText(debouncedText).then((res) => {
      if (cancelled) return;
      setIsChecking(false);
      if (res.isSuccess) {
        setDiagnostics(res.diagnostics.map(IssuePresenter.hydrate));
        setLatencyMs(res.processingTimeMs ?? null);
      }
    });

    return () => {
      cancelled = true;
    };
  }, [debouncedText]);

  const handleApplyFix = (fix: PresentedFix) => {
    const outcome = applyEditsToText(text, fix.edits);
    if (outcome.ok) {
      setText(outcome.text);
    }
  };

  const handleTransferToInspector = () => {
    setInspectorText(text);
    void runInspection(text);
    onOpenInInspector();
  };

  return (
    <SectionCard
      title="Швидка перевірка тексту"
      description="Перевірте речення локально у WASM-рушії та перегляньте запропоновані виправлення."
      icon={<IconWand size={18} />}
      badge={
        latencyMs !== null ? (
          <Badge variant="default">{latencyMs.toFixed(2)} ms</Badge>
        ) : undefined
      }
    >
      <textarea
        className={styles.textarea}
        value={text}
        onChange={(e) => setText(e.target.value)}
        placeholder="Введіть український текст для перевірки…"
        aria-label="Поле швидкої перевірки тексту"
      />

      {diagnostics.length > 0 ? (
        <div className={styles.resultsList}>
          {diagnostics.slice(0, 6).map((diag, idx) => (
            <div className={styles.issueRow} key={`${diag.ruleId}-${diag.span.start}-${idx}`}>
              <div className={styles.issueLeft}>
                <CategoryBadge category={diag.category} />
                <span className={styles.issueSnippet}>
                  {diag.originalText || '␣'}
                </span>
                <Text as="span" variant="body-sm">
                  {diag.title}
                </Text>
              </div>
              <div className={styles.fixRow}>
                {diag.hydratedFixes.slice(0, 3).map((fix, fIdx) => (
                  <Button
                    key={fIdx}
                    variant={fix.tone === 'destructive' ? 'destructive' : fIdx === 0 ? 'primary' : 'outline'}
                    size="sm"
                    onClick={() => handleApplyFix(fix)}
                  >
                    {fix.label}
                  </Button>
                ))}
              </div>
            </div>
          ))}
        </div>
      ) : (
        !isChecking &&
        text.trim().length > 0 && (
          <Badge variant="success" icon={<IconCheck size={13} />}>
            Помилок не знайдено
          </Badge>
        )
      )}

      <div className={styles.footerBar}>
        <Text as="span" variant="micro" tabularNums>
          {isChecking
            ? 'Перевірка…'
            : `Зауважень: ${diagnostics.length} · Символів: ${text.length}`}
        </Text>
        <Button
          variant="secondary"
          size="sm"
          rightSlot={<IconArrowRight size={14} />}
          onClick={handleTransferToInspector}
        >
          Відкрити в Інспекторі
        </Button>
      </div>
    </SectionCard>
  );
}
