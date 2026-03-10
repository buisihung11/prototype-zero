import { useState, useCallback, useEffect, Suspense } from "react";
import { Link, useParams, useNavigate } from "react-router-dom"; // Force rebuild
import type { Claim, RemediationType } from "@org/remediation-contract";
import {
	ModuleInjection,
	RemediationErrorBoundary,
} from "@org/module-injection";
import { remediationRegistry } from "../app/registry";
import { Button } from "../components/ui/button";
import { StatusBadge } from "../components/ui/badge";
import { useClaim, useCompleteRemediation, useStartRemediation } from "../hooks/use-claims";

export function RemediationPage() {
	const { claimId } = useParams<{ claimId: string }>();
	const navigate = useNavigate();
	const [completed, setCompleted] = useState(false);
	const [moduleError, setModuleError] = useState<string | null>(null);

	const { data, isLoading } = useClaim(claimId);
	const { mutate: completeClaim } = useCompleteRemediation();
	const { mutate: beginRemediation } = useStartRemediation();

	const claim: Claim | null = data ?? null;
	const error = !isLoading && !claim ? "Claim not found" : moduleError;

	// Call startRemediation when claim data arrives and remediation hasn't been completed yet
	useEffect(() => {
		if (!claim || completed || !claimId) return;
		const remType = claim.remediationType as RemediationType | undefined;
		if (!remType || claim.remediationVersion === undefined) return;

		beginRemediation(
			{
				claimId,
				type: remType,
				version: claim.remediationVersion,
				payload: { claimId },
			},
			{
				onError: (err) =>
					console.warn("[RemediationPage] startRemediation failed (may already exist):", err),
			},
		);
	// eslint-disable-next-line react-hooks/exhaustive-deps
	}, [claim?.id, completed]);

	const handleComplete = useCallback(
		(result: unknown) => {
			console.log("[RemediationPage] Module completed:", result);

			if (claimId) {
				completeClaim(
					{ claimId, output: result as Record<string, unknown> },
					{ onError: (err) => console.warn("[RemediationPage] API persist failed:", err) },
				);
			}

			setCompleted(true);
		},
		[claimId, completeClaim],
	);

	const handleError = useCallback((err: Error) => {
		console.error("[RemediationPage] Module error:", err);
		setModuleError(err.message);
	}, []);

	if (isLoading) {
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
