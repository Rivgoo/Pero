/**
 * Minimal self-contained SVG icons matching Tabler stroke geometry for Shadow DOM Tier 1.
 * Keeps content.js completely free of React and icon-library runtime overhead.
 */
function svg(paths: string, size: number = 15): string {
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${paths}</svg>`;
}

export const ShadowIcons = {
  feather: (size = 14) =>
    svg(
      '<path d="M4 20h4l10.5 -10.5a2.828 2.828 0 1 0 -4 -4l-10.5 10.5v4" /><path d="M13.5 6.5l4 4" />',
      size
    ),
  plus: (size = 14) => svg('<path d="M12 5v14" /><path d="M5 12h14" />', size),
  eyeOff: (size = 14) =>
    svg(
      '<path d="M10.585 10.587a2 2 0 0 0 2.829 2.828" /><path d="M16.681 16.673a8.717 8.717 0 0 1 -4.681 1.327c-3.6 0 -6.6 -2 -9 -6c1.272 -2.12 2.712 -3.678 4.32 -4.674m2.86 -1.146a9.055 9.055 0 0 1 1.82 -.18c3.6 0 6.6 2 9 6c-.666 1.11 -1.379 2.067 -2.138 2.87" /><path d="M3 3l18 18" />',
      size
    ),
  info: (size = 14) =>
    svg(
      '<path d="M3 12a9 9 0 1 0 18 0a9 9 0 0 0 -18 0" /><path d="M12 9h.01" /><path d="M11 12h1v4h1" />',
      size
    ),
  trash: (size = 13) =>
    svg(
      '<path d="M4 7h16" /><path d="M10 11v6" /><path d="M14 11v6" /><path d="M5 7l1 12a2 2 0 0 0 2 2h8a2 2 0 0 0 2 -2l1 -12" /><path d="M9 7v-3a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v3" />',
      size
    ),
  space: (size = 13) => svg('<path d="M4 10v4a1 1 0 0 0 1 1h14a1 1 0 0 0 1 -1v-4" />', size),
  split: (size = 13) =>
    svg('<path d="M9 12h-6m3 -3l-3 3l3 3" /><path d="M15 12h6m-3 -3l3 3l-3 3" />', size),
  merge: (size = 13) =>
    svg('<path d="M3 12h6m-3 -3l3 3l-3 3" /><path d="M21 12h-6m3 -3l-3 3l3 3" />', size),
  insert: (size = 13) => svg('<path d="M12 5v14" /><path d="M5 12h14" />', size),
  ban: (size = 13) =>
    svg('<path d="M12 12m-9 0a9 9 0 1 0 18 0a9 9 0 1 0 -18 0" /><path d="M5.7 5.7l12.6 12.6" />', size),
  check: (size = 14) => svg('<path d="M5 12l5 5l10 -10" />', size),
  chevronUp: (size = 14) => svg('<path d="M6 15l6 -6l6 6" />', size),
  chevronDown: (size = 14) => svg('<path d="M6 9l6 6l6 -6" />', size),
  globeOff: (size = 14) =>
    svg(
      '<path d="M3 3l18 18" /><path d="M12 3a9 9 0 0 1 7.93 13.26" /><path d="M16.95 16.95a9 9 0 0 1 -12.62 -11.42" />',
      size
    ),
  settings: (size = 14) =>
    svg(
      '<path d="M10.325 4.317c.426 -1.756 2.924 -1.756 3.35 0a1.724 1.724 0 0 0 2.573 1.066c1.543 -.94 3.31 .826 2.37 2.37a1.724 1.724 0 0 0 1.065 2.572c1.756 .426 1.756 2.924 0 3.35a1.724 1.724 0 0 0 -1.066 2.573c.94 1.543 -.826 3.31 -2.37 2.37a1.724 1.724 0 0 0 -2.572 1.065c-.426 1.756 -2.924 1.756 -3.35 0a1.724 1.724 0 0 0 -2.573 -1.066c-1.543 .94 -3.31 -.826 -2.37 -2.37a1.724 1.724 0 0 0 -1.065 -2.572c-1.756 -.426 -1.756 -2.924 0 -3.35a1.724 1.724 0 0 0 1.066 -2.573c-.94 -1.543 .826 -3.31 2.37 -2.37c1 .608 2.296 .07 2.572 -1.065z" /><path d="M9 12a3 3 0 1 0 6 0a3 3 0 0 0 -6 0" />',
      size
    )
} as const;
