import type { Claim, ActiveRemediation, RemediationType } from '@org/remediation-contract';

const API_BASE = process.env.NX_API_URL || 'http://localhost:7071/api';

async function request<T>(path: string, options?: RequestInit): Promise<T> {
  const res = await globalThis.fetch(`${API_BASE}${path}`, {
    headers: { 'Content-Type': 'application/json' },
    ...options,
  });
  if (!res.ok) {
    const body = await res.text().catch(() => '');
    throw new Error(`API error ${res.status}: ${body || res.statusText}`);
  }
  return res.json() as Promise<T>;
}

export function getClaims(status?: string): Promise<Claim[]> {
  const params = status ? `?status=${encodeURIComponent(status)}` : '';
  return request<Claim[]>(`/claims${params}`);
}

export function getClaim(claimId: string): Promise<Claim> {
  return request<Claim>(`/claims/${claimId}`);
}

export function createClaim(data: {
  title: string;
  description: string;
  remediationType?: string;
  remediationVersion?: number;
}): Promise<Claim> {
  return request<Claim>('/claims', {
    method: 'POST',
    body: JSON.stringify(data),
  });
}

export function getRemediation(claimId: string): Promise<ActiveRemediation | null> {
  return request<ActiveRemediation | null>(`/claims/${claimId}/remediation/status`);
}

export function startRemediation(
  claimId: string,
  type: RemediationType,
  version: number,
  payload: Record<string, unknown>
): Promise<ActiveRemediation> {
  return request<ActiveRemediation>(`/claims/${claimId}/remediation`, {
    method: 'POST',
    body: JSON.stringify({ type, version, payload }),
  });
}

export function completeRemediation(
  claimId: string,
  output: Record<string, unknown>
): Promise<ActiveRemediation> {
  return request<ActiveRemediation>(`/claims/${claimId}/remediation/complete`, {
    method: 'POST',
    body: JSON.stringify(output),
  });
}
