import { render, screen, waitFor } from '@testing-library/react';
import { describe, it, expect, vi } from 'vitest';
import { SafeRemoteWrapper } from './safe-remote-wrapper';

describe('SafeRemoteWrapper', () => {
  it('should render children passing validated input', async () => {
    const rawInput = {
      type: 'payment-fix',
      version: 1,
      payload: { claimId: 'clm_123' },
    };

    const handleSuccess = vi.fn();
    const handleError = vi.fn();

    render(
      <SafeRemoteWrapper
        remediationType="payment-fix"
        version={1}
        rawInput={rawInput}
        onSuccess={handleSuccess}
        onError={handleError}
      >
        {({ input, onComplete }) => (
          <div>
            <span data-testid="claim-id">{input.claimId}</span>
            <button onClick={() => onComplete({ paymentReference: 'ref_999' })}>Complete</button>
          </div>
        )}
      </SafeRemoteWrapper>
    );

    // Assert children rendered with correct valid input
    await waitFor(() => {
      expect(screen.getByTestId('claim-id').textContent).toBe('clm_123');
    });

    // Simulate completion
    screen.getByText('Complete').click();

    await waitFor(() => {
      // should hit success handler with valid output
      expect(handleSuccess).toHaveBeenCalledWith({ paymentReference: 'ref_999' });
      expect(handleError).not.toHaveBeenCalled();
    });
  });

  it('should render error and call onError for invalid input', async () => {
    const invalidRawInput = {
      type: 'payment-fix',
      version: 1,
      payload: { wrongKey: 'clm_123' },
    };

    const handleSuccess = vi.fn();
    const handleError = vi.fn();

    render(
      <SafeRemoteWrapper
        remediationType="payment-fix"
        version={1} // version expects claimId, not wrongKey
        rawInput={invalidRawInput}
        onSuccess={handleSuccess}
        onError={handleError}
      >
        {() => <div>Should not render</div>}
      </SafeRemoteWrapper>
    );

    await waitFor(() => {
      // Should show validation error UI
      expect(screen.getByText('Validation Error')).toBeTruthy();
      expect(screen.queryByText('Should not render')).toBeFalsy();
      expect(handleError).toHaveBeenCalled();
    });
  });

  it('should trigger onError if output is invalid', async () => {
    const validRawInput = {
      type: 'payment-fix',
      version: 1,
      payload: { claimId: 'clm_123' },
    };

    const handleSuccess = vi.fn();
    const handleError = vi.fn();

    render(
      <SafeRemoteWrapper
        remediationType="payment-fix"
        version={1}
        rawInput={validRawInput}
        onSuccess={handleSuccess}
        onError={handleError}
      >
        {({ onComplete }) => (
          <button onClick={() => onComplete({ badOutput: '123' })}>Bad Complete</button>
        )}
      </SafeRemoteWrapper>
    );

    await waitFor(() => {
      expect(screen.getByText('Bad Complete')).toBeTruthy();
    });

    screen.getByText('Bad Complete').click();

    await waitFor(() => {
      // Success should NOT be called
      expect(handleSuccess).not.toHaveBeenCalled();
      // Error callback should be triggered on bad output
      expect(handleError).toHaveBeenCalled();
    });
  });
});
