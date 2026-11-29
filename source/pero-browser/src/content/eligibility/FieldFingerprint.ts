export interface FieldFingerprintMeta {
  readonly tagName: string;
  readonly dataTestId: string;
  readonly id: string;
  readonly name: string;
  readonly formActionPath: string;
  readonly ariaLabel: string;
  readonly role: string;
  readonly placeholder: string;
  readonly structuralPath: string;
}

export interface ComputedFieldFingerprint {
  readonly fingerprint: string;
  readonly label: string;
}

const DYNAMIC_ID_REGEX = /(?:\d{4,}|^:r[a-z0-9]+:$|[0-9a-f]{8}-[0-9a-f]{4})/i;

export function isStableIdentifier(raw: string): boolean {
  const trimmed = raw.trim();
  if (trimmed.length === 0 || trimmed.length > 80) return false;
  return !DYNAMIC_ID_REGEX.test(trimmed);
}

export function computeFieldFingerprintFromMeta(
  meta: FieldFingerprintMeta
): ComputedFieldFingerprint {
  const tag = meta.tagName.toLowerCase();

  if (meta.dataTestId.trim().length > 0) {
    const clean = meta.dataTestId.trim();
    return {
      fingerprint: `dt:${tag}:${clean}`,
      label: buildReadableLabel(tag, meta.ariaLabel || meta.placeholder || clean)
    };
  }

  if (isStableIdentifier(meta.id)) {
    const clean = meta.id.trim();
    return {
      fingerprint: `id:${tag}:${clean}`,
      label: buildReadableLabel(tag, meta.ariaLabel || meta.placeholder || `#${clean}`)
    };
  }

  if (meta.name.trim().length > 0) {
    const clean = meta.name.trim();
    const formScope = meta.formActionPath || '/';
    return {
      fingerprint: `nm:${tag}:${formScope}:${clean}`,
      label: buildReadableLabel(tag, meta.ariaLabel || meta.placeholder || clean)
    };
  }

  if (meta.ariaLabel.trim().length > 0) {
    const clean = meta.ariaLabel.trim().slice(0, 64);
    return {
      fingerprint: `ar:${tag}:${meta.role || 'none'}:${clean}`,
      label: buildReadableLabel(tag, clean)
    };
  }

  return {
    fingerprint: `st:${tag}:${meta.structuralPath || 'root'}`,
    label: buildReadableLabel(tag, meta.placeholder || 'Текстове поле')
  };
}

function buildReadableLabel(tag: string, descriptor: string): string {
  const compact = descriptor.trim().slice(0, 48);
  return compact.startsWith('#') ? `${tag}${compact}` : `${tag} · ${compact}`;
}

function buildStructuralPath(element: HTMLElement): string {
  const segments: string[] = [];
  let current: HTMLElement | null = element;
  let depth = 0;

  while (current && depth < 6 && current !== document.body) {
    const tag = current.tagName.toLowerCase();
    if (current.id && isStableIdentifier(current.id)) {
      segments.unshift(`${tag}#${current.id}`);
      break;
    }

    const parent: HTMLElement | null = current.parentElement;
    if (!parent) {
      segments.unshift(tag);
      break;
    }

    let sameTagIdx = 0;
    for (let i = 0; i < parent.children.length; i++) {
      const sibling = parent.children.item(i);
      if (sibling === current) break;
      if (sibling?.tagName === current.tagName) sameTagIdx++;
    }

    segments.unshift(`${tag}[${sameTagIdx}]`);
    current = parent;
    depth++;
  }

  return segments.join('>');
}

export function computeFieldFingerprint(element: HTMLElement): ComputedFieldFingerprint {
  const formEl = element.closest('form');
  let formActionPath = '';
  if (formEl?.action) {
    try {
      formActionPath = new URL(formEl.action, window.location.href).pathname;
    } catch {
      formActionPath = '';
    }
  }

  return computeFieldFingerprintFromMeta({
    tagName: element.tagName,
    dataTestId:
      element.getAttribute('data-testid') ??
      element.getAttribute('data-cy') ??
      element.getAttribute('data-qa') ??
      '',
    id: element.id ?? '',
    name: element.getAttribute('name') ?? '',
    formActionPath,
    ariaLabel: element.getAttribute('aria-label') ?? '',
    role: element.getAttribute('role') ?? '',
    placeholder: element.getAttribute('placeholder') ?? '',
    structuralPath: buildStructuralPath(element)
  });
}
