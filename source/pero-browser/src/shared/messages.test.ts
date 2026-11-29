import { describe, expect, it } from 'vitest';
import {
  BackgroundToOffscreenMap,
  isBackgroundRoutedMessage,
  isOffscreenMessage,
  MessageTypes
} from './messages';

describe('Extension message type guards', () => {
  it('recognizes all background-routed messages and maps each to its offscreen counterpart', () => {
    const routedTypes = Object.keys(BackgroundToOffscreenMap);
    expect(routedTypes).toEqual([
      MessageTypes.AnalyzeRequest,
      MessageTypes.InspectRequest,
      MessageTypes.LookupWordRequest,
      MessageTypes.GetCatalogRequest,
      MessageTypes.UpdateUserLexiconRequest
    ]);

    for (const type of routedTypes) {
      expect(isBackgroundRoutedMessage({ type })).toBe(true);
      expect(isOffscreenMessage({ type })).toBe(false);
    }
  });

  it('recognizes all offscreen worker messages and rejects Ping, null, primitives, and unknown types', () => {
    const offscreenTypes = [
      MessageTypes.OffscreenAnalyze,
      MessageTypes.OffscreenInspect,
      MessageTypes.OffscreenLookupWord,
      MessageTypes.OffscreenGetCatalog,
      MessageTypes.OffscreenUpdateUserLexicon
    ];

    for (const type of offscreenTypes) {
      expect(isOffscreenMessage({ type })).toBe(true);
      expect(isBackgroundRoutedMessage({ type })).toBe(false);
    }

    const nonRouted = [
      { type: MessageTypes.Ping },
      { type: 'UNKNOWN_MESSAGE' },
      {},
      null,
      undefined,
      'ANALYZE_REQUEST',
      42
    ];

    for (const msg of nonRouted) {
      expect(isBackgroundRoutedMessage(msg)).toBe(false);
      expect(isOffscreenMessage(msg)).toBe(false);
    }
  });
});
