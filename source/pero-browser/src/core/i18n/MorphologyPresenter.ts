import type {
  MorphologicalEntryDto,
  ParadigmDto,
  ParadigmFormDto
} from '../../shared/contracts/engine.contracts';
import ukLocale from './locales/uk.json';

type DictionaryMap = Readonly<Record<string, string>>;

export interface LocalizedMorphologyEntry {
  readonly lemma: string;
  readonly partOfSpeech: string;
  readonly rawPartOfSpeech?: string;
  readonly caseLabel?: string;
  readonly caseShort?: string;
  readonly genderLabel?: string;
  readonly numberLabel?: string;
  readonly animacyLabel?: string;
  readonly aspectLabel?: string;
  readonly tenseLabel?: string;
  readonly personLabel?: string;
  readonly featureLabels: ReadonlyArray<string>;
  readonly localizedSummary: string;
  readonly rawSummary: string;
}

export interface NominalParadigmRow {
  readonly caseKey: string;
  readonly caseLabel: string;
  readonly caseShort: string;
  readonly singular: ReadonlyArray<string>;
  readonly plural: ReadonlyArray<string>;
}

export interface VerbalPersonRow {
  readonly personKey: string;
  readonly personLabel: string;
  readonly singular: ReadonlyArray<string>;
  readonly plural: ReadonlyArray<string>;
}

export interface VerbalParadigmView {
  readonly kind: 'verbal';
  readonly lemma: string;
  readonly infinitives: ReadonlyArray<string>;
  readonly presentRows: ReadonlyArray<VerbalPersonRow>;
  readonly futureRows: ReadonlyArray<VerbalPersonRow>;
  readonly pastByGender: {
    readonly masculine: ReadonlyArray<string>;
    readonly feminine: ReadonlyArray<string>;
    readonly neuter: ReadonlyArray<string>;
    readonly plural: ReadonlyArray<string>;
  };
  readonly otherForms: ReadonlyArray<ParadigmFormDto>;
}

export interface NominalParadigmView {
  readonly kind: 'nominal';
  readonly lemma: string;
  readonly rows: ReadonlyArray<NominalParadigmRow>;
  readonly genderGroups?: ReadonlyArray<{
    readonly genderKey: string;
    readonly genderLabel: string;
    readonly rows: ReadonlyArray<NominalParadigmRow>;
  }>;
}

export interface FlatParadigmView {
  readonly kind: 'flat';
  readonly lemma: string;
  readonly forms: ReadonlyArray<{
    readonly form: string;
    readonly localizedSummary: string;
    readonly featureLabels: ReadonlyArray<string>;
  }>;
}

export type ParadigmViewModel = NominalParadigmView | VerbalParadigmView | FlatParadigmView;

const CASE_ORDER = [
  'Nominative',
  'Genitive',
  'Dative',
  'Accusative',
  'Instrumental',
  'Locative',
  'Vocative'
] as const;

const PERSON_ORDER = ['First', 'Second', 'Third'] as const;
const GENDER_ORDER = ['Masculine', 'Feminine', 'Neuter'] as const;

const morphLocale = ukLocale.morphology;
const inspectorLocale = ukLocale.inspector;

function mapValue(dict: DictionaryMap, key: string | undefined): string | undefined {
  if (!key) return undefined;
  return dict[key] ?? key;
}

function dedupeStrings(values: ReadonlyArray<string>): ReadonlyArray<string> {
  const seen = new Set<string>();
  const output: string[] = [];
  for (const val of values) {
    if (!seen.has(val)) {
      seen.add(val);
      output.push(val);
    }
  }
  return output;
}

export class MorphologyPresenter {
  static getPartOfSpeechLabel(pos?: string): string {
    return mapValue(morphLocale.partOfSpeech as DictionaryMap, pos) ?? '—';
  }

  static getCaseLabel(grammarCase?: string): string | undefined {
    return mapValue(morphLocale.case as DictionaryMap, grammarCase);
  }

  static getCaseShortLabel(grammarCase?: string): string | undefined {
    return mapValue(morphLocale.caseShort as DictionaryMap, grammarCase);
  }

  static getGenderLabel(gender?: string): string | undefined {
    return mapValue(morphLocale.gender as DictionaryMap, gender);
  }

  static getNumberLabel(grammarNumber?: string): string | undefined {
    return mapValue(morphLocale.number as DictionaryMap, grammarNumber);
  }

