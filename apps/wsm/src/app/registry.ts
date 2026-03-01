import * as React from 'react';
import type { RemoteModuleHostProps, RemediationSchemas } from '@org/remediation-contract';

export type RemediationRegistryMap = {
  [K in keyof typeof RemediationSchemas]: React.LazyExoticComponent<React.ComponentType<RemoteModuleHostProps>>;
};

export const remediationRegistry: RemediationRegistryMap = {
  'payment-fix': React.lazy(() => import('payment_fix/Module')),
  'classification': React.lazy(() => import('classification/Module')),
};
