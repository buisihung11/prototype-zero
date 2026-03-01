import type React from "react";
import { useState } from "react";
import { SafeRemoteWrapper, PermissionError } from "@org/module-injection";
import type { RemediationInput } from "@org/remediation-contract";

export interface PaymentFixModuleProps {
	type: "payment-fix";
	version: 1;
	payload: RemediationInput<"payment-fix", 1>;
	onComplete?: (output: { paymentReference: string }) => void;
	onError?: (error: Error) => void;
}

function PaymentFixForm({
	input,
	onComplete,
}: {
	input: RemediationInput<"payment-fix", 1>;
	onComplete: (output: { paymentReference: string }) => void;
}) {
	const [processing, setProcessing] = useState(false);
	const [adjustmentAmount, setAdjustmentAmount] = useState("");
	const [reason, setReason] = useState("underpayment");

  // Hardcode business logic for capability checks based on claimId to demonstrate permissions.
  if (input.claimId === 'CLM-002') {
    throw new PermissionError('You lack the '+"'financial.adjust'"+' role required to access Payment Fix Remediation.');
  }
  
  if (input.claimId === 'CLM-003') {
    throw new PermissionError('You lack the '+"'supervisor'"+' role required to approve High-Value processing.');
  }

	const handleSubmit = (e: React.FormEvent) => {
		e.preventDefault();
		setProcessing(true);

		// Simulate API call
		setTimeout(() => {
			const reference = `PAY-${Date.now().toString(36).toUpperCase()}`;
			onComplete({ paymentReference: reference });
		}, 1500);
	};

	return (
		<form onSubmit={handleSubmit} className="space-y-6">
			<div className="bg-blue-50 border border-blue-200 rounded-lg p-4">
				<h3 className="text-sm font-medium text-blue-800 mb-1">
					Claim Reference
				</h3>
				<p className="text-lg font-mono text-blue-900">{input.claimId}</p>
			</div>

			<div>
				<label
					htmlFor="reason"
					className="block text-sm font-medium text-gray-700 mb-1"
				>
					Remediation Reason
				</label>
				<select
					id="reason"
					value={reason}
					onChange={(e: React.ChangeEvent<HTMLSelectElement>) => setReason(e.target.value)}
					className="w-full rounded-md border border-gray-300 px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-blue-500 focus:border-transparent"
				>
					<option value="underpayment">Underpayment Correction</option>
					<option value="duplicate">Duplicate Charge Reversal</option>
					<option value="interest">Interest Recalculation</option>
					<option value="refund">Refund Processing</option>
				</select>
			</div>

			<div>
				<label
					htmlFor="amount"
					className="block text-sm font-medium text-gray-700 mb-1"
				>
					Adjustment Amount ($)
				</label>
				<input
					id="amount"
					type="number"
					step="0.01"
					min="0"
					value={adjustmentAmount}
					onChange={(e: React.ChangeEvent<HTMLInputElement>) => setAdjustmentAmount(e.target.value)}
					placeholder="0.00"
					className="w-full rounded-md border border-gray-300 px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-blue-500 focus:border-transparent"
					required
				/>
			</div>

			<div className="flex gap-3 pt-2">
				<button
					type="submit"
					disabled={processing || !adjustmentAmount}
					className="flex-1 px-4 py-2 bg-blue-600 text-white rounded-md font-medium text-sm hover:bg-blue-700 disabled:opacity-50 disabled:cursor-not-allowed transition-colors"
				>
					{processing ? "Processing..." : "Process Payment Fix"}
				</button>
			</div>
		</form>
	);
}

export function App(props: PaymentFixModuleProps) {
	const rawEnvelope = {
		type: props.type,
		version: props.version,
		payload: props.payload,
	};

	return (
		<SafeRemoteWrapper
			remediationType="payment-fix"
			version={1}
			rawInput={rawEnvelope}
			onSuccess={(output) => props.onComplete?.(output)}
			onError={(error) => props.onError?.(error)}
		>
			{({ input, onComplete }) => (
				<PaymentFixForm input={input} onComplete={onComplete} />
			)}
		</SafeRemoteWrapper>
	);
}

export default App;
