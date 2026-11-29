(() => {
  try {
    const cached = window.localStorage.getItem('pero_theme_cache');
    const prefersDark = window.matchMedia('(prefers-color-scheme: dark)').matches;
    const resolved =
      cached === 'light' || cached === 'dark'
        ? cached
        : prefersDark
          ? 'dark'
          : 'light';

    document.documentElement.setAttribute('data-theme', resolved);
  } catch {
    document.documentElement.setAttribute('data-theme', 'dark');
  }
})();
