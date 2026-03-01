import { app, type HttpRequest, type HttpResponseInit, type InvocationContext } from '@azure/functions';
import { store } from '../services/claims-store.js';
import type { RemediationStatus } from '@org/remediation-contract';

async function getClaims(request: HttpRequest, _context: InvocationContext): Promise<HttpResponseInit> { // eslint-disable-line @typescript-eslint/no-unused-vars
  const status = request.query.get('status') as RemediationStatus | null;
  const claims = await store.listClaims(status || undefined);
  return { jsonBody: claims };
}

async function getClaim(request: HttpRequest, _context: InvocationContext): Promise<HttpResponseInit> { // eslint-disable-line @typescript-eslint/no-unused-vars
  const claimId = request.params.claimId;
  if (!claimId) {
    return { status: 400, jsonBody: { error: 'Missing claimId parameter' } };
  }

  const claim = await store.getClaim(claimId);
  if (!claim) {
    return { status: 404, jsonBody: { error: `Claim ${claimId} not found` } };
  }

  return { jsonBody: claim };
}

app.http('getClaims', {
  methods: ['GET'],
  authLevel: 'anonymous',
  route: 'claims',
  handler: getClaims,
});

app.http('getClaim', {
  methods: ['GET'],
  authLevel: 'anonymous',
  route: 'claims/{claimId}',
  handler: getClaim,
});
