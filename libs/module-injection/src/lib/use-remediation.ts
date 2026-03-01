import { useState, useCallback, useRef } from 'react';
import {
  type RemediationType,
  type RemediationVersion,
  type RemediationInput,
  type RemediationOutput,
  type RemediationStatus,
  validateModuleOutput,
} from '@org/remediation-contract';

export interface UseRemediationOptions<
  T extends RemediationType,
  V extends RemediationVersion<T>,
> {
  type: T;
  version: V;
  input: RemediationInput<T, V>;
  onCompleted?: (output: RemediationOutput<T, V>) => void;
  onFailed?: (error: Error) => void;
}

export interface UseRemediationResult<
  T extends RemediationType,
  V extends RemediationVersion<T>,
> {
  status: RemediationStatus;
  error: Error | null;
  output: RemediationOutput<T, V> | null;
  startedAt: string | null;
  completedAt: string | null;
  /** Call when the remote module completes — validates output before accepting */
  handleComplete: (rawOutput: unknown) => void;
  /** Call when the remote module errors */
  handleError: (error: Error) => void;
  /** Reset to pending state */
  reset: () => void;
}

/**
 * Hook to manage remediation lifecycle state.
 * Validates module output at the boundary before accepting it.
 */
export function useRemediation<
  T extends RemediationType,
  V extends RemediationVersion<T>,
>(
  options: UseRemediationOptions<T, V>
): UseRemediationResult<T, V> {
  const { type, version, onCompleted, onFailed } = options;

  const [status, setStatus] = useState<RemediationStatus>('pending');
  const [error, setError] = useState<Error | null>(null);
  const [output, setOutput] = useState<RemediationOutput<T, V> | null>(null);
  const [startedAt, setStartedAt] = useState<string | null>(null);
  const [completedAt, setCompletedAt] = useState<string | null>(null);

  // Track if module has started rendering
  const hasStarted = useRef(false);
  if (!hasStarted.current) {
    hasStarted.current = true;
    setStartedAt(new Date().toISOString());
    setStatus('in-progress');
  }

  const handleComplete = useCallback(
    (rawOutput: unknown) => {
      try {
        const validated = validateModuleOutput(rawOutput, type, version);
        setOutput(validated);
        setStatus('completed');
        setCompletedAt(new Date().toISOString());
        onCompleted?.(validated);
      } catch (err) {
        const validationError =
          err instanceof Error
            ? new Error(`Output validation failed: ${err.message}`)
            : new Error('Output validation failed: unknown error');
        setError(validationError);
        setStatus('failed');
        onFailed?.(validationError);
      }
    },
    [type, version, onCompleted, onFailed]
  );

  const handleError = useCallback(
    (err: Error) => {
      setError(err);
      setStatus('failed');
      onFailed?.(err);
    },
    [onFailed]
  );

  const reset = useCallback(() => {
    setStatus('pending');
    setError(null);
    setOutput(null);
    setStartedAt(null);
    setCompletedAt(null);
    hasStarted.current = false;
  }, []);

  return {
    status,
    error,
    output,
    startedAt,
    completedAt,
    handleComplete,
    handleError,
    reset,
  };
}
