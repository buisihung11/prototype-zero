import * as React from 'react';
import { RemediationSchemas } from '@org/remediation-contract';

export type RemediationRegistryMap = {
  [K in keyof typeof RemediationSchemas]: React.LazyExoticComponent<React.ComponentType<any>>;
};

export const remediationRegistry: RemediationRegistryMap = {
  'payment-fix': React.lazy(() => import('payment_fix/Module')),
};
