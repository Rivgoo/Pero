import { useEffect, useState } from 'react';
import { IconAdjustments, IconPlayerPlay } from '@tabler/icons-react';
import type { PresentedFix } from '@shared/contracts/engine.contracts';
import { applyEditsToText } from '@shared/lib/text/editApplier';
import { Badge, Button, Card, FilterPillsBar, Select, Text } from '@shared/ui';
import {
  useInspectorStore,
  type InspectorTabId
} from '@app/features/inspect-pipeline/model/inspectorStore';
import { INSPECTOR_PRESETS } from '@app/features/inspect-pipeline/model/samplePresets';
import { AnnotatedTextPane } from '@app/features/inspect-pipeline/ui/AnnotatedTextPane';
import { ArbitrationTab } from '@app/features/inspect-pipeline/ui/ArbitrationTab';
import { DiagnosticsTab } from '@app/features/inspect-pipeline/ui/DiagnosticsTab';
import { MorphologyTab } from '@app/features/inspect-pipeline/ui/MorphologyTab';
import { ProfileSandboxDrawer } from '@app/features/inspect-pipeline/ui/ProfileSandboxDrawer';
import { SourceMapTab } from '@app/features/inspect-pipeline/ui/SourceMapTab';
import { SpellEnergyTab } from '@app/features/inspect-pipeline/ui/SpellEnergyTab';
import { StructureTab } from '@app/features/inspect-pipeline/ui/StructureTab';
import { TelemetryTab } from '@app/features/inspect-pipeline/ui/TelemetryTab';
import styles from './PipelineInspectorPage.module.css';

