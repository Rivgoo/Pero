export const CopyStyles = [
  'direction', 'fontFamily', 'fontSize', 'fontWeight', 'lineHeight', 'letterSpacing',
  'paddingTop', 'paddingRight', 'paddingBottom', 'paddingLeft',
  'textAlign', 'textIndent', 'textTransform', 'wordSpacing'
] as const;

export function copyTextStyles(source: HTMLElement, target: HTMLElement): void {
  const computed = window.getComputedStyle(source);
  
  CopyStyles.forEach(prop => {
    target.style[prop] = computed[prop] as string;
  });

  if (source.tagName === 'TEXTAREA') {
    target.style.whiteSpace = 'pre-wrap';
    target.style.wordWrap = 'break-word';
    target.style.wordBreak = 'break-word';
  } else {
    target.style.whiteSpace = 'pre';
    target.style.wordWrap = 'normal';
  }
}