/**
 * Deterministic UTF-16 FNV-1a 32-bit hash matching Pero.Engine.Incremental.Fnv1aHash.Compute32 bit-for-bit.
 */
export function computeFnv1a32(text: string): number {
  let hash = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) {
    const code = text.charCodeAt(i);
    hash = Math.imul(hash ^ (code & 0xff), 0x01000193);
    hash = Math.imul(hash ^ (code >>> 8), 0x01000193);
  }
  return hash >>> 0;
}
