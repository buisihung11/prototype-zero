import { useEffect, useState } from 'react';
import { Link, useParams, useNavigate } from 'react-router-dom';
import type { Claim } from '@org/remediation-contract';
import { StatusBadge } from '../components/ui/badge';
import { Button } from '../components/ui/button';
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from '../components/ui/card';
import { getClaim } from '../services/claims-api';

// Mock data fallback
const MOCK_CLAIMS: Record<string, Claim> = {
  'CLM-001': {
    id: 'CLM-001',
    title: 'Underpayment on policy #A-2024-1001',
    description: 'Customer was charged incorrect premium amount for Q3 2025. The system applied the old rate instead of the updated rate from the July adjustment.',
    status: 'pending',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-25T10:30:00Z',
    updatedAt: '2026-02-25T10:30:00Z',
  },
  'CLM-002': {
    id: 'CLM-002',
    title: 'Duplicate charge on claim #B-2024-3042',
    description: 'System processed payment twice during batch run. Customer account shows double deduction.',
    status: 'in-progress',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-20T14:00:00Z',
    updatedAt: '2026-02-27T09:15:00Z',
  },
  'CLM-003': {
    id: 'CLM-003',
    title: 'Interest calculation error on loan #L-98765',
    description: 'Incorrect rate applied after rate change notification.',
    status: 'completed',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-15T08:00:00Z',
    updatedAt: '2026-02-22T16:45:00Z',
  },
  'CLM-004': {
    id: 'CLM-004',
    title: 'Failed refund for cancelled policy #C-2025-0400',
    description: 'Refund processing timed out during settlement.',
    status: 'failed',
    remediationType: 'payment-fix',
    remediationVersion: 1,
    createdAt: '2026-02-18T11:20:00Z',
    updatedAt: '2026-02-19T07:00:00Z',
  },
};

export function ClaimDetailPage() {
  const { claimId } = useParams<{ claimId: string }>();
  const navigate = useNavigate();
  const [claim, setClaim] = useState<Claim | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!claimId) return;
    let cancelled = false;

    getClaim(claimId)
      .then((data) => {
        if (!cancelled) {
          setClaim(data);
          setError(null);
        }
      })
      .catch(() => {
        if (!cancelled) {
          // Fallback to mock
          const mock = MOCK_CLAIMS[claimId];
          if (mock) {
            setClaim(mock);
            setError(null);
          } else {
            setError('Claim not found');
          }
        }
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [claimId]);

  if (loading) {
    return <div className="text-center py-12 text-gray-500">Loading claim...</div>;
  }

  if (error || !claim) {
    return (
      <div className="text-center py-12">
        <p className="text-red-500 mb-4">{error || 'Claim not found'}</p>
        <Button variant="outline" onClick={() => navigate('/claims')}>
          Back to Claims
        </Button>
      </div>
    );
  }

  const canRemediate = claim.status === 'pending' || claim.status === 'failed';

  return (
    <div>
      {/* Breadcrumb */}
      <nav className="flex items-center gap-2 text-sm text-gray-500 mb-6">
        <Link to="/claims" className="hover:text-gray-700">
          Claims
        </Link>
        <span>/</span>
        <span className="text-gray-900">{claim.id}</span>
      </nav>

      {/* Header */}
      <div className="flex items-start justify-between mb-6">
        <div>
          <div className="flex items-center gap-3 mb-2">
            <h1 className="text-2xl font-bold text-gray-900">{claim.title}</h1>
            <StatusBadge status={claim.status} />
          </div>
          <p className="text-gray-600">{claim.description}</p>
        </div>
        {canRemediate && claim.remediationType && (
          <Button onClick={() => navigate(`/claims/${claim.id}/remediation`)}>
            Start Remediation
          </Button>
        )}
      </div>

      {/* Details */}
      <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
        <Card>
          <CardHeader>
            <CardTitle>Claim Details</CardTitle>
          </CardHeader>
          <CardContent>
            <dl className="space-y-4">
              <div>
                <dt className="text-sm font-medium text-gray-500">Claim ID</dt>
                <dd className="text-sm text-gray-900 font-mono">{claim.id}</dd>
              </div>
              <div>
                <dt className="text-sm font-medium text-gray-500">Created</dt>
                <dd className="text-sm text-gray-900">
                  {new Date(claim.createdAt).toLocaleString()}
                </dd>
              </div>
              <div>
                <dt className="text-sm font-medium text-gray-500">Last Updated</dt>
                <dd className="text-sm text-gray-900">
                  {new Date(claim.updatedAt).toLocaleString()}
                </dd>
              </div>
            </dl>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Remediation</CardTitle>
            <CardDescription>
              {claim.remediationType
                ? `Type: ${claim.remediationType} (v${claim.remediationVersion})`
                : 'No remediation type assigned'}
            </CardDescription>
          </CardHeader>
          <CardContent>
            {claim.status === 'completed' ? (
              <div className="p-3 bg-green-50 border border-green-200 rounded text-sm text-green-800">
                Remediation completed successfully.
              </div>
            ) : claim.status === 'in-progress' ? (
              <div className="p-3 bg-yellow-50 border border-yellow-200 rounded text-sm text-yellow-800">
                Remediation is in progress.
                <div className="mt-2">
                  <Button
                    size="sm"
                    onClick={() => navigate(`/claims/${claim.id}/remediation`)}
                  >
                    Continue Remediation
                  </Button>
                </div>
              </div>
            ) : claim.status === 'failed' ? (
              <div className="p-3 bg-red-50 border border-red-200 rounded text-sm text-red-800">
                Previous remediation attempt failed.
                <div className="mt-2">
                  <Button
                    size="sm"
                    onClick={() => navigate(`/claims/${claim.id}/remediation`)}
                  >
                    Retry Remediation
                  </Button>
                </div>
              </div>
            ) : (
              <div className="p-3 bg-gray-50 border border-gray-200 rounded text-sm text-gray-600">
                Ready for remediation.
              </div>
            )}
          </CardContent>
        </Card>
      </div>
    </div>
  );
}
