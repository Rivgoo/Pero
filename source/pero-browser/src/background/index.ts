import { storageRepository } from '../core/services/StorageRepository';
import { isBackgroundRoutedMessage } from '../shared/contracts/messages.contracts';
import { MessageBroker } from './MessageBroker';
import { OffscreenManager } from './OffscreenManager';

const offscreenManager = new OffscreenManager();
const broker = new MessageBroker(offscreenManager);

chrome.runtime.onInstalled.addListener(() => {
  storageRepository.ensureMigrated().catch((error: unknown) => {
    console.error('Pero Background: Storage migration failed on install:', error);
  });
});

if (chrome.alarms?.onAlarm) {
  chrome.alarms.onAlarm.addListener((alarm) => {
    offscreenManager.handleIdleAlarm(alarm.name).catch((error: unknown) => {
      console.error('Pero Background: Idle alarm shutdown error:', error);
    });
  });
}

chrome.runtime.onMessage.addListener((message: unknown, _sender, sendResponse) => {
  if (!isBackgroundRoutedMessage(message)) {
    return false;
  }

  void broker.dispatch(message, sendResponse);
  return true;
});
