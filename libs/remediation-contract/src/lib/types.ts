import type { z } from 'zod';
import type { RemediationSchemas, RemediationStatusEnum } from './schema-registry.js';

export type RemediationMap = {
  [K in keyof typeof RemediationSchemas]: {
    [V in keyof typeof RemediationSchemas[K]]: {
      input: typeof RemediationSchemas[K][V] extends { input: z.ZodType<any, any> } ? z.infer<typeof RemediationSchemas[K][V]["input"]> : never;
      output: typeof RemediationSchemas[K][V] extends { output: z.ZodType<any, any> } ? z.infer<typeof RemediationSchemas[K][V]["output"]> : never;
    };
  };
};

export type RemediationType = keyof RemediationMap;
export type RemediationVersion<T extends RemediationType> = keyof RemediationMap[T];
export type RemediationInput<T extends RemediationType, V extends RemediationVersion<T>> = RemediationMap[T][V]["input"];
export type RemediationOutput<T extends RemediationType, V extends RemediationVersion<T>> = RemediationMap[T][V]["output"];

export type RemediationStatus = z.infer<typeof RemediationStatusEnum>;

export interface RemediationPayload<T extends RemediationType, V extends RemediationVersion<T>> {
  type: T;
  version: V;
  payload: RemediationInput<T, V>;
}

export interface RemediationEnvelope<T extends RemediationType, V extends RemediationVersion<T>> {
  type: T;
  version: V;
  payload: RemediationInput<T, V>;
  status: RemediationStatus;
}

/** Props contract between WSM host and remote remediation modules */
export interface RemediationModuleProps<T extends RemediationType, V extends RemediationVersion<T>> {
  input: RemediationInput<T, V>;
  onComplete: (output: RemediationOutput<T, V>) => void;
  onError: (error: Error) => void;
}

/**
 * Normalized props the WSM host passes to every remote module.
 * Each remote wraps these into its internal typed envelope via SafeRemoteWrapper.
 * Using this interface means the registry is fully type-safe without any casts.
 */
export interface RemoteModuleHostProps {
  claimId: string;
  onComplete: (output: unknown) => void;
  onError: (error: Error) => void;
}

/** Claim entity as returned by the API */
export interface Claim {
  id: string;
  title: string;
  description: string;
  status: RemediationStatus;
  remediationType?: RemediationType;
  remediationVersion?: number;
  createdAt: string;
  updatedAt: string;
}

/** Active remediation state */
export interface ActiveRemediation {
  claimId: string;
  type: RemediationType;
  version: number;
  status: RemediationStatus;
  payload: Record<string, unknown>;
  result?: Record<string, unknown>;
  startedAt: string;
  completedAt?: string;
}
