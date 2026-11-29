import { describe, expect, it } from 'vitest';
import {
  createSiteRule,
  extractHostname,
  isSiteDisabled,
  isSupportedPageUrl,
  matchesSiteRule,
  normalizeHostPattern
} from './siteMatcher';

describe('siteMatcher', () => {
  it('validates supported browser protocols and rejects privileged extension/chrome pages', () => {
    expect(isSupportedPageUrl('https://docs.google.com/document/d/1')).toBe(true);
    expect(isSupportedPageUrl('http://localhost:3000')).toBe(true);
    expect(isSupportedPageUrl('file:///C:/notes.html')).toBe(true);
    expect(isSupportedPageUrl('chrome://extensions')).toBe(false);
    expect(isSupportedPageUrl('chrome-extension://abc123/src/app/index.html')).toBe(false);
    expect(isSupportedPageUrl('about:blank')).toBe(false);
    expect(isSupportedPageUrl('')).toBe(false);
  });

  it('normalizes URLs, wildcards, ports, paths, and trailing dots cleanly', () => {
    expect(normalizeHostPattern('HTTPS://Docs.Google.com/path?a=1')).toBe('docs.google.com');
    expect(normalizeHostPattern('*.GitHub.com.')).toBe('github.com');
    expect(normalizeHostPattern('localhost:5173/test')).toBe('localhost');
    expect(normalizeHostPattern('   ')).toBeNull();
    expect(extractHostname('https://mail.google.com/mail/u/0/')).toBe('mail.google.com');
  });

  it('distinguishes exact host scope from wildcard domain scope without suffix false positives', () => {
    const hostRule = createSiteRule('google.com', 'host');
    const domainRule = createSiteRule('google.com', 'domain');
    expect(hostRule).not.toBeNull();
    expect(domainRule).not.toBeNull();

    if (hostRule && domainRule) {
      expect(matchesSiteRule('google.com', hostRule)).toBe(true);
      expect(matchesSiteRule('docs.google.com', hostRule)).toBe(false);

      expect(matchesSiteRule('google.com', domainRule)).toBe(true);
      expect(matchesSiteRule('docs.google.com', domainRule)).toBe(true);
      expect(matchesSiteRule('notgoogle.com', domainRule)).toBe(false);

      expect(isSiteDisabled('mail.google.com', [domainRule])).toBe(true);
      expect(isSiteDisabled('mail.google.com', [hostRule])).toBe(false);
    }
  });
});
