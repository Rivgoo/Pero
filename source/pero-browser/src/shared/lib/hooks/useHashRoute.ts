import { useCallback, useSyncExternalStore } from 'react';

export interface ParsedHashRoute {
  readonly view: string;
  readonly params: URLSearchParams;
  readonly rawHash: string;
}

function parseHash(rawHash: string, defaultView: string): ParsedHashRoute {
  const stripped = rawHash.replace(/^#\/?/, '');
  const queryIdx = stripped.indexOf('?');
  const rawView = (queryIdx >= 0 ? stripped.slice(0, queryIdx) : stripped).trim();
  const queryStr = queryIdx >= 0 ? stripped.slice(queryIdx + 1) : '';

  return {
    view: rawView.length > 0 ? rawView : defaultView,
    params: new URLSearchParams(queryStr),
    rawHash
  };
}

function subscribeHashChange(callback: () => void): () => void {
  window.addEventListener('hashchange', callback);
  return () => window.removeEventListener('hashchange', callback);
}

function getHashSnapshot(): string {
  return window.location.hash;
}

function getServerHashSnapshot(): string {
  return '';
}

export function buildHashUrl(view: string, params?: Record<string, string | undefined | null>): string {
  const cleanView = view.replace(/^\/+/, '');
  const search = new URLSearchParams();
  if (params) {
    for (const [key, value] of Object.entries(params)) {
      if (value !== undefined && value !== null && value.length > 0) {
        search.set(key, value);
      }
    }
  }
  const qs = search.toString();
  return qs.length > 0 ? `#/${cleanView}?${qs}` : `#/${cleanView}`;
}

export function useHashRoute(defaultView: string = 'dashboard') {
  const rawHash = useSyncExternalStore(
    subscribeHashChange,
    getHashSnapshot,
    getServerHashSnapshot
  );

  const route = parseHash(rawHash, defaultView);

  const navigate = useCallback(
    (
      nextView: string,
      params?: Record<string, string | undefined | null>,
      options?: { readonly replace?: boolean }
    ) => {
      const nextHash = buildHashUrl(nextView, params);
      if (window.location.hash === nextHash) {
        return;
      }

      if (options?.replace) {
        window.history.replaceState(null, '', nextHash);
        window.dispatchEvent(new HashChangeEvent('hashchange'));
      } else {
        window.location.hash = nextHash;
      }
    },
    []
  );

  const setSearchParams = useCallback(
    (
      updates: Record<string, string | undefined | null>,
      options?: { readonly replace?: boolean }
    ) => {
      const current = parseHash(window.location.hash, defaultView);
      const nextParams = new URLSearchParams(current.params);

      for (const [key, value] of Object.entries(updates)) {
        if (value === undefined || value === null || value.length === 0) {
          nextParams.delete(key);
        } else {
          nextParams.set(key, value);
        }
      }

      const qs = nextParams.toString();
      const nextHash = qs.length > 0 ? `#/${current.view}?${qs}` : `#/${current.view}`;
      if (window.location.hash === nextHash) {
        return;
      }

      if (options?.replace ?? true) {
        window.history.replaceState(null, '', nextHash);
        window.dispatchEvent(new HashChangeEvent('hashchange'));
      } else {
        window.location.hash = nextHash;
      }
    },
    [defaultView]
  );

  return {
    view: route.view,
    params: route.params,
    navigate,
    setSearchParams
  };
}
