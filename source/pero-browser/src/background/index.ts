import { OffscreenManager } from './OffscreenManager';
import {
  BackgroundToOffscreenMap,
  ExtensionMessage,
  isBackgroundRoutedMessage,
  MessageResponse
} from '../shared/messages';

const offscreenManager = new OffscreenManager();

chrome.runtime.onMessage.addListener((message: unknown, _sender, sendResponse) => {
  if (!isBackgroundRoutedMessage(message)) {
    return false;
  }

  forwardToOffscreen(message, sendResponse);
  return true;
});

async function forwardToOffscreen(
  message: ExtensionMessage & { readonly type: keyof typeof BackgroundToOffscreenMap },
  sendResponse: (response: MessageResponse<unknown>) => void
): Promise<void> {
  try {
    await offscreenManager.ensureCreated();

    const offscreenType = BackgroundToOffscreenMap[message.type];
    const forwarded = 'payload' in message
      ? { type: offscreenType, payload: message.payload }
      : { type: offscreenType };

    const response = (await chrome.runtime.sendMessage(forwarded)) as MessageResponse<unknown>;
    sendResponse(response);
  } catch (error) {
    sendResponse({
      success: false,
      error: (error as Error).message
    });
  }
}
