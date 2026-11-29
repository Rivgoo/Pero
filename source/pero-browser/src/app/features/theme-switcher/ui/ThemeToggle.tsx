import { IconDeviceDesktop, IconMoon, IconSun } from '@tabler/icons-react';
import { resolveThemeMode } from '@core/services/ThemeService';
import type { ThemeMode } from '@shared/contracts/storage.contracts';
import { IconButton, SegmentedControl, Tooltip } from '@shared/ui';
import { usePreferencesStore } from '@app/entities/preferences/model/preferencesStore';

export interface ThemeToggleProps {
  readonly variant?: 'icon' | 'segmented';
}

export function ThemeToggle({ variant = 'icon' }: ThemeToggleProps) {
  const theme = usePreferencesStore((s) => s.preferences.theme);
  const updatePreferences = usePreferencesStore((s) => s.updatePreferences);

  if (variant === 'segmented') {
    return (
      <SegmentedControl<ThemeMode>
        ariaLabel="Тема оформлення"
        value={theme}
        onChange={(next) => {
          void updatePreferences({ theme: next });
        }}
        options={[
          { value: 'light', label: 'Світла', icon: <IconSun size={14} /> },
          { value: 'dark', label: 'Темна', icon: <IconMoon size={14} /> },
          { value: 'system', label: 'Системна', icon: <IconDeviceDesktop size={14} /> }
        ]}
      />
    );
  }

  const resolved = resolveThemeMode(theme);
  const nextTheme: ThemeMode = resolved === 'dark' ? 'light' : 'dark';

  return (
    <Tooltip.Root>
      <Tooltip.Trigger asChild>
        <IconButton
          icon={resolved === 'dark' ? <IconSun size={18} /> : <IconMoon size={18} />}
          aria-label={resolved === 'dark' ? 'Увімкнути світлу тему' : 'Увімкнути темну тему'}
          variant="ghost"
          size="sm"
          onClick={() => {
            void updatePreferences({ theme: nextTheme });
          }}
        />
      </Tooltip.Trigger>
      <Tooltip.Content side="right">
        {resolved === 'dark' ? 'Перемкнути на світлу тему' : 'Перемкнути на темну тему'}
      </Tooltip.Content>
    </Tooltip.Root>
  );
}
