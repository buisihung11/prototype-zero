import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import {
  getClaims,
  getClaim,
  completeRemediation,
  startRemediation,
} from '../services/claims-api';
import type { RemediationType } from '@org/remediation-contract';

export const claimKeys = {
  lists: () => ['claims', 'list'] as const,
  list: (status?: string) => ['claims', 'list', status] as const,
  detail: (id: string) => ['claims', 'detail', id] as const,
};

export function useClaims(status?: string) {
  return useQuery({
    queryKey: claimKeys.list(status),
    queryFn: () => getClaims(status),
  });
}

export function useClaim(claimId: string | undefined) {
  return useQuery({
    queryKey: claimKeys.detail(claimId as string),
    queryFn: () => getClaim(claimId as string),
    enabled: !!claimId,
  });
}

export function useStartRemediation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      claimId,
      type,
      version,
      payload,
    }: {
      claimId: string;
      type: RemediationType;
      version: number;
      payload: Record<string, unknown>;
    }) => startRemediation(claimId, type, version, payload),
    onSuccess: (_, { claimId }) => {
      queryClient.invalidateQueries({ queryKey: claimKeys.detail(claimId) });
    },
  });
}

export function useCompleteRemediation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      claimId,
      output,
    }: {
      claimId: string;
      output: Record<string, unknown>;
    }) => completeRemediation(claimId, output),
    onSuccess: (_, { claimId }) => {
      queryClient.invalidateQueries({ queryKey: claimKeys.detail(claimId) });
    },
  });
}
