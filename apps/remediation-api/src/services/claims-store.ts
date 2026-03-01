import type { Claim, ActiveRemediation, RemediationStatus } from '@org/remediation-contract';

export interface ClaimsStore {
  listClaims(status?: RemediationStatus): Promise<Claim[]>;
  getClaim(id: string): Promise<Claim | undefined>;
  updateClaim(id: string, updates: Partial<Claim>): Promise<Claim | undefined>;
  getRemediation(claimId: string): Promise<ActiveRemediation | undefined>;
  createRemediation(remediation: ActiveRemediation): Promise<ActiveRemediation>;
  updateRemediation(claimId: string, updates: Partial<ActiveRemediation>): Promise<ActiveRemediation | undefined>;
}

// Seed data
const seedClaims: Claim[] = [
  {
    id: 'CLM-001',
    title: 'Underpayment on policy #A-2024-1001',
    description: 'Customer was charged incorrect premium amount for Q3 2025',
    status: 'pending',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-25T10:30:00Z',
    updatedAt: '2026-02-25T10:30:00Z',
  },
  {
    id: 'CLM-002',
    title: 'Duplicate charge on claim #B-2024-3042',
    description: 'System processed payment twice during batch run',
    status: 'in-progress',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-20T14:00:00Z',
    updatedAt: '2026-02-27T09:15:00Z',
  },
  {
    id: 'CLM-003',
    title: 'Interest calculation error on loan #L-98765',
    description: 'Incorrect rate applied after rate change notification',
    status: 'completed',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-15T08:00:00Z',
    updatedAt: '2026-02-22T16:45:00Z',
  },
  {
    id: 'CLM-004',
    title: 'Failed refund for cancelled policy #C-2025-0400',
    description: 'Refund processing timed out during settlement',
    status: 'failed',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-18T11:20:00Z',
    updatedAt: '2026-02-19T07:00:00Z',
  },
];

/**
 * In-memory implementation of ClaimsStore.
 * Swap for Cosmos DB / Table Storage in production.
 */
export class InMemoryClaimsStore implements ClaimsStore {
  private claims = new Map<string, Claim>();
  private remediations = new Map<string, ActiveRemediation>();

  constructor() {
    for (const claim of seedClaims) {
      this.claims.set(claim.id, { ...claim });
    }
  }

  async listClaims(status?: RemediationStatus): Promise<Claim[]> {
    const all = Array.from(this.claims.values());
    if (!status) return all;
    return all.filter((c) => c.status === status);
  }

  async getClaim(id: string): Promise<Claim | undefined> {
    return this.claims.get(id);
  }

  async updateClaim(id: string, updates: Partial<Claim>): Promise<Claim | undefined> {
    const existing = this.claims.get(id);
    if (!existing) return undefined;
    const updated = { ...existing, ...updates, updatedAt: new Date().toISOString() };
    this.claims.set(id, updated);
    return updated;
  }

  async getRemediation(claimId: string): Promise<ActiveRemediation | undefined> {
    return this.remediations.get(claimId);
  }

  async createRemediation(remediation: ActiveRemediation): Promise<ActiveRemediation> {
    this.remediations.set(remediation.claimId, remediation);
    return remediation;
  }

  async updateRemediation(
    claimId: string,
    updates: Partial<ActiveRemediation>
  ): Promise<ActiveRemediation | undefined> {
    const existing = this.remediations.get(claimId);
    if (!existing) return undefined;
    const updated = { ...existing, ...updates };
    this.remediations.set(claimId, updated);
    return updated;
  }
}

// Singleton instance
export const store = new InMemoryClaimsStore();
