import { useEffect, useState, useCallback, Suspense } from "react";
import { Link, useParams, useNavigate } from "react-router-dom"; // Force rebuild
import type { Claim, RemediationType } from "@org/remediation-contract";
import {
	ModuleInjection,
	RemediationErrorBoundary,
} from "@org/module-injection";
import { remediationRegistry } from "../app/registry";
import { Button } from "../components/ui/button";
import { StatusBadge } from "../components/ui/badge";
import { getClaim, completeRemediation } from "../services/claims-api";

// Mock data fallback
const MOCK_CLAIMS: Record<string, Claim> = {
	"CLM-001": {
		id: "CLM-001",
		title: "Standard Payment Adjustment (Permitted)",
		description:
			"User has all necessary permissions to execute this remediation.",
		status: "pending",
		remediationType: "payment-fix",
		remediationVersion: 1,
		createdAt: "2026-02-25T10:30:00Z",
		updatedAt: "2026-02-25T10:30:00Z",
	},
	"CLM-002": {
		id: "CLM-002",
		title: "Unauthorized Adjustment (Missing Role)",
		description: "Simulates a user missing the 'financial.adjust' role.",
		status: "pending",
		remediationType: "payment-fix",
		remediationVersion: 1,
		createdAt: "2026-02-20T14:00:00Z",
		updatedAt: "2026-02-27T09:15:00Z",
	},
	"CLM-003": {
		id: "CLM-003",
		title: "High-Value Refund (Missing Supervisor Role)",
		description:
			"Simulates a user without high-value supervisor approval rights.",
		status: "pending",
		remediationType: "payment-fix",
		remediationVersion: 1,
		createdAt: "2026-02-15T08:00:00Z",
		updatedAt: "2026-02-22T16:45:00Z",
	},
	"CLM-004": {
		id: "CLM-004",
		title: "Unclassified Claim (Requires Routing)",
		description:
			"Claim requires manual taxonomy classification before processing.",
		status: "pending",
		remediationType: "classification",
		remediationVersion: 1,
		createdAt: "2026-03-01T10:00:00Z",
		updatedAt: "2026-03-01T10:00:00Z",
	},
};

export function RemediationPage() {
	const { claimId } = useParams<{ claimId: string }>();
	const navigate = useNavigate();
	const [claim, setClaim] = useState<Claim | null>(null);
	const [loading, setLoading] = useState(true);
	const [completed, setCompleted] = useState(false);
	const [error, setError] = useState<string | null>(null);

	useEffect(() => {
		if (!claimId) return;
		let cancelled = false;

		getClaim(claimId)
			.then((data) => {
				if (!cancelled) setClaim(data);
			})
			.catch(() => {
				if (!cancelled) {
					const mock = MOCK_CLAIMS[claimId];
					if (mock) setClaim(mock);
					else setError("Claim not found");
				}
			})
			.finally(() => {
				if (!cancelled) setLoading(false);
			});

		return () => {
			cancelled = true;
		};
	}, [claimId]);

	const handleComplete = useCallback(
		(result: unknown) => {
			console.log("[RemediationPage] Module completed:", result);

			// Try to persist via API
			if (claimId) {
				completeRemediation(claimId, result as Record<string, unknown>).catch(
					(err) => console.warn("[RemediationPage] API persist failed:", err),
				);
			}

			setCompleted(true);
		},
		[claimId],
	);

	const handleError = useCallback((err: Error) => {
		console.error("[RemediationPage] Module error:", err);
		setError(err.message);
	}, []);

	if (loading) {
		return <div className="text-center py-12 text-gray-500">Loading...</div>;
	}

	if (error || !claim) {
		return (
			<div className="text-center py-12">
				<p className="text-red-500 mb-4">{error || "Claim not found"}</p>
				<Button variant="outline" onClick={() => navigate("/claims")}>
					Back to Claims
				</Button>
			</div>
		);
	}

	const remType = claim.remediationType as RemediationType | undefined;
	if (!remType || !(remType in remediationRegistry)) {
		return (
			<div className="text-center py-12">
				<p className="text-red-500 mb-4">
					No remediation module registered for type:{" "}
					{claim.remediationType || "none"}
				</p>
				<Button
					variant="outline"
					onClick={() => navigate(`/claims/${claimId}`)}
				>
					Back to Claim
				</Button>
			</div>
		);
	}

	if (completed) {
		return (
			<div className="max-w-lg mx-auto text-center py-12">
				<div className="mb-4 text-5xl">✓</div>
				<h2 className="text-xl font-bold text-gray-900 mb-2">
					Remediation Completed
				</h2>
				<p className="text-gray-500 mb-6">
					The {remType} remediation for {claim.id} has been processed
					successfully.
				</p>
				<div className="flex gap-3 justify-center">
					<Button
						variant="outline"
						onClick={() => navigate(`/claims/${claimId}`)}
					>
						View Claim
					</Button>
					<Button onClick={() => navigate("/claims")}>Back to Claims</Button>
				</div>
			</div>
		);
	}

	const RemoteComponent = remediationRegistry[remType];

	return (
		<div>
			{/* Breadcrumb */}
			<nav className="flex items-center gap-2 text-sm text-gray-500 mb-6">
				<Link to="/claims" className="hover:text-gray-700">
					Claims
				</Link>
				<span>/</span>
				<Link to={`/claims/${claimId}`} className="hover:text-gray-700">
					{claim.id}
				</Link>
				<span>/</span>
				<span className="text-gray-900">Remediation</span>
			</nav>

			<ModuleInjection>
				<ModuleInjection.Header
					title={`Remediation: ${remType}`}
					description={`Claim ${claim.id} — ${claim.title}`}
				>
					<div className="mt-2">
						<StatusBadge status={claim.status} />
					</div>
				</ModuleInjection.Header>

				<ModuleInjection.PermissionGate>
					<ModuleInjection.Body>
						<RemediationErrorBoundary
							onError={(err) => handleError(err)}
							fallback={(err) => (
								<div className="p-4 border border-red-300 bg-red-50 text-red-800 rounded">
									<h3 className="font-bold mb-2">Remote Module Error</h3>
									<p className="text-sm">{err.message}</p>
								</div>
							)}
						>
							<Suspense
								fallback={
									<div className="flex items-center justify-center py-12">
										<div className="animate-pulse text-gray-500">
											Loading remediation module...
										</div>
									</div>
								}
							>
								<RemoteComponent
									claimId={claim.id}
									onComplete={handleComplete}
									onError={handleError}
								/>
							</Suspense>
						</RemediationErrorBoundary>
					</ModuleInjection.Body>
				</ModuleInjection.PermissionGate>

				<ModuleInjection.Footer>
					<Button
						variant="outline"
						onClick={() => navigate(`/claims/${claimId}`)}
					>
						Cancel
					</Button>
				</ModuleInjection.Footer>
			</ModuleInjection>
		</div>
	);
}
