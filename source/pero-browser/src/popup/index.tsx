import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '@shared/styles/global.css';
import { Tooltip } from '@shared/ui';
import { PopupApp } from './PopupApp';

const container = document.getElementById('root');
if (!container) {
  throw new Error('Failed to find popup #root element.');
}

createRoot(container).render(
  <StrictMode>
    <Tooltip.Provider delayDuration={350}>
      <PopupApp />
    </Tooltip.Provider>
  </StrictMode>
);
