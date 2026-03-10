import { useState } from "react";
import { Link } from "react-router-dom";
import type { Claim } from "@org/remediation-contract";
import { StatusBadge } from "../components/ui/badge";
import { Button } from "../components/ui/button";
import {
	Card,
	CardContent,
	CardHeader,
	CardTitle,
} from "../components/ui/card";
import { useClaims } from "../hooks/use-claims";

type StatusFilter = "all" | "pending" | "in-progress" | "completed" | "failed";

// Mock data for development when API is not available
const MOCK_CLAIMS: Claim[] = [
	{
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
	{
		id: "CLM-002",
		title: "Unauthorized Adjustment (Missing Role)",
		description: "Simulates a user missing the 'financial.adjust' role.",
		status: "pending",
		remediationType: "payment-fix",
		remediationVersion: 1,
		createdAt: "2026-02-20T14:00:00Z",
		updatedAt: "2026-02-27T09:15:00Z",
	},
	{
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
	{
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
];

const statusFilters: { value: StatusFilter; label: string }[] = [
	{ value: "all", label: "All" },
	{ value: "pending", label: "Pending" },
	{ value: "in-progress", label: "In Progress" },
	{ value: "completed", label: "Completed" },
	{ value: "failed", label: "Failed" },
];

export function ClaimsListPage() {
	const [filter, setFilter] = useState<StatusFilter>("all");

	const apiStatus = filter === "all" ? undefined : filter;
	const { data, isLoading, isError } = useClaims(apiStatus);

	const claims: Claim[] = data ?? (
		filter === "all"
			? MOCK_CLAIMS
			: MOCK_CLAIMS.filter((c) => c.status === filter)
	);

	return (
		<div>
			<div className="flex items-center justify-between mb-6">
				<div>
					<h1 className="text-2xl font-bold text-gray-900">Claims</h1>
					<p className="text-sm text-gray-500 mt-1">
						Manage and remediate claims across your portfolio
					</p>
				</div>
			</div>

{isError && (
			<div className="mb-4 px-4 py-2 bg-yellow-50 border border-yellow-200 rounded-md text-sm text-yellow-800">
				API unavailable — showing mock data
				</div>
			)}

			{/* Filters */}
			<div className="flex gap-2 mb-6">
				{statusFilters.map((sf) => (
					<Button
						key={sf.value}
						variant={filter === sf.value ? "default" : "outline"}
						size="sm"
						onClick={() => setFilter(sf.value)}
					>
						{sf.label}
					</Button>
				))}
			</div>

			{/* Claims Table */}
			<Card>
				<CardHeader>
					<CardTitle>
						{claims.length} claim
						{claims.length !== 1 ? "s" : ""}
					</CardTitle>
				</CardHeader>
				<CardContent>
					{isLoading ? (
						<div className="text-center py-8 text-gray-500">Loading...</div>
					) : claims.length === 0 ? (
						<div className="text-center py-8 text-gray-500">
							No claims found.
						</div>
					) : (
						<div className="overflow-x-auto">
							<table className="min-w-full divide-y divide-gray-200">
								<thead>
									<tr>
										<th className="px-4 py-3 text-left text-xs font-medium text-gray-500 uppercase tracking-wider">
											ID
										</th>
										<th className="px-4 py-3 text-left text-xs font-medium text-gray-500 uppercase tracking-wider">
											Title
										</th>
										<th className="px-4 py-3 text-left text-xs font-medium text-gray-500 uppercase tracking-wider">
											Status
										</th>
										<th className="px-4 py-3 text-left text-xs font-medium text-gray-500 uppercase tracking-wider">
											Type
										</th>
										<th className="px-4 py-3 text-left text-xs font-medium text-gray-500 uppercase tracking-wider">
											Updated
										</th>
										<th className="px-4 py-3 text-right text-xs font-medium text-gray-500 uppercase tracking-wider">
											Actions
										</th>
									</tr>
								</thead>
								<tbody className="divide-y divide-gray-200">
								{claims.map((claim) => (
										<tr
											key={claim.id}
											className="hover:bg-gray-50 transition-colors"
										>
											<td className="px-4 py-4 text-sm font-mono text-gray-600">
												{claim.id}
											</td>
											<td className="px-4 py-4">
												<Link
													to={`/claims/${claim.id}`}
													className="text-sm font-medium text-blue-600 hover:text-blue-800 hover:underline"
												>
													{claim.title}
												</Link>
											</td>
											<td className="px-4 py-4">
												<StatusBadge status={claim.status} />
											</td>
											<td className="px-4 py-4 text-sm text-gray-600">
												{claim.remediationType || "—"}
											</td>
											<td className="px-4 py-4 text-sm text-gray-500">
												{new Date(claim.updatedAt).toLocaleDateString()}
											</td>
											<td className="px-4 py-4 text-right">
												<Link to={`/claims/${claim.id}`}>
													<Button variant="ghost" size="sm">
														View
													</Button>
												</Link>
											</td>
										</tr>
									))}
								</tbody>
							</table>
						</div>
					)}
				</CardContent>
			</Card>
		</div>
	);
}
