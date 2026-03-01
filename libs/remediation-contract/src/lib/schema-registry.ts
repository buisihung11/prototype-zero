import { z } from 'zod';

export const RemediationStatusEnum = z.enum([
  'pending',
  'in-progress',
  'completed',
  'failed',
]);

export const RemediationSchemas = {
  'payment-fix': {
    1: {
      input: z.object({
        claimId: z.string(),
      }),
      output: z.object({
        paymentReference: z.string(),
      }),
    },
  },
  'classification': {
    1: {
      input: z.object({
        claimId: z.string(),
      }),
      output: z.object({
        selectedCategory: z.string(),
        confidence: z.number().min(0).max(100).optional(),
        rationale: z.string().optional(),
      }),
    },
  },
} as const;

export const RemediationEnvelopeSchema = z.object({
  type: z.string(),
  version: z.number().int().positive(),
  payload: z.record(z.string(), z.unknown()),
  status: RemediationStatusEnum.optional(),
});
