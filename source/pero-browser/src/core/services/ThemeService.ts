import { StorageKeys, THEME_CACHE_KEY } from '../../shared/config/constants';
import type { ResolvedTheme, ThemeMode } from '../../shared/contracts/storage.contracts';
import { sanitizePreferences, storageRepository } from './StorageRepository';

export function getSystemPrefersDark(): boolean {
  if (typeof window === 'undefined' || typeof window.matchMedia !== 'function') {
    return true;
  }
  return window.matchMedia('(prefers-color-scheme: dark)').matches;
}

export function resolveThemeMode(mode: ThemeMode): ResolvedTheme {
  if (mode === 'light' || mode === 'dark') {
    return mode;
  }
  return getSystemPrefersDark() ? 'dark' : 'light';
}

export function applyThemeToDocument(mode: ThemeMode): ResolvedTheme {
  const resolved = resolveThemeMode(mode);
  if (typeof document !== 'undefined') {
    document.documentElement.setAttribute('data-theme', resolved);
  }
  try {
    if (typeof window !== 'undefined' && window.localStorage) {
      if (mode === 'system') {
        window.localStorage.removeItem(THEME_CACHE_KEY);
      } else {
        window.localStorage.setItem(THEME_CACHE_KEY, mode);
      }
    }
  } catch {
    // localStorage may be unavailable in restricted contexts
  }
  return resolved;
}

export function bindExtensionPageTheme(): () => void {
  let activeMode: ThemeMode = 'system';

  storageRepository
    .getPreferences()
    .then((prefs) => {
      activeMode = prefs.theme;
      applyThemeToDocument(activeMode);
    })
    .catch((error: unknown) => {
      console.warn('Pero: Failed to initialize theme preferences:', error);
    });

  const unsubStorage = storageRepository.subscribe((changes) => {
    const prefChange = changes[StorageKeys.Preferences];
    if (prefChange?.newValue !== undefined) {
      const next = sanitizePreferences(prefChange.newValue);
      activeMode = next.theme;
      applyThemeToDocument(activeMode);
    }
  });

  const media =
    typeof window !== 'undefined' && typeof window.matchMedia === 'function'
      ? window.matchMedia('(prefers-color-scheme: dark)')
      : null;

  const handleSystemChange = () => {
    if (activeMode === 'system') {
      applyThemeToDocument('system');
    }
  };

  media?.addEventListener('change', handleSystemChange);

  return () => {
    unsubStorage();
    media?.removeEventListener('change', handleSystemChange);
  };
}
