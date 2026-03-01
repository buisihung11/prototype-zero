import { Component, type ErrorInfo, type ReactNode } from "react";

/**
 * Custom error class to be thrown by remote modules when they detect
 * that the user lacks the necessary permission roles to view them.
 */
export class PermissionError extends Error {
	constructor(message: string) {
		super(message);
		this.name = "PermissionError";
	}
}

export interface RemediationErrorBoundaryProps {
	fallback?: ReactNode | ((error: Error) => ReactNode);
	onError?: (error: Error, errorInfo: ErrorInfo) => void;
	children: ReactNode;
}

interface State {
	hasError: boolean;
	error: Error | null;
}

/**
 * Error boundary specifically for remote remediation modules.
 * Catches render errors from remote components and prevents them
 * from crashing the WSM host shell.
 */
export class RemediationErrorBoundary extends Component<
	RemediationErrorBoundaryProps,
	State
> {
	constructor(props: RemediationErrorBoundaryProps) {
		super(props);
		this.state = { hasError: false, error: null };
	}

	static getDerivedStateFromError(error: Error): State {
		if (error.name === "PermissionError") {
			throw error;
		}
		return { hasError: true, error };
	}

	override componentDidCatch(error: Error, errorInfo: ErrorInfo): void {
		if (error.name === "PermissionError") {
			return;
		}
		console.error(
			"[RemediationErrorBoundary] Remote module crashed:",
			error,
			errorInfo,
		);
		this.props.onError?.(error, errorInfo);
	}

	reset = () => {
		this.setState({ hasError: false, error: null });
	};

	override render() {
		if (this.state.hasError && this.state.error) {
			if (typeof this.props.fallback === "function") {
				return this.props.fallback(this.state.error);
			}

			if (this.props.fallback) {
				return this.props.fallback;
			}

			return (
				<div className="p-4 border border-red-300 bg-red-50 text-red-800 rounded">
					<h3 className="font-bold mb-2">Remote Module Error</h3>
					<p className="text-sm mb-3">{this.state.error.message}</p>
					<button
						type="button"
						onClick={this.reset}
						className="px-3 py-1 text-sm bg-red-100 border border-red-300 rounded hover:bg-red-200"
					>
						Retry
					</button>
				</div>
			);
		}

		return this.props.children;
	}
}
