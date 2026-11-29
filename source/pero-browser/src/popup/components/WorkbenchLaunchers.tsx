import {
  IconBooks,
  IconLayoutDashboard,
  IconMicroscope,
  IconSettings
} from '@tabler/icons-react';
import { Button } from '@shared/ui';
import styles from '../PopupApp.module.css';

export type WorkbenchTargetView = 'dashboard' | 'inspector' | 'morphology' | 'settings';

async function openOrFocusWorkbench(view: WorkbenchTargetView): Promise<void> {
  const baseUrl = chrome.runtime.getURL('src/app/index.html');
  const targetUrl = `${baseUrl}#/${view}`;

  try {
    const existingTabs = await chrome.tabs.query({ url: `${baseUrl}*` });
    const match = existingTabs[0];
    if (match?.id !== undefined) {
      await chrome.tabs.update(match.id, { url: targetUrl, active: true });
      if (match.windowId !== undefined) {
        await chrome.windows.update(match.windowId, { focused: true });
      }
      window.close();
      return;
    }
  } catch {
    // Fallback to creating a new tab if tabs query is unavailable
  }

  await chrome.tabs.create({ url: targetUrl });
  window.close();
}

export function WorkbenchLaunchers() {
  return (
    <nav className={styles.launchersGrid} aria-label="Розділи панелі Pero">
      <Button
        variant="filled-outline"
        size="sm"
        className={styles.launcherBtn}
        leftSlot={<IconLayoutDashboard size={15} />}
        onClick={() => {
          void openOrFocusWorkbench('dashboard');
        }}
      >
        Панель
      </Button>
      <Button
        variant="filled-outline"
        size="sm"
        className={styles.launcherBtn}
        leftSlot={<IconMicroscope size={15} />}
        onClick={() => {
          void openOrFocusWorkbench('inspector');
        }}
      >
        Інспектор
      </Button>
      <Button
        variant="filled-outline"
        size="sm"
        className={styles.launcherBtn}
        leftSlot={<IconBooks size={15} />}
        onClick={() => {
          void openOrFocusWorkbench('morphology');
        }}
      >
        Морфологія
      </Button>
      <Button
        variant="filled-outline"
        size="sm"
        className={styles.launcherBtn}
        leftSlot={<IconSettings size={15} />}
        onClick={() => {
          void openOrFocusWorkbench('settings');
        }}
      >
        Налаштування
      </Button>
    </nav>
  );
}
