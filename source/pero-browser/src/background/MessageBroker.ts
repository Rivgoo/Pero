import type { EngineStatusResponse } from '../shared/contracts/engine.contracts';
import {
  MessageTypes,
  type BackgroundRoutedMessage,
  type MessageResponse,
  type OffscreenWorkerMessage
} from '../shared/contracts/messages.contracts';
import type { OffscreenManager } from './OffscreenManager';

export class MessageBroker {
  private readonly offscreenManager: OffscreenManager;

  constructor(offscreenManager: OffscreenManager) {
    this.offscreenManager = offscreenManager;
  }

  async dispatch(
    message: BackgroundRoutedMessage,
    sendResponse: (response: MessageResponse<unknown>) => void
  ): Promise<void> {
    if (message.type === MessageTypes.EngineGetStatus) {
      await this.handleGetStatus(sendResponse);
      return;
    }

    if (message.type === MessageTypes.EngineRestartWorker) {
      await this.handleRestartWorker(sendResponse);
      return;
    }

    await this.forwardToOffscreen(message, sendResponse);
  }

  private async handleGetStatus(
    sendResponse: (response: MessageResponse<EngineStatusResponse>) => void
  ): Promise<void> {
    try {
      const hasDoc = await this.offscreenManager.hasOffscreenDocument();
      if (!hasDoc) {
        sendResponse({
          success: true,
          data: {
            state: 'sleeping',
            hasOffscreenDocument: false,
            inFlightRequests: this.offscreenManager.getInFlightCount()
          }
        });
        return;
      }

      const offscreenQuery: OffscreenWorkerMessage = {
        target: 'offscreen',
        type: MessageTypes.EngineGetStatus
      };

      const res = (await chrome.runtime.sendMessage(offscreenQuery)) as
        | MessageResponse<EngineStatusResponse>
        | undefined;

      if (res?.success && res.data) {
        sendResponse({
          success: true,
          data: {
            ...res.data,
            inFlightRequests: this.offscreenManager.getInFlightCount()
          }
        });
        return;
      }

      sendResponse({
        success: true,
        data: {
          state: 'error',
          hasOffscreenDocument: true,
          lastError: res?.error ?? 'Offscreen worker did not report status.'
        }
      });
    } catch (error: unknown) {
      sendResponse({
        success: false,
        error: error instanceof Error ? error.message : String(error)
      });
    }
  }

  private async handleRestartWorker(
    sendResponse: (response: MessageResponse<void>) => void
  ): Promise<void> {
    try {
      await this.offscreenManager.restart();
      sendResponse({ success: true });
    } catch (error: unknown) {
      sendResponse({
        success: false,
        error: error instanceof Error ? error.message : String(error)
      });
    }
  }

  private async forwardToOffscreen(
    message: Exclude<
      BackgroundRoutedMessage,
      { type: typeof MessageTypes.EngineGetStatus | typeof MessageTypes.EngineRestartWorker }
    >,
    sendResponse: (response: MessageResponse<unknown>) => void
  ): Promise<void> {
    await this.offscreenManager.beginRequest();
    try {
      await this.offscreenManager.ensureCreated();

      const forwarded =
        'payload' in message
          ? ({
              target: 'offscreen',
              type: message.type,
              payload: message.payload
            } as OffscreenWorkerMessage)
          : ({
              target: 'offscreen',
              type: message.type
            } as OffscreenWorkerMessage);

      const response = (await chrome.runtime.sendMessage(forwarded)) as
        | MessageResponse<unknown>
        | undefined;

      if (!response) {
        sendResponse({
          success: false,
          error: 'Empty response received from offscreen WASM worker.'
        });
        return;
      }

      sendResponse(response);
    } catch (error: unknown) {
      sendResponse({
        success: false,
        error: error instanceof Error ? error.message : String(error)
      });
    } finally {
      await this.offscreenManager.endRequest();
    }
  }
}
