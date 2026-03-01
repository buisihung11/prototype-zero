import { z } from 'zod';
import { RemediationSchemas } from './schema-registry.js';
import type { RemediationPayload, RemediationType, RemediationVersion, RemediationOutput } from './types.js';

export function validateRemediation<T extends RemediationType, V extends RemediationVersion<T>>(
  payload: unknown,
  expectedType: T,
  expectedVersion: V
): RemediationPayload<T, V> {
  const schema = (RemediationSchemas as any)[expectedType]?.[expectedVersion]?.input;
  
  if (!schema) {
    throw new Error(`Schema not found for remediation type: ${expectedType}, version: ${String(expectedVersion)}`);
  }

  const baseSchema = z.object({
    type: z.literal(expectedType as string),
    version: z.literal(expectedVersion as number),
    payload: schema
  });

  return baseSchema.parse(payload) as RemediationPayload<T, V>;
}

export function validateModuleOutput<T extends RemediationType, V extends RemediationVersion<T>>(
  output: unknown,
  expectedType: T,
  expectedVersion: V
): RemediationOutput<T, V> {
  const schema = (RemediationSchemas as any)[expectedType]?.[expectedVersion]?.output;
  
  if (!schema) {
    throw new Error(`Output schema not found for remediation type: ${expectedType}, version: ${String(expectedVersion)}`);
  }

  return schema.parse(output) as RemediationOutput<T, V>;
}

/** Returns available versions for a given remediation type */
export function getAvailableVersions<T extends RemediationType>(
  type: T
): number[] {
  const schemas = (RemediationSchemas as any)[type];
  if (!schemas) return [];
  return Object.keys(schemas).map(Number).sort((a, b) => a - b);
}

/** Returns the latest version number for a given remediation type */
export function getLatestVersion<T extends RemediationType>(
  type: T
): number {
  const versions = getAvailableVersions(type);
  if (versions.length === 0) {
    throw new Error(`No versions found for remediation type: ${type}`);
  }
  return versions[versions.length - 1];
}

/** Returns all registered remediation type keys */
export function getRegisteredTypes(): RemediationType[] {
  return Object.keys(RemediationSchemas) as RemediationType[];
}
