import { useDeferredValue, useMemo, useState } from 'react';
import { MorphologyPresenter } from '@core/i18n/MorphologyPresenter';
import type { ParadigmDto } from '@shared/contracts/engine.contracts';
import { Badge, ClickToCopy, SearchInput, SectionCard, SegmentedControl, Text } from '@shared/ui';
import styles from './ParadigmMatrix.module.css';

interface ParadigmMatrixProps {
  readonly paradigm: ParadigmDto;
  readonly queriedForm: string;
}

type ViewMode = 'matrix' | 'table';

export function ParadigmMatrix({ paradigm, queriedForm }: ParadigmMatrixProps) {
  const viewModel = useMemo(
    () => MorphologyPresenter.buildParadigmViewModel(paradigm),
    [paradigm]
  );

  const [mode, setMode] = useState<ViewMode>(viewModel.kind === 'flat' ? 'table' : 'matrix');
  const [selectedGender, setSelectedGender] = useState<string>(
    viewModel.kind === 'nominal' && viewModel.genderGroups?.[0]
      ? viewModel.genderGroups[0].genderKey
      : ''
  );
  const [formFilter, setFormFilter] = useState('');
  const deferredFilter = useDeferredValue(formFilter.trim().toLowerCase());

  const normalizedQuery = queriedForm.trim().toLowerCase();

  const renderFormList = (forms: ReadonlyArray<string>) => {
    if (forms.length === 0) return <Text as="span" variant="micro">—</Text>;
    return (
      <div className={styles.formChips}>
        {forms.map((form) => {
          const isMatch = form.toLowerCase() === normalizedQuery;
          return (
            <span key={form} className={isMatch ? styles.activeForm : undefined}>
              <ClickToCopy value={form} displayValue={isMatch ? `${form} ★` : form} />
            </span>
          );
        })}
      </div>
    );
  };

  const filteredFlatForms = useMemo(() => {
    return paradigm.forms
      .map((f) => ({ form: f.form, ...MorphologyPresenter.localizeFormSummary(f) }))
      .filter(
        (item) =>
          deferredFilter.length === 0 ||
          item.form.toLowerCase().includes(deferredFilter) ||
          item.localizedSummary.toLowerCase().includes(deferredFilter)
      );
  }, [paradigm.forms, deferredFilter]);

  return (
    <SectionCard
      title={`Парадигма леми «${paradigm.lemma}»`}
      badge={<Badge variant="secondary">{paradigm.forms.length} форм</Badge>}
      headerActions={
        viewModel.kind !== 'flat' ? (
          <SegmentedControl<ViewMode>
            size="sm"
            fullWidth={false}
            ariaLabel="Режим відображення парадигми"
            value={mode}
            onChange={setMode}
            options={[
              { value: 'matrix', label: 'Матриця' },
              { value: 'table', label: 'Усі форми' }
            ]}
          />
        ) : undefined
      }
    >
      {mode === 'matrix' && viewModel.kind === 'nominal' && (
        <div className={styles.stack}>
          {viewModel.genderGroups && viewModel.genderGroups.length > 1 && (
            <SegmentedControl<string>
              size="sm"
              fullWidth={false}
              ariaLabel="Рід прикметника"
              value={selectedGender || viewModel.genderGroups[0]?.genderKey || ''}
              onChange={setSelectedGender}
              options={viewModel.genderGroups.map((g) => ({
                value: g.genderKey,
                label: g.genderLabel
              }))}
            />
          )}

          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th>Відмінок</th>
                  <th>Однина</th>
                  <th>Множина</th>
                </tr>
              </thead>
              <tbody>
                {(
                  viewModel.genderGroups?.find((g) => g.genderKey === selectedGender)?.rows ??
                  viewModel.rows
                ).map((row) => (
                  <tr key={row.caseKey}>
                    <td>
                      <strong>{row.caseLabel}</strong>{' '}
                      <Text as="span" variant="micro">
                        ({row.caseShort})
                      </Text>
                    </td>
                    <td>{renderFormList(row.singular)}</td>
                    <td>{renderFormList(row.plural)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {mode === 'matrix' && viewModel.kind === 'verbal' && (
        <div className={styles.stack}>
          {viewModel.infinitives.length > 0 && (
            <div style={{ display: 'flex', alignItems: 'center', gap: 'var(--space-2)' }}>
              <Text as="span" variant="eyebrow">
                Інфінітив:
              </Text>
              {renderFormList(viewModel.infinitives)}
            </div>
          )}

          {viewModel.presentRows.length > 0 && (
            <div className={styles.tableWrap}>
              <Text variant="eyebrow" style={{ marginBottom: '6px' }}>
                Теперішній час
              </Text>
              <table className={styles.table}>
                <thead>
                  <tr>
                    <th>Особа</th>
                    <th>Однина</th>
                    <th>Множина</th>
                  </tr>
                </thead>
                <tbody>
                  {viewModel.presentRows.map((row) => (
                    <tr key={row.personKey}>
                      <td><strong>{row.personLabel}</strong></td>
                      <td>{renderFormList(row.singular)}</td>
                      <td>{renderFormList(row.plural)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {viewModel.futureRows.length > 0 && (
            <div className={styles.tableWrap}>
              <Text variant="eyebrow" style={{ marginBottom: '6px' }}>
                Майбутній час
              </Text>
              <table className={styles.table}>
                <thead>
                  <tr>
                    <th>Особа</th>
                    <th>Однина</th>
                    <th>Множина</th>
                  </tr>
                </thead>
                <tbody>
                  {viewModel.futureRows.map((row) => (
                    <tr key={row.personKey}>
                      <td><strong>{row.personLabel}</strong></td>
                      <td>{renderFormList(row.singular)}</td>
                      <td>{renderFormList(row.plural)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {(viewModel.pastByGender.masculine.length > 0 ||
            viewModel.pastByGender.feminine.length > 0 ||
            viewModel.pastByGender.plural.length > 0) && (
            <div className={styles.stack}>
              <Text variant="eyebrow">Минулий час</Text>
              <div className={styles.pastGrid}>
                <div className={styles.pastCard}>
                  <Text variant="micro">Чоловічий рід</Text>
                  {renderFormList(viewModel.pastByGender.masculine)}
                </div>
                <div className={styles.pastCard}>
                  <Text variant="micro">Жіночий рід</Text>
                  {renderFormList(viewModel.pastByGender.feminine)}
                </div>
                <div className={styles.pastCard}>
                  <Text variant="micro">Середній рід</Text>
                  {renderFormList(viewModel.pastByGender.neuter)}
                </div>
                <div className={styles.pastCard}>
                  <Text variant="micro">Множина</Text>
                  {renderFormList(viewModel.pastByGender.plural)}
                </div>
              </div>
            </div>
          )}
        </div>
      )}

      {(mode === 'table' || viewModel.kind === 'flat') && (
        <div className={styles.stack}>
          <SearchInput
            value={formFilter}
            onChangeValue={setFormFilter}
            placeholder="Фільтрувати словоформи або граматичні ознаки…"
          />
          <div className={styles.tableWrap}>
            <table className={styles.table}>
              <thead>
                <tr>
                  <th>Словоформа</th>
                  <th>Граматичні ознаки</th>
                </tr>
              </thead>
              <tbody>
                {filteredFlatForms.map((item, idx) => {
                  const isMatch = item.form.toLowerCase() === normalizedQuery;
                  return (
                    <tr key={`${item.form}-${idx}`}>
                      <td>
                        <span className={isMatch ? styles.activeForm : undefined}>
                          <ClickToCopy
                            value={item.form}
                            displayValue={isMatch ? `${item.form} ★` : item.form}
                          />
                        </span>
                      </td>
                      <td>{item.localizedSummary}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </SectionCard>
  );
}
