import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '@shared/styles/global.css';
import { App } from './App';
import { AppProviders } from './providers/AppProviders';

const container = document.getElementById('root');
if (!container) {
  throw new Error('Failed to find workbench #root element.');
}

createRoot(container).render(
  <StrictMode>
    <AppProviders>
      <App />
    </AppProviders>
  </StrictMode>
);
