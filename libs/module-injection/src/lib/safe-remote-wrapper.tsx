import React, { useEffect, useState } from 'react';
import { 
  validateRemediation, 
  validateModuleOutput, 
  RemediationType, 
  RemediationVersion,
  RemediationInput,
  RemediationOutput
} from '@org/remediation-contract';

export interface SafeRemoteWrapperProps<T extends RemediationType, V extends RemediationVersion<T>> {
  /** The type of remediation to execute */
  remediationType: T;
  /** The version of the schema to validate against */
  version: V;
  /** The unvalidated payload passed from the WSM / Backend */
  rawInput: unknown;
  /** The remote module content to render once validated */
  children: (props: { 
    input: RemediationInput<T, V>; 
    onComplete: (output: unknown) => void 
  }) => React.ReactNode;
  /** Callback fired when the remote module completes successfully */
  onSuccess: (output: RemediationOutput<T, V>) => void;
  /** Callback fired when an error occurs during validation or runtime */
  onError: (error: Error) => void;
}

export function SafeRemoteWrapper<T extends RemediationType, V extends RemediationVersion<T>>({
  remediationType,
  version,
  rawInput,
  children,
  onSuccess,
  onError
}: SafeRemoteWrapperProps<T, V>) {
  const [validatedInput, setValidatedInput] = useState<RemediationInput<T, V> | null>(null);
  const [error, setError] = useState<Error | null>(null);

  useEffect(() => {
    try {
      // Validate the input boundary (WSM -> Remote)
      const validPayload = validateRemediation(rawInput, remediationType, version);
      setValidatedInput(validPayload.payload);
      setError(null);
    } catch (err) {
      const errorObj = err instanceof Error ? err : new Error('Unknown validation error');
      console.error('[SafeRemoteWrapper] Input validation failed:', errorObj);
      setError(errorObj);
      onError(errorObj);
    }
  }, [rawInput, remediationType, version, onError]);

  const handleComplete = (rawOutput: unknown) => {
    try {
      // Validate the output boundary (Remote -> WSM)
      const validOutput = validateModuleOutput(rawOutput, remediationType, version);
      onSuccess(validOutput);
    } catch (err) {
      const errorObj = err instanceof Error ? err : new Error('Unknown output validation error');
      console.error('[SafeRemoteWrapper] Output validation failed:', errorObj);
      onError(errorObj);
    }
  };

  if (error) {
    return (
      <div className="p-4 border border-red-300 bg-red-50 text-red-800 rounded">
        <h3 className="font-bold">Validation Error</h3>
        <p className="text-sm">{error.message}</p>
      </div>
    );
  }

  if (!validatedInput) {
    return null; // or a loading spinner
  }

  return (
    <div className="safe-remote-wrapper">
      {children({ input: validatedInput, onComplete: handleComplete })}
    </div>
  );
}