export function PipelineInspectorPage() {
  const inputText = useInspectorStore((s) => s.inputText);
  const activeTab = useInspectorStore((s) => s.activeTab);
  const selectedDiagnosticIndex = useInspectorStore((s) => s.selectedDiagnosticIndex);
  const selectedTokenDocIndex = useInspectorStore((s) => s.selectedTokenDocIndex);
  const report = useInspectorStore((s) => s.report);
  const isRunning = useInspectorStore((s) => s.isRunning);
  const sandbox = useInspectorStore((s) => s.sandbox);

  const setInputText = useInspectorStore((s) => s.setInputText);
  const setActiveTab = useInspectorStore((s) => s.setActiveTab);
  const setSelectedDiagnosticIndex = useInspectorStore((s) => s.setSelectedDiagnosticIndex);
  const setSelectedTokenDocIndex = useInspectorStore((s) => s.setSelectedTokenDocIndex);
  const loadPreset = useInspectorStore((s) => s.loadPreset);
  const runInspection = useInspectorStore((s) => s.runInspection);

  const [selectedPreset, setSelectedPreset] = useState(INSPECTOR_PRESETS[0]?.id ?? '');
  const [sandboxOpen, setSandboxOpen] = useState(false);

  useEffect(() => {
    if (!report && inputText.trim().length > 0) {
      void runInspection();
    }
  }, []);

  const handleApplyFix = (fix: PresentedFix) => {
    const outcome = applyEditsToText(inputText, fix.edits);
    if (outcome.ok) {
      setInputText(outcome.text);
      void runInspection(outcome.text);
    }
  };

  const tabItems: Array<{ id: InspectorTabId; label: string; count?: number }> = [
    { id: 'diagnostics', label: 'Зауваження', count: report?.diagnostics.length ?? 0 },
    { id: 'arbitration', label: 'Арбітраж', count: report?.suppressedDiagnostics?.length ?? 0 },
    { id: 'sourcemap', label: 'SourceMap', count: report?.sourceMapAnchors?.length ?? 0 },
    { id: 'structure', label: 'Токени', count: report?.statistics?.tokenCount ?? 0 },
    { id: 'morphology', label: 'Морфологія', count: report?.tokenMorphology?.length ?? 0 },
    { id: 'energy', label: 'Скоринг (Energy)', count: report?.spellCheckTraces?.length ?? 0 },
    { id: 'telemetry', label: 'Телеметрія' }
  ];

  return (
    <div className={styles.page}>
      <div className={styles.toolbar}>
        <div className={styles.toolbarLeft}>
          <div className={styles.presetSelect}>
            <Select
              size="sm"
              ariaLabel="Приклад тексту для інспекції"
              value={selectedPreset}
              options={INSPECTOR_PRESETS.map((p) => ({ value: p.id, label: p.label }))}
              onChange={(presetId) => {
                setSelectedPreset(presetId);
                void loadPreset(presetId);
              }}
            />
          </div>

          <Button
            variant="primary"
            size="sm"
            isLoading={isRunning}
            leftSlot={<IconPlayerPlay size={15} />}
            onClick={() => {
              void runInspection();
            }}
          >
            Інспектувати
          </Button>
        </div>

        <div className={styles.toolbarLeft}>
          {sandbox.useCustomOverrides && <Badge variant="accent">Пісочниця активна</Badge>}
          {report?.processingTimeMs !== undefined && (
            <Badge variant="default">{report.processingTimeMs.toFixed(2)} ms</Badge>
          )}
          <Button
            variant="outline"
            size="sm"
            leftSlot={<IconAdjustments size={15} />}
            onClick={() => setSandboxOpen(true)}
          >
            Профіль пісочниці
          </Button>
        </div>
      </div>

      <div className={styles.splitGrid}>
        <Card className={styles.editorCol}>
          <Text variant="eyebrow">Вхідний текст (Raw UTF-16)</Text>
          <textarea
            className={styles.editorTextarea}
            value={inputText}
            onChange={(e) => setInputText(e.target.value)}
            placeholder="Введіть або вставте текст для глибокої інспекції конвеєра…"
            aria-label="Вхідний текст для інспекції"
          />

          <Text variant="eyebrow">Анотований перегляд (Raw координати)</Text>
          <AnnotatedTextPane
            rawText={inputText}
            diagnostics={report?.diagnostics ?? []}
            selectedIndex={selectedDiagnosticIndex}
            onSelectDiagnostic={(idx) => {
              setSelectedDiagnosticIndex(idx);
              setActiveTab('diagnostics');
            }}
          />

          {report?.statistics && (
            <div className={styles.statsStrip}>
              <Badge variant="default">Raw: {report.statistics.rawCharacterCount}</Badge>
              <Badge variant="default">Norm: {report.statistics.normalizedCharacterCount}</Badge>
              <Badge variant="default">Слів: {report.statistics.wordCount}</Badge>
              <Badge variant="default">Речень: {report.statistics.sentenceCount}</Badge>
              <Badge variant="default">Абзаців: {report.statistics.paragraphCount}</Badge>
              <Badge variant={report.sourceMapIsIdentity ? 'success' : 'warning'}>
                SourceMap: {report.sourceMapIsIdentity ? 'Identity' : 'Mapped'}
              </Badge>
            </div>
          )}
        </Card>

        <Card className={styles.resultsCol}>
          <FilterPillsBar
            items={tabItems}
            activeId={activeTab}
            onChange={setActiveTab}
            ariaLabel="Вкладки інспекції конвеєра"
          />

          {report && !report.isSuccess && (
            <Badge variant="error">
              Помилка інспекції: {report.error?.description ?? 'Невідома помилка'}
            </Badge>
          )}

          {report?.isSuccess && activeTab === 'diagnostics' && (
            <DiagnosticsTab
              diagnostics={report.diagnostics}
              selectedIndex={selectedDiagnosticIndex}
              onSelect={setSelectedDiagnosticIndex}
              onApplyFix={handleApplyFix}
            />
          )}

          {report?.isSuccess && activeTab === 'arbitration' && (
            <ArbitrationTab suppressed={report.suppressedDiagnostics ?? []} />
          )}

          {report?.isSuccess && activeTab === 'sourcemap' && (
            <SourceMapTab
              rawText={inputText}
              normalizedText={report.normalizedText ?? inputText}
              isIdentity={report.sourceMapIsIdentity}
              anchors={report.sourceMapAnchors ?? []}
            />
          )}

          {report?.isSuccess && activeTab === 'structure' && (
            <StructureTab
              fragments={report.fragments ?? []}
              paragraphs={report.paragraphs ?? []}
              selectedTokenDocIndex={selectedTokenDocIndex}
              onSelectToken={setSelectedTokenDocIndex}
            />
          )}

          {report?.isSuccess && activeTab === 'morphology' && (
            <MorphologyTab
              paragraphs={report.paragraphs ?? []}
              tokenMorphology={report.tokenMorphology ?? []}
            />
          )}

          {report?.isSuccess && activeTab === 'energy' && (
            <SpellEnergyTab traces={report.spellCheckTraces ?? []} />
          )}

          {report?.isSuccess && activeTab === 'telemetry' && (
            <TelemetryTab
              telemetry={report.telemetry}
              warnings={report.warnings}
              processingTimeMs={report.processingTimeMs}
            />
          )}
        </Card>
      </div>

      <ProfileSandboxDrawer open={sandboxOpen} onOpenChange={setSandboxOpen} />
    </div>
  );
}
