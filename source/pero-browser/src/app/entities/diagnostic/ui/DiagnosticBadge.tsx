import { IssuePresenter } from '@core/i18n/IssuePresenter';
import { resolveDiagnosticChannel } from '@shared/config/diagnosticChannels';
import type {
  DiagnosticCategory,
  DiagnosticSeverity
} from '@shared/contracts/engine.contracts';
import { Badge, type BadgeVariant } from '@shared/ui';

export function CategoryBadge({ category }: { readonly category: DiagnosticCategory }) {
  const channel = resolveDiagnosticChannel(category);
  return <Badge variant={channel}>{IssuePresenter.getCategoryLabel(category)}</Badge>;
}

export function SeverityBadge({ severity }: { readonly severity: DiagnosticSeverity }) {
  const variant: BadgeVariant =
    severity === 'Error' ? 'error' : severity === 'Warning' ? 'warning' : 'secondary';
  return <Badge variant={variant}>{IssuePresenter.getSeverityLabel(severity)}</Badge>;
}
