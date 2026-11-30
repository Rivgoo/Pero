import { describe, expect, it } from 'vitest';
import {
  isBackgroundRoutedMessage,
  isContentTabMessage,
  isOffscreenMessage,
  isPingMessage,
  MessageTypes
} from './messages.contracts';

describe('Target-routed MV3 message contracts', () => {
  it('recognizes all background-targeted messages and rejects offscreen/content targets', () => {
    const bgTypes = [
      MessageTypes.EngineAnalyze,
      MessageTypes.EngineAnalyzeIncremental,
      MessageTypes.EngineInspect,
      MessageTypes.EngineLookupWord,
      MessageTypes.EngineGetCatalog,
      MessageTypes.EngineUpdateUserLexicon,
      MessageTypes.EngineGetStatus,
      MessageTypes.EngineRestartWorker
    ];

    for (const type of bgTypes) {
      expect(isBackgroundRoutedMessage({ target: 'background', type })).toBe(true);
      expect(isOffscreenMessage({ target: 'background', type })).toBe(false);
      expect(isContentTabMessage({ target: 'background', type })).toBe(false);
    }
  });

  it('recognizes all offscreen worker messages and keeps Ping separated', () => {
    const offscreenTypes = [
      MessageTypes.EngineAnalyze,
      MessageTypes.EngineAnalyzeIncremental,
      MessageTypes.EngineInspect,
      MessageTypes.EngineLookupWord,
      MessageTypes.EngineGetCatalog,
      MessageTypes.EngineUpdateUserLexicon,
      MessageTypes.EngineGetStatus
    ];

    for (const type of offscreenTypes) {
      expect(isOffscreenMessage({ target: 'offscreen', type })).toBe(true);
      expect(isBackgroundRoutedMessage({ target: 'offscreen', type })).toBe(false);
    }

    expect(isPingMessage({ target: 'offscreen', type: MessageTypes.Ping })).toBe(true);
    expect(isOffscreenMessage({ target: 'offscreen', type: MessageTypes.Ping })).toBe(false);
    expect(isOffscreenMessage({ target: 'offscreen', type: MessageTypes.EngineRestartWorker })).toBe(false);
  });

  it('recognizes content tab messages and rejects malformed envelopes', () => {
    expect(isContentTabMessage({ target: 'content', type: MessageTypes.TabGetPageState })).toBe(true);
    expect(isContentTabMessage({ target: 'content', type: MessageTypes.TabRestoreMutedFields })).toBe(true);
    expect(isContentTabMessage({ target: 'background', type: MessageTypes.TabGetPageState })).toBe(false);

    const invalidInputs: unknown[] = [
      null,
      undefined,
      'ENGINE_ANALYZE',
      42,
      {},
      { type: MessageTypes.EngineAnalyze },
      { target: 'background', type: 'UNKNOWN' },
      { target: 'offscreen', type: 'UNKNOWN' }
    ];

    for (const bad of invalidInputs) {
      expect(isBackgroundRoutedMessage(bad)).toBe(false);
      expect(isOffscreenMessage(bad)).toBe(false);
      expect(isContentTabMessage(bad)).toBe(false);
      expect(isPingMessage(bad)).toBe(false);
    }
  });
});
