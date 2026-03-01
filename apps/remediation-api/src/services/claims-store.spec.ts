import { describe, it, expect, beforeEach } from 'vitest';
import { InMemoryClaimsStore } from './claims-store.js';

describe('InMemoryClaimsStore', () => {
  let store: InMemoryClaimsStore;

  beforeEach(() => {
    store = new InMemoryClaimsStore();
  });

  it('should list all seeded claims', async () => {
    const claims = await store.listClaims();
    expect(claims.length).toBe(4);
  });

  it('should filter claims by status', async () => {
    const pending = await store.listClaims('pending');
    expect(pending.length).toBe(1);
    expect(pending[0].id).toBe('CLM-001');
  });

  it('should get a claim by id', async () => {
    const claim = await store.getClaim('CLM-002');
    expect(claim).toBeDefined();
    expect(claim?.title).toContain('Duplicate charge');
  });

  it('should return undefined for non-existent claim', async () => {
    const claim = await store.getClaim('NOPE');
    expect(claim).toBeUndefined();
  });

  it('should update a claim', async () => {
    const updated = await store.updateClaim('CLM-001', { status: 'in-progress' });
    expect(updated?.status).toBe('in-progress');

    const fetched = await store.getClaim('CLM-001');
    expect(fetched?.status).toBe('in-progress');
  });

  it('should create and retrieve a remediation', async () => {
    const remediation = await store.createRemediation({
      claimId: 'CLM-001',
      type: 'payment-fix',
      version: 1,
      status: 'in-progress',
      payload: { claimId: 'CLM-001' },
      startedAt: new Date().toISOString(),
    });

    expect(remediation.claimId).toBe('CLM-001');
    const fetched = await store.getRemediation('CLM-001');
    expect(fetched?.type).toBe('payment-fix');
  });

  it('should update a remediation', async () => {
    await store.createRemediation({
      claimId: 'CLM-001',
      type: 'payment-fix',
      version: 1,
      status: 'in-progress',
      payload: { claimId: 'CLM-001' },
      startedAt: new Date().toISOString(),
    });

    const updated = await store.updateRemediation('CLM-001', {
      status: 'completed',
      result: { paymentReference: 'PAY-123' },
      completedAt: new Date().toISOString(),
    });

    expect(updated?.status).toBe('completed');
    expect(updated?.result).toEqual({ paymentReference: 'PAY-123' });
  });
});
