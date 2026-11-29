import { MorphologyPresenter } from '@core/i18n/MorphologyPresenter';
import type { ParagraphDto, TextFragment, TokenDto } from '@shared/contracts/engine.contracts';
import { Badge, Text } from '@shared/ui';
import styles from './InspectorTabs.module.css';

interface StructureTabProps {
  readonly fragments: ReadonlyArray<TextFragment>;
  readonly paragraphs: ReadonlyArray<ParagraphDto>;
  readonly selectedTokenDocIndex: number | null;
  readonly onSelectToken: (docIdx: number) => void;
}

export function StructureTab({
  fragments,
  paragraphs,
  selectedTokenDocIndex,
  onSelectToken
}: StructureTabProps) {
  let selectedToken: TokenDto | null = null;
  for (const p of paragraphs) {
    for (const s of p.sentences) {
      for (const t of s.tokens) {
        if (t.documentIndex === selectedTokenDocIndex) {
          selectedToken = t;
        }
      }
    }
  }

  return (
    <div className={styles.stack}>
      <div className={styles.card}>
        <Text variant="eyebrow">Pre-Tokenization Фрагменти ({fragments.length})</Text>
        <div className={styles.metaCluster}>
          {fragments.map((frag, idx) => (
            <Badge
              key={idx}
              variant={frag.kind === 'ProtectedEntity' ? 'secondary' : 'default'}
            >
              {frag.kind === 'ProtectedEntity'
                ? `${MorphologyPresenter.getEntityKindLabel(frag.entityKind)}: ${frag.text.slice(0, 32)}`
                : `Текст [${frag.span.start}..${frag.span.start + frag.span.length})`}
            </Badge>
          ))}
        </div>
      </div>

      {selectedToken && (
        <div className={styles.card} data-selected="true">
          <div className={styles.row}>
            <Text variant="body-sm" color="primary" style={{ fontWeight: 600 }}>
              Токен #{selectedToken.documentIndex}: «{selectedToken.text}»
            </Text>
            <span className={styles.mono}>
              Norm [{selectedToken.span.start}..{selectedToken.span.start + selectedToken.span.length}) ·{' '}
              {MorphologyPresenter.getTokenKindLabel(selectedToken.kind)}
            </span>
          </div>
          <div className={styles.metaCluster}>
            <Badge variant="default">norm: {selectedToken.normalizedText}</Badge>
            {selectedToken.entityKind !== 'None' && (
              <Badge variant="secondary">
                {MorphologyPresenter.getEntityKindLabel(selectedToken.entityKind)}
              </Badge>
            )}
            {selectedToken.traits.map((trait) => (
              <Badge key={trait} variant="accent">
                {MorphologyPresenter.getTokenTraitLabel(trait)}
              </Badge>
            ))}
          </div>
        </div>
      )}

      {paragraphs.map((paragraph) => (
        <div className={styles.card} key={paragraph.paragraphIndex}>
          <Text variant="eyebrow">
            Абзац #{paragraph.paragraphIndex + 1} · Речень: {paragraph.sentences.length}
          </Text>
          {paragraph.sentences.map((sentence) => (
            <div key={sentence.sentenceIndex} className={styles.stack}>
              <Text variant="micro" tabularNums>
                Речення #{sentence.sentenceIndex + 1} · Токенів: {sentence.tokens.length}
              </Text>
              <div className={styles.tokenGrid}>
                {sentence.tokens
                  .filter((t) => t.kind !== 'Whitespace')
                  .map((tok) => (
                    <button
                      key={tok.documentIndex}
                      type="button"
                      className={styles.tokenChip}
                      data-selected={selectedTokenDocIndex === tok.documentIndex || undefined}
                      onClick={() => onSelectToken(tok.documentIndex)}
                    >
                      <span className={styles.tokenIdx}>#{tok.documentIndex}</span>
                      <span>{tok.kind === 'NewLine' ? '↵' : tok.text}</span>
                    </button>
                  ))}
              </div>
            </div>
          ))}
        </div>
      ))}
    </div>
  );
}
