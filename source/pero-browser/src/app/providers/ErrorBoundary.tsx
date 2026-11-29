import { Component, type ErrorInfo, type ReactNode } from 'react';
import { Button, Heading, Text } from '@shared/ui';

interface Props {
  readonly children: ReactNode;
}

interface State {
  readonly hasError: boolean;
  readonly message: string;
}

export class ErrorBoundary extends Component<Props, State> {
  public override state: State = {
    hasError: false,
    message: ''
  };

  public static getDerivedStateFromError(error: Error): State {
    return {
      hasError: true,
      message: error.message || 'Непередбачена помилка інтерфейсу.'
    };
  }

  public override componentDidCatch(error: Error, info: ErrorInfo): void {
    console.error('Pero Workbench ErrorBoundary caught:', error, info);
  }

  public override render(): ReactNode {
    if (this.state.hasError) {
      return (
        <div
          style={{
            display: 'flex',
            flexDirection: 'column',
            alignItems: 'center',
            justifyContent: 'center',
            minHeight: '100dvh',
            padding: 'var(--space-8)',
            gap: 'var(--space-4)',
            textAlign: 'center'
          }}
        >
          <Heading as="h2" variant="h2">
            Сталася помилка відображення
          </Heading>
          <Text variant="body-sm" color="error" measure="compact">
            {this.state.message}
          </Text>
          <Button variant="primary" onClick={() => window.location.reload()}>
            Перезавантажити сторінку
          </Button>
        </div>
      );
    }

    return this.props.children;
  }
}
