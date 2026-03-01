import { validateRemediation, validateModuleOutput } from './validators.js';
import { RemediationPayload } from './types.js';

describe('Remediation schemas and validators', () => {
  describe('validateRemediation', () => {
    it('should validate typical valid input', () => {
      const payload: RemediationPayload<"payment-fix", 1> = {
        type: "payment-fix",
        version: 1,
        payload: {
          claimId: "clm_12345"
        }
      };

      expect(() => validateRemediation(payload, "payment-fix", 1)).not.toThrow();
    });

    it('should throw Error if payload structure is invalid', () => {
      const invalidPayload = {
        type: "payment-fix",
        version: 1,
        payload: {
          wrongKey: "clm_12345"
        }
      };

      expect(() => validateRemediation(invalidPayload, "payment-fix", 1)).toThrow(/invalid_type/);
    });

    it('should throw Error if schema version does not exist', () => {
      const payload = {
        type: "payment-fix",
        version: 999,
        payload: {
          claimId: "clm_12345"
        }
      };

      expect(() => validateRemediation(payload, "payment-fix", 999 as any)).toThrow(/Schema not found/);
    });
  });

  describe('validateModuleOutput', () => {
    it('should validate valid output', () => {
      const output = {
        paymentReference: "ref_09876"
      };

      expect(() => validateModuleOutput(output, "payment-fix", 1)).not.toThrow();
    });

    it('should throw on invalid output', () => {
      const invalidOutput = {
        unrelated: "data"
      };

      expect(() => validateModuleOutput(invalidOutput, "payment-fix", 1)).toThrow(/invalid_type/);
    });
  });
});
