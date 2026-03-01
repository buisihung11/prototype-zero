import { app, type HttpRequest, type HttpResponseInit, type InvocationContext } from '@azure/functions';
import {
  validateRemediation,
  validateModuleOutput,
  getAvailableVersions,
} from '@org/remediation-contract';
import type { RemediationType, ActiveRemediation } from '@org/remediation-contract';
import { store } from '../services/claims-store.js';

async function startRemediation(
  request: HttpRequest,
  context: InvocationContext
): Promise<HttpResponseInit> {
  const claimId = request.params.claimId;
  if (!claimId) {
    return { status: 400, jsonBody: { error: 'Missing claimId parameter' } };
  }

  const claim = await store.getClaim(claimId);
  if (!claim) {
    return { status: 404, jsonBody: { error: `Claim ${claimId} not found` } };
  }

  // Only allow starting remediation on pending or failed claims
  if (claim.status !== 'pending' && claim.status !== 'failed') {
    return {
      status: 409,
      jsonBody: { error: `Cannot start remediation on claim with status: ${claim.status}` },
    };
  }

  let body: unknown;
  try {
    body = await request.json();
  } catch {
    return { status: 400, jsonBody: { error: 'Invalid JSON body' } };
  }

  const { type, version, payload } = body as { type?: string; version?: number; payload?: unknown };

  if (!type || version === undefined) {
    return { status: 400, jsonBody: { error: 'Missing required fields: type, version' } };
  }

  // Validate version exists
  const availableVersions = getAvailableVersions(type as RemediationType);
  if (!availableVersions.includes(version)) {
    return {
      status: 400,
      jsonBody: {
        error: `Invalid version ${version} for type ${type}. Available: [${availableVersions.join(', ')}]`,
      },
    };
  }

  // Validate full remediation payload using contract
  try {
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    validateRemediation({ type, version, payload }, type as RemediationType, version as any);
  } catch (err) {
    const message = err instanceof Error ? err.message : 'Validation failed';
    context.log(`Remediation validation failed for ${claimId}:`, message);
    return { status: 400, jsonBody: { error: `Payload validation failed: ${message}` } };
  }

  // Create remediation record
  const remediation: ActiveRemediation = {
    claimId,
    type: type as RemediationType,
    version,
    status: 'in-progress',
    payload: (payload as Record<string, unknown>) || {},
    startedAt: new Date().toISOString(),
  };

  await store.createRemediation(remediation);
  await store.updateClaim(claimId, { status: 'in-progress' });

  context.log(`Remediation started for claim ${claimId}: type=${type}, version=${version}`);
  return { status: 201, jsonBody: remediation };
}

async function completeRemediation(
  request: HttpRequest,
  context: InvocationContext
): Promise<HttpResponseInit> {
  const claimId = request.params.claimId;
  if (!claimId) {
    return { status: 400, jsonBody: { error: 'Missing claimId parameter' } };
  }

  const remediation = await store.getRemediation(claimId);
  if (!remediation) {
    return { status: 404, jsonBody: { error: `No active remediation for claim ${claimId}` } };
  }

  if (remediation.status !== 'in-progress') {
    return {
      status: 409,
      jsonBody: { error: `Remediation is not in-progress, current status: ${remediation.status}` },
    };
  }

  let output: unknown;
  try {
    output = await request.json();
  } catch {
    return { status: 400, jsonBody: { error: 'Invalid JSON body' } };
  }

  // Re-validate module output server-side (never trust frontend)
  try {
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    validateModuleOutput(output, remediation.type, remediation.version as any);
  } catch (err) {
    const message = err instanceof Error ? err.message : 'Validation failed';
    context.log(`Output validation failed for ${claimId}:`, message);
    return { status: 400, jsonBody: { error: `Output validation failed: ${message}` } };
  }

  // Update remediation and claim
  const now = new Date().toISOString();
  const updated = await store.updateRemediation(claimId, {
    status: 'completed',
    result: output as Record<string, unknown>,
    completedAt: now,
  });
  await store.updateClaim(claimId, { status: 'completed' });

  context.log(`Remediation completed for claim ${claimId}`);
  return { jsonBody: updated };
}

async function getRemediationStatus(
  request: HttpRequest,
  _context: InvocationContext // eslint-disable-line @typescript-eslint/no-unused-vars
): Promise<HttpResponseInit> {
  const claimId = request.params.claimId;
  if (!claimId) {
    return { status: 400, jsonBody: { error: 'Missing claimId parameter' } };
  }

  const remediation = await store.getRemediation(claimId);
  if (!remediation) {
    return { jsonBody: null };
  }

  return { jsonBody: remediation };
}

app.http('startRemediation', {
  methods: ['POST'],
  authLevel: 'anonymous',
  route: 'claims/{claimId}/remediation',
  handler: startRemediation,
});

app.http('completeRemediation', {
  methods: ['POST'],
  authLevel: 'anonymous',
  route: 'claims/{claimId}/remediation/complete',
  handler: completeRemediation,
});

app.http('getRemediationStatus', {
  methods: ['GET'],
  authLevel: 'anonymous',
  route: 'claims/{claimId}/remediation/status',
  handler: getRemediationStatus,
});
