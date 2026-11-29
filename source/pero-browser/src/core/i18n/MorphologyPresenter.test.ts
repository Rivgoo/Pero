import { describe, expect, it } from 'vitest';
import type { ParadigmDto } from '../../shared/contracts/engine.contracts';
import { MorphologyPresenter } from './MorphologyPresenter';

describe('MorphologyPresenter', () => {
  it('localizes Ukrainian morphological entries and features accurately', () => {
    const localized = MorphologyPresenter.localizeEntry({
      lemma: 'книга',
      summary: 'Noun | Dative | Feminine | Singular | Inanimate',
      partOfSpeech: 'Noun',
      case: 'Dative',
      gender: 'Feminine',
      number: 'Singular',
      animacy: 'Inanimate',
      features: ['Orthography19', 'Rare']
    });

    expect(localized.partOfSpeech).toBe('Іменник');
    expect(localized.caseLabel).toBe('Давальний');
    expect(localized.caseShort).toBe('Д. в.');
    expect(localized.genderLabel).toBe('Жіночий');
    expect(localized.numberLabel).toBe('Однина');
    expect(localized.animacyLabel).toBe('Неістота');
    expect(localized.featureLabels).toEqual(['Правопис 2019', 'Рідковживане']);
    expect(localized.localizedSummary).toContain('Іменник · Давальний · Жіночий · Однина');
  });

  it('builds a structured Case x Number matrix for nouns and gender groups for adjectives', () => {
    const nounParadigm: ParadigmDto = {
      lemma: 'книга',
      forms: [
        { form: 'книга', summary: 'Noun | Nominative | Feminine | Singular', partOfSpeech: 'Noun', case: 'Nominative', gender: 'Feminine', number: 'Singular' },
        { form: 'книги', summary: 'Noun | Nominative | Plural', partOfSpeech: 'Noun', case: 'Nominative', number: 'Plural' },
        { form: 'книзі', summary: 'Noun | Dative | Feminine | Singular', partOfSpeech: 'Noun', case: 'Dative', gender: 'Feminine', number: 'Singular' }
      ]
    };

    const nounVm = MorphologyPresenter.buildParadigmViewModel(nounParadigm);
    expect(nounVm.kind).toBe('nominal');
    if (nounVm.kind === 'nominal') {
      expect(nounVm.rows).toHaveLength(2);
      expect(nounVm.rows[0]?.caseLabel).toBe('Називний');
      expect(nounVm.rows[0]?.singular).toEqual(['книга']);
      expect(nounVm.rows[0]?.plural).toEqual(['книги']);
    }

    const adjParadigm: ParadigmDto = {
      lemma: 'новий',
      forms: [
        { form: 'новий', summary: '', partOfSpeech: 'Adjective', case: 'Nominative', gender: 'Masculine', number: 'Singular' },
        { form: 'нова', summary: '', partOfSpeech: 'Adjective', case: 'Nominative', gender: 'Feminine', number: 'Singular' },
        { form: 'нове', summary: '', partOfSpeech: 'Adjective', case: 'Nominative', gender: 'Neuter', number: 'Singular' },
        { form: 'нові', summary: '', partOfSpeech: 'Adjective', case: 'Nominative', number: 'Plural' }
      ]
    };

    const adjVm = MorphologyPresenter.buildParadigmViewModel(adjParadigm);
    expect(adjVm.kind).toBe('nominal');
    if (adjVm.kind === 'nominal') {
      expect(adjVm.genderGroups).toHaveLength(3);
    }
  });

  it('builds a structured verbal paradigm grouping infinitive, present, and past tenses', () => {
    const verbParadigm: ParadigmDto = {
      lemma: 'читати',
      forms: [
        { form: 'читати', summary: 'Verb', partOfSpeech: 'Verb' },
        { form: 'читаю', summary: 'Verb | Present | First | Singular', partOfSpeech: 'Verb', tense: 'Present', person: 'First', number: 'Singular' },
        { form: 'читаємо', summary: 'Verb | Present | First | Plural', partOfSpeech: 'Verb', tense: 'Present', person: 'First', number: 'Plural' },
        { form: 'читав', summary: 'Verb | Past | Masculine | Singular', partOfSpeech: 'Verb', tense: 'Past', gender: 'Masculine', number: 'Singular' },
        { form: 'читали', summary: 'Verb | Past | Plural', partOfSpeech: 'Verb', tense: 'Past', number: 'Plural' }
      ]
    };

    const verbVm = MorphologyPresenter.buildParadigmViewModel(verbParadigm);
    expect(verbVm.kind).toBe('verbal');
    if (verbVm.kind === 'verbal') {
      expect(verbVm.infinitives).toEqual(['читати']);
      expect(verbVm.presentRows[0]?.singular).toEqual(['читаю']);
      expect(verbVm.presentRows[0]?.plural).toEqual(['читаємо']);
      expect(verbVm.pastByGender.masculine).toEqual(['читав']);
      expect(verbVm.pastByGender.plural).toEqual(['читали']);
    }
  });
});
