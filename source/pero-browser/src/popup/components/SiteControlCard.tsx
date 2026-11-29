import { IconGlobe, IconRotateClockwise, IconWorldOff } from '@tabler/icons-react';
import type { TabPageStateResponse } from '@shared/contracts/messages.contracts';
import { Button, Switch } from '@shared/ui';
import styles from '../PopupApp.module.css';

interface SiteControlCardProps {
  readonly hostname: string | null;
  readonly globalEnabled: boolean;
  readonly isSiteEnabled: boolean;
  readonly pageState: TabPageStateResponse | null;
  readonly onToggleSite: (enable: boolean) => void;
  readonly onRestoreMutedFields: () => void;
}

export function SiteControlCard({
  hostname,
  globalEnabled,
  isSiteEnabled,
  pageState,
  onToggleSite,
  onRestoreMutedFields
}: SiteControlCardProps) {
  if (!hostname) {
    return (
      <div className={styles.controlCard}>
        <div className={styles.controlRow}>
          <div className={styles.controlMeta}>
            <IconWorldOff size={18} aria-hidden="true" />
            <div className={styles.controlText}>
              <span className={styles.controlName}>Системна сторінка</span>
              <span className={styles.controlSub}>Перевірка на сторінках браузера недоступна</span>
            </div>
          </div>
        </div>
      </div>
    );
  }

  const totalMuted =
    (pageState?.sessionMutedFieldCount ?? 0) + (pageState?.persistedMutedFieldCount ?? 0);

  return (
    <div className={styles.controlCard}>
      <div className={styles.controlRow}>
        <div className={styles.controlMeta}>
          {isSiteEnabled ? (
            <IconGlobe size={18} color="var(--color-accent-primary)" aria-hidden="true" />
          ) : (
            <IconWorldOff size={18} color="var(--color-text-tertiary)" aria-hidden="true" />
          )}
          <div className={styles.controlText}>
            <span className={styles.controlName} title={hostname}>
              {hostname}
            </span>
            <span className={styles.controlSub}>
              {!globalEnabled
                ? 'Глобально призупинено'
                : isSiteEnabled
                  ? 'Активна перевірка на сайті'
                  : 'Перевірку на сайті вимкнено'}
            </span>
          </div>
        </div>

        <Switch
          checked={isSiteEnabled && globalEnabled}
          disabled={!globalEnabled}
          onCheckedChange={onToggleSite}
          aria-label={`Перевірка на ${hostname}`}
        />
      </div>

      {totalMuted > 0 && (
        <div className={styles.siteFooter}>
          <span className={styles.controlSub}>Вимкнених полів: {totalMuted}</span>
          <Button
            variant="outline"
            size="sm"
            leftSlot={<IconRotateClockwise size={13} />}
            onClick={onRestoreMutedFields}
          >
            Відновити
          </Button>
        </div>
      )}
    </div>
  );
}