  static getAnimacyLabel(animacy?: string): string | undefined {
    return mapValue(morphLocale.animacy as DictionaryMap, animacy);
  }

  static getAspectLabel(aspect?: string): string | undefined {
    return mapValue(morphLocale.aspect as DictionaryMap, aspect);
  }

  static getTenseLabel(tense?: string): string | undefined {
    return mapValue(morphLocale.tense as DictionaryMap, tense);
  }

  static getPersonLabel(person?: string): string | undefined {
    return mapValue(morphLocale.person as DictionaryMap, person);
  }

  static getFeatureLabel(feature: string): string {
    return (morphLocale.features as DictionaryMap)[feature] ?? feature;
  }

  static getTokenKindLabel(kind: string): string {
    return (inspectorLocale.tokenKind as DictionaryMap)[kind] ?? kind;
  }

  static getEntityKindLabel(entityKind: string): string {
    return (inspectorLocale.entityKind as DictionaryMap)[entityKind] ?? entityKind;
  }

  static getTokenTraitLabel(trait: string): string {
    return (inspectorLocale.tokenTraits as DictionaryMap)[trait] ?? trait;
  }

  static localizeEntry(entry: MorphologicalEntryDto): LocalizedMorphologyEntry {
    const partOfSpeech = MorphologyPresenter.getPartOfSpeechLabel(entry.partOfSpeech);
    const caseLabel = MorphologyPresenter.getCaseLabel(entry.case);
    const caseShort = MorphologyPresenter.getCaseShortLabel(entry.case);
    const genderLabel = MorphologyPresenter.getGenderLabel(entry.gender);
    const numberLabel = MorphologyPresenter.getNumberLabel(entry.number);
    const animacyLabel = MorphologyPresenter.getAnimacyLabel(entry.animacy);
    const aspectLabel = MorphologyPresenter.getAspectLabel(entry.aspect);
    const tenseLabel = MorphologyPresenter.getTenseLabel(entry.tense);
    const personLabel = MorphologyPresenter.getPersonLabel(entry.person);
    const featureLabels = (entry.features ?? []).map(MorphologyPresenter.getFeatureLabel);

    const summaryParts = [
      partOfSpeech,
      caseLabel,
      genderLabel,
      numberLabel,
      animacyLabel,
      aspectLabel,
      tenseLabel,
      personLabel
    ].filter((part): part is string => Boolean(part && part !== '—'));

    const localizedSummary =
      featureLabels.length > 0
        ? `${summaryParts.join(' · ')} [${featureLabels.join(', ')}]`
        : summaryParts.join(' · ');

    return {
      lemma: entry.lemma,
      partOfSpeech,
      rawPartOfSpeech: entry.partOfSpeech,
      caseLabel,
      caseShort,
      genderLabel,
      numberLabel,
      animacyLabel,
      aspectLabel,
      tenseLabel,
      personLabel,
      featureLabels,
      localizedSummary: localizedSummary || entry.summary,
      rawSummary: entry.summary
    };
  }

  static localizeFormSummary(form: ParadigmFormDto): {
    readonly localizedSummary: string;
    readonly featureLabels: ReadonlyArray<string>;
  } {
    const localized = MorphologyPresenter.localizeEntry({
      lemma: form.form,
      summary: form.summary,
      partOfSpeech: form.partOfSpeech,
      case: form.case,
      gender: form.gender,
      number: form.number,
      animacy: form.animacy,
      aspect: form.aspect,
      tense: form.tense,
      person: form.person,
      features: form.features
    });

    return {
      localizedSummary: localized.localizedSummary,
      featureLabels: localized.featureLabels
    };
  }

  static buildParadigmViewModel(paradigm: ParadigmDto): ParadigmViewModel {
    const forms = paradigm.forms;
    if (forms.length === 0) {
      return { kind: 'flat', lemma: paradigm.lemma, forms: [] };
    }

    const dominantPos = forms[0]?.partOfSpeech;

    if (dominantPos === 'Verb') {
      return MorphologyPresenter.buildVerbalParadigm(paradigm);
    }

    const hasCaseForms = forms.some(
      (f) => f.case !== undefined && (CASE_ORDER as ReadonlyArray<string>).includes(f.case)
    );

    if (hasCaseForms) {
      return MorphologyPresenter.buildNominalParadigm(paradigm);
    }

    return {
      kind: 'flat',
      lemma: paradigm.lemma,
      forms: forms.map((f) => ({
        form: f.form,
        ...MorphologyPresenter.localizeFormSummary(f)
      }))
    };
  }

