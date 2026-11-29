import {
  isContentTabMessage,
  MessageTypes,
  type MessageResponse
} from '../shared/contracts/messages.contracts';
import { SessionController } from './session/SessionController';

const controller = new SessionController();
void controller.initialize();

chrome.runtime.onMessage.addListener((message: unknown, _sender, sendResponse) => {
  if (!isContentTabMessage(message)) {
    return false;
  }

  if (message.type === MessageTypes.TabGetPageState) {
    sendResponse({
      success: true,
      data: controller.getPageState()
    } as MessageResponse<unknown>);
    return false;
  }

  if (message.type === MessageTypes.TabRestoreMutedFields) {
    controller
      .restoreMutedFields()
      .then(() => {
        sendResponse({ success: true } as MessageResponse<void>);
      })
      .catch((error: unknown) => {
        sendResponse({
          success: false,
          error: error instanceof Error ? error.message : String(error)
        } as MessageResponse<void>);
      });
    return true;
  }

  return false;
});
