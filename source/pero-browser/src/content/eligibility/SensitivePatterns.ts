export const BLOCKED_INPUT_TYPES = new Set<string>([
  'password',
  'email',
  'url',
  'tel',
  'number',
  'date',
  'datetime-local',
  'month',
  'week',
  'time',
  'color',
  'file',
  'hidden',
  'range',
  'checkbox',
  'radio',
  'submit',
  'button',
  'reset',
  'image'
]);

export const BLOCKED_AUTOCOMPLETE_TOKENS = new Set<string>([
  'username',
  'new-password',
  'current-password',
  'one-time-code',
  'email',
  'impp',
  'url',
  'photo',
  'webauthn',
  'tel',
  'tel-country-code',
  'tel-national',
  'tel-area-code',
  'tel-local',
  'tel-local-prefix',
  'tel-local-suffix',
  'tel-extension',
  'cc-name',
  'cc-given-name',
  'cc-additional-name',
  'cc-family-name',
  'cc-number',
  'cc-exp',
  'cc-exp-month',
  'cc-exp-year',
  'cc-csc',
  'cc-type',
  'transaction-currency',
  'transaction-amount',
  'postal-code',
  'bday',
  'bday-day',
  'bday-month',
  'bday-year',
  'sex'
]);

export const BLOCKED_INPUTMODES = new Set<string>([
  'email',
  'tel',
  'url',
  'numeric',
  'decimal',
  'none'
]);

export const CODE_EDITOR_ANCESTOR_SELECTOR = [
  '.monaco-editor',
  '.CodeMirror',
  '.cm-editor',
  '.ace_editor',
  '.xterm',
  '.prism-editor',
  '.ql-syntax',
  'pre',
  'code',
  '[data-language]'
].join(', ');

export const SPECIALIZED_WIDGET_SELECTOR = [
  '[role="combobox"]',
  '[role="spinbutton"]',
  '[role="listbox"]',
  '[aria-autocomplete="list"]',
  '[aria-haspopup="listbox"]',
  '[aria-haspopup="grid"]'
].join(', ');

export const CREDENTIAL_TOKENS = new Set<string>([
  'password',
  'passwd',
  'pwd',
  'pass',
  'passcode',
  'passphrase',
  'secret',
  'otp',
  'totp',
  '2fa',
  'mfa',
  'pin',
  'pincode',
  'captcha',
  'token',
  'apikey',
  'ssh',
  'pgp',
  'username',
  'userid',
  'login',
  'signin',
  'пароль',
  'пароля',
  'паролю',
  'паролем',
  'логін',
  'логіна',
  'логіну',
  'пін',
  'капча',
  'капчі',
  'капчу',
  'токен',
  'токена',
  'секрет',
  'секретний'
]);

export const CONTACT_AND_IDENTIFIER_TOKENS = new Set<string>([
  'email',
  'mail',
  'phone',
  'telephone',
  'tel',
  'mobile',
  'cellphone',
  'fax',
  'url',
  'uri',
  'website',
  'homepage',
  'domain',
  'hostname',
  'ip',
  'ipv4',
  'ipv6',
  'mac',
  'port',
  'slug',
  'handle',
  'nickname',
  'iban',
  'swift',
  'bic',
  'cardnumber',
  'ccnum',
  'cvv',
  'cvc',
  'csc',
  'expiry',
  'zip',
  'zipcode',
  'postal',
  'postcode',
  'coupon',
  'promo',
  'promocode',
  'voucher',
  'tracking',
  'serial',
  'license',
  'uuid',
  'guid',
  'edrpou',
  'inn',
  'tin',
  'пошта',
  'пошти',
  'пошту',
  'поштою',
  'емейл',
  'емейлу',
  'імейл',
  'імейлу',
  'телефон',
  'телефону',
  'телефоном',
  'телефонний',
  'мобільний',
  'мобільного',
  'посилання',
  'сайт',
  'сайту',
  'домен',
  'домену',
  'картка',
  'картки',
  'картку',
  'індекс',
  'індексу',
  'промокод',
  'промокоду',
  'купон',
  'купона',
  'єдрпоу',
  'іпн'
]);

export const TECHNICAL_AND_QUERY_TOKENS = new Set<string>([
  'regex',
  'regexp',
  'sql',
  'query',
  'xpath',
  'json',
  'yaml',
  'toml',
  'xml',
  'css',
  'selector',
  'cron',
  'branch',
  'commit',
  'hash',
  'checksum',
  'sha',
  'filter',
  'search',
  'lookup',
  'пошук',
  'пошуку',
  'фільтр',
  'фільтру'
]);

const CREDENTIAL_STEM_REGEX = /^(?:парол|пінкод|капч|токен)/u;
const CONTACT_STEM_REGEX = /^(?:телефон|промокод|емейл|імейл|єдрпоу)/u;

export function isCredentialToken(token: string): boolean {
  return CREDENTIAL_TOKENS.has(token) || CREDENTIAL_STEM_REGEX.test(token);
}

export function isContactOrIdentifierToken(token: string): boolean {
  return CONTACT_AND_IDENTIFIER_TOKENS.has(token) || CONTACT_STEM_REGEX.test(token);
}

export const MONOSPACE_FONT_REGEX =
  /\b(monospace|consolas|monaco|menlo|fira\s*code|jetbrains\s*mono|source\s*code\s*pro|courier|sf\s*mono|cascadia|ubuntu\s*mono|roboto\s*mono)\b/i;

/**
 * Splits camelCase, PascalCase, snake_case, kebab-case, and spaced metadata strings
 * into lowercase word tokens so e.g. "title" never matches "tel" and "mailBody" splits to ["mail", "body"].
 */
export function tokenizeMetadata(raw: string): string[] {
  if (!raw) return [];
  const expanded = raw
    .replace(/([a-zа-яіїєґ0-9])([A-ZА-ЯІЇЄҐ])/g, '$1 $2')
    .replace(/([A-ZА-ЯІЇЄҐ]+)([A-ZА-ЯІЇЄҐ][a-zа-яіїєґ])/g, '$1 $2')
    .toLowerCase();

  const matches = expanded.match(/[a-zа-яіїєґ0-9]+/gu);
  return matches ?? [];
}
