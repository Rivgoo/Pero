export interface InspectorPreset {
  readonly id: string;
  readonly label: string;
  readonly description: string;
  readonly text: string;
}

export const INSPECTOR_PRESETS: ReadonlyArray<InspectorPreset> = [
  {
    id: 'spelling-morph',
    label: 'Орфографія та узгодження',
    description: 'Контекстний N-грамний та морфологічний скоринг',
    text: 'У цьому роцi ми прочитали цiкаву кнгу про сучасну iнженерію та првитний дизайн.'
  },
  {
    id: 'artifacts',
    label: 'Розкладка, омогліфи й OCR',
    description: 'PreSpelling-артефакти, що перехоплюють спани до спелчекера',
    text: 'Ghbdtn, це сл0во з омогліфом cвіт та п р и к л а д розрідження.'
  },
  {
    id: 'punctuation-dashes',
    label: 'Пунктуація, тире та лапки',
    description: 'Пробіли, дефіси замість тире, непарні дужки та повтори',
    text: 'Привіт ,це речення - приклад  з (незакритою дужкою та слово слово!!'
  },
  {
    id: 'numbers-units',
    label: 'Числа, діапазони та римські',
    description: 'Одиниці виміру, нарощення числівників, діапазони та кириличні римські',
    text: 'У ХХІ столітті 5-ого травня температура становила 10-20°C або 15 - 25градусів та 100%.'
  },
  {
    id: 'protected-entities',
    label: 'Захищені сутності (URL/Код)',
    description: 'PreTokenization ізолює URL, email, SQL та JSON від хибних спрацювань',
    text: 'Перевірте https://example.com/doc.pdf або напишіть на dev@pero.ua; SELECT * FROM users WHERE id = 1; {"status": "ok"}.'
  },
  {
    id: 'sourcemap-stress',
    label: 'SourceMap (ZWSP / NBSP / NFD)',
    description: 'Перевірка проєкції нормалізованих координат назад у сирий UTF-16',
    text: 'Це\u200B првит\u00ADне\u00A0речення ,  яке\uFEFF містить й\u0306 та  зайві   пробіли.'
  }
];
