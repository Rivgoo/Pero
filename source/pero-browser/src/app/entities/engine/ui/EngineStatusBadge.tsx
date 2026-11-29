import { IconActivity, IconAlertTriangle, IconCheck, IconMoon } from '@tabler/icons-react';
import type { EngineStatusResponse } from '@shared/contracts/engine.contracts';
import { Badge } from '@shared/ui';

export interface EngineStatusBadgeProps {
  readonly status: EngineStatusResponse;
  readonly engineVersion?: string;
}

export function EngineStatusBadge({ status, engineVersion }: EngineStatusBadgeProps) {
  const versionSuffix = engineVersion ? ` v${engineVersion}` : '';

  switch (status.state) {
    case 'ready':
      return (
        <Badge variant="success" icon={<IconCheck size={12} />}>
          Рушій готовий{versionSuffix}
        </Badge>
      );
    case 'initializing':
      return (
        <Badge variant="warning" icon={<IconActivity size={12} />}>
          Ініціалізація WASM…
        </Badge>
      );
    case 'sleeping':
      return (
        <Badge variant="default" icon={<IconMoon size={12} />}>
          Режим очікування
        </Badge>
      );
    case 'error':
      return (
        <Badge variant="error" icon={<IconAlertTriangle size={12} />}>
          Помилка рушія
        </Badge>
      );
    default:
      return (
        <Badge variant="default" icon={<IconActivity size={12} />}>
          Не ініціалізовано
        </Badge>
      );
  }
}