  private static buildNominalParadigm(paradigm: ParadigmDto): NominalParadigmView {
    const forms = paradigm.forms;
    const distinctGenders = new Set(
      forms.map((f) => f.gender).filter((g): g is string => Boolean(g && g !== 'None'))
    );

    const buildRows = (subset: ReadonlyArray<ParadigmFormDto>): NominalParadigmRow[] => {
      const rows: NominalParadigmRow[] = [];
      for (const caseKey of CASE_ORDER) {
        const matching = subset.filter((f) => f.case === caseKey);
        if (matching.length === 0) continue;

        const singular = dedupeStrings(
          matching.filter((f) => f.number !== 'Plural').map((f) => f.form)
        );
        const plural = dedupeStrings(
          matching.filter((f) => f.number === 'Plural').map((f) => f.form)
        );

        rows.push({
          caseKey,
          caseLabel: MorphologyPresenter.getCaseLabel(caseKey) ?? caseKey,
          caseShort: MorphologyPresenter.getCaseShortLabel(caseKey) ?? caseKey,
          singular,
          plural
        });
      }
      return rows;
    };

    const rows = buildRows(forms);

    if (distinctGenders.size > 1) {
      const genderGroups: Array<{
        readonly genderKey: string;
        readonly genderLabel: string;
        readonly rows: ReadonlyArray<NominalParadigmRow>;
      }> = [];

      for (const genderKey of GENDER_ORDER) {
        const genderSubset = forms.filter((f) => f.gender === genderKey || f.number === 'Plural');
        if (genderSubset.length === 0) continue;
        genderGroups.push({
          genderKey,
          genderLabel: MorphologyPresenter.getGenderLabel(genderKey) ?? genderKey,
          rows: buildRows(genderSubset)
        });
      }

      return {
        kind: 'nominal',
        lemma: paradigm.lemma,
        rows,
        genderGroups
      };
    }

    return {
      kind: 'nominal',
      lemma: paradigm.lemma,
      rows
    };
  }

  private static buildVerbalParadigm(paradigm: ParadigmDto): VerbalParadigmView {
    const infinitives: string[] = [];
    const pastMasc: string[] = [];
    const pastFem: string[] = [];
    const pastNeut: string[] = [];
    const pastPlur: string[] = [];
    const otherForms: ParadigmFormDto[] = [];

    const buildTenseRows = (tense: 'Present' | 'Future'): VerbalPersonRow[] => {
      const rows: VerbalPersonRow[] = [];
      for (const personKey of PERSON_ORDER) {
        const matching = paradigm.forms.filter((f) => f.tense === tense && f.person === personKey);
        if (matching.length === 0) continue;
        rows.push({
          personKey,
          personLabel: MorphologyPresenter.getPersonLabel(personKey) ?? personKey,
          singular: dedupeStrings(matching.filter((f) => f.number !== 'Plural').map((f) => f.form)),
          plural: dedupeStrings(matching.filter((f) => f.number === 'Plural').map((f) => f.form))
        });
      }
      return rows;
    };

    for (const form of paradigm.forms) {
      if (!form.tense && !form.person && !form.gender && !form.number) {
        infinitives.push(form.form);
      } else if (form.tense === 'Past') {
        if (form.number === 'Plural') {
          pastPlur.push(form.form);
        } else if (form.gender === 'Masculine') {
          pastMasc.push(form.form);
        } else if (form.gender === 'Feminine') {
          pastFem.push(form.form);
        } else if (form.gender === 'Neuter') {
          pastNeut.push(form.form);
        } else {
          otherForms.push(form);
        }
      } else if (form.tense !== 'Present' && form.tense !== 'Future') {
        otherForms.push(form);
      }
    }

    return {
      kind: 'verbal',
      lemma: paradigm.lemma,
      infinitives: dedupeStrings(infinitives),
      presentRows: buildTenseRows('Present'),
      futureRows: buildTenseRows('Future'),
      pastByGender: {
        masculine: dedupeStrings(pastMasc),
        feminine: dedupeStrings(pastFem),
        neuter: dedupeStrings(pastNeut),
        plural: dedupeStrings(pastPlur)
      },
      otherForms
    };
  }
}
