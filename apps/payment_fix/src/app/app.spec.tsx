import { render, screen, waitFor } from '@testing-library/react';

import App from './app';

describe('App', () => {
  const mockProps = {
    type: 'payment-fix' as const,
    version: 1 as const,
    payload: { claimId: 'TEST_CLM' },
    onComplete: jest.fn(),
    onError: jest.fn(),
  };

  it('should render successfully', () => {
    const { baseElement } = render(<App {...mockProps} />);
    expect(baseElement).toBeTruthy();
  });

  it('should display the claim ID', async () => {
    render(<App {...mockProps} />);
    await waitFor(() => {
      expect(screen.getByText(/TEST_CLM/)).toBeTruthy();
    });
  });
});
