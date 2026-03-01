import { StrictMode } from 'react';
import * as ReactDOM from 'react-dom/client';

import App from './app/app';

const root = ReactDOM.createRoot(
  document.getElementById('root') as HTMLElement
);
const mockProps = {
  type: 'payment-fix' as const,
  version: 1 as const,
  payload: { claimId: 'STANDALONE_DEV_123' },
  onComplete: (res: any) => console.log('Standalone finish', res),
  onError: (err: any) => console.error('Standalone error', err)
};

root.render(
  <StrictMode>
    <App {...mockProps} />
  </StrictMode>
);
