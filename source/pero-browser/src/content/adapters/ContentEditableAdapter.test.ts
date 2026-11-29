import { describe, expect, it } from 'vitest';
import { resolveSegmentOffset, type TextRunSegment } from './ContentEditableAdapter';

describe('ContentEditableAdapter segment resolution', () => {
  it('resolves flat UTF-16 offsets across multi-node segments with boundary preference', () => {
    const segments: ReadonlyArray<TextRunSegment<string>> = [
      { startOffset: 0, endOffset: 6, node: 'node-1' },
      { startOffset: 6, endOffset: 11, node: 'node-2' },
      // Synthetic \n gap at offset 11
      { startOffset: 12, endOffset: 18, node: 'node-3' }
    ];

    expect(resolveSegmentOffset(segments, 0, false)).toEqual({ node: 'node-1', localOffset: 0 });
    expect(resolveSegmentOffset(segments, 6, false)).toEqual({ node: 'node-2', localOffset: 0 });
    expect(resolveSegmentOffset(segments, 6, true)).toEqual({ node: 'node-1', localOffset: 6 });
    expect(resolveSegmentOffset(segments, 11, true)).toEqual({ node: 'node-2', localOffset: 5 });
    expect(resolveSegmentOffset(segments, 15, false)).toEqual({ node: 'node-3', localOffset: 3 });
    expect(resolveSegmentOffset(segments, 100, false)).toBeNull();
  });
});
