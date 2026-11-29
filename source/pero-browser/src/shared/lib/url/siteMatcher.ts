import type { DisabledSiteRule, SiteRuleScope } from '../../contracts/storage.contracts';

const SUPPORTED_PROTOCOLS = new Set(['http:', 'https:', 'file:']);

export function isSupportedPageUrl(rawUrl: string | undefined | null): boolean {
  if (!rawUrl) return false;
  try {
    const parsed = new URL(rawUrl);
    return SUPPORTED_PROTOCOLS.has(parsed.protocol);
  } catch {
    return false;
  }
}

export function extractHostname(rawUrl: string | undefined | null): string | null {
  if (!rawUrl) return null;
  try {
    const parsed = new URL(rawUrl);
    if (!SUPPORTED_PROTOCOLS.has(parsed.protocol)) {
      return null;
    }
    if (parsed.protocol === 'file:') {
      return 'local-file';
    }
    return normalizeHostPattern(parsed.hostname);
  } catch {
    return null;
  }
}

export function normalizeHostPattern(rawInput: string): string | null {
  let cleaned = rawInput.trim().toLowerCase();
  if (!cleaned) return null;

  cleaned = cleaned.replace(/^\*\./, '');

  if (cleaned.includes('://')) {
    try {
      cleaned = new URL(cleaned).hostname.toLowerCase();
    } catch {
      return null;
    }
  } else {
    const slashIdx = cleaned.indexOf('/');
    if (slashIdx >= 0) {
      cleaned = cleaned.slice(0, slashIdx);
    }
    const colonIdx = cleaned.indexOf(':');
    if (colonIdx >= 0 && !cleaned.startsWith('[')) {
      cleaned = cleaned.slice(0, colonIdx);
    }
  }

  cleaned = cleaned.replace(/\.+$/, '');
  if (!cleaned || /\s/.test(cleaned)) {
    return null;
  }

  try {
    const canonical = new URL(`https://${cleaned}`).hostname.toLowerCase().replace(/\.+$/, '');
    return canonical.length > 0 ? canonical : null;
  } catch {
    return null;
  }
}

export function matchesSiteRule(hostname: string, rule: DisabledSiteRule): boolean {
  const normalizedHost = normalizeHostPattern(hostname);
  const normalizedRule = normalizeHostPattern(rule.pattern);

  if (!normalizedHost || !normalizedRule) {
    return false;
  }

  if (rule.scope === 'host') {
    return normalizedHost === normalizedRule;
  }

  return (
    normalizedHost === normalizedRule ||
    normalizedHost.endsWith(`.${normalizedRule}`)
  );
}

export function isSiteDisabled(
  hostname: string | null | undefined,
  disabledSites: ReadonlyArray<DisabledSiteRule>
): boolean {
  if (!hostname || disabledSites.length === 0) {
    return false;
  }

  return disabledSites.some((rule) => matchesSiteRule(hostname, rule));
}

export function createSiteRule(rawPattern: string, scope: SiteRuleScope = 'host'): DisabledSiteRule | null {
  const normalized = normalizeHostPattern(rawPattern);
  if (!normalized) {
    return null;
  }

  return {
    id: `${scope}:${normalized}`,
    pattern: normalized,
    scope,
    createdAt: new Date().toISOString()
  };
}
