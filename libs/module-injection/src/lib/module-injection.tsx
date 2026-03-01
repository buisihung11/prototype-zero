import { Component, type ErrorInfo, type ReactNode } from "react";
import { PermissionError } from "./error-boundary";

// ---------------------------------------------------------------------------
// Compound Components
// ---------------------------------------------------------------------------

export interface ModuleInjectionProps {
	children: ReactNode;
}

export function ModuleInjection({ children }: ModuleInjectionProps) {
	return (
		<div className="module-injection-shell relative border-2 border-dashed border-indigo-200 bg-indigo-50/10 rounded-xl p-6">
			<div className="absolute -top-3 left-4 bg-indigo-100 text-indigo-800 text-xs font-bold px-2 py-1 rounded shadow-sm border border-indigo-200">
				Remote Module Proxy
			</div>
			{children}
		</div>
	);
}

// --- Header ---
export interface HeaderProps {
	title: string;
	description?: string;
	children?: ReactNode;
}

ModuleInjection.Header = function Header({
	title,
	description,
	children,
}: HeaderProps) {
	return (
		<header className="module-injection-header pb-4 border-b mb-4">
			<h2 className="text-xl font-semibold">{title}</h2>
			{description && <p className="text-sm text-gray-500">{description}</p>}
			{children}
		</header>
	);
};

// --- PermissionDenied (Default Fallback UI) ---
export function PermissionDenied({ children }: { children: ReactNode }) {
	return (
		<div className="p-6 text-red-700 bg-red-50 border border-red-200 rounded-lg">
			{children}
		</div>
	);
}

PermissionDenied.Icon = function PermissionDeniedIcon() {
	return <span className="text-2xl mr-2">🚫</span>;
};

PermissionDenied.Title = function PermissionDeniedTitle({
	children,
}: {
	children: ReactNode;
}) {
	return (
		<h3 className="text-lg font-bold flex items-center mb-2">{children}</h3>
	);
};

PermissionDenied.Message = function PermissionDeniedMessage({
	children,
}: {
	children: ReactNode;
}) {
	return <p className="text-sm mb-4">{children}</p>;
};

PermissionDenied.Action = function PermissionDeniedAction({
	onClick,
	children,
}: {
	onClick?: () => void;
	children: ReactNode;
}) {
	return (
		<button
			type="button"
			onClick={onClick}
			className="px-4 py-2 bg-red-600 text-white rounded hover:bg-red-700 font-medium text-sm transition-colors cursor-pointer"
		>
			{children}
		</button>
	);
};

// --- PermissionGate ---
export interface PermissionGateProps {
	fallback?: ReactNode;
	children: ReactNode;
}

/**
 * Gatekeeper component. Catches PermissionError thrown by remote modules
 * and renders a fallback UI instead of crashing the host.
 */
interface PermissionGateState {
	hasPermissionError: boolean;
	errorMessage: string | null;
}

export class PermissionGate extends Component<
	PermissionGateProps,
	PermissionGateState
> {
	constructor(props: PermissionGateProps) {
		super(props);
		this.state = { hasPermissionError: false, errorMessage: null };
	}

	static getDerivedStateFromError(error: Error): PermissionGateState | null {
		if (error instanceof PermissionError) {
			return { hasPermissionError: true, errorMessage: error.message };
		}
		// If it's not a PermissionError, don't handle it here.
		// It will bubble up to RemediationErrorBoundary.
		return null;
	}

	override componentDidCatch(error: Error, _errorInfo: ErrorInfo) {
		// eslint-disable-line @typescript-eslint/no-unused-vars
		if (!(error instanceof PermissionError)) {
			// Re-throw if it's not an intentional permission denial
			throw error;
		}
	}

	override render() {
		if (this.state.hasPermissionError) {
			if (this.props.fallback) {
				return this.props.fallback;
			}
			return (
				<PermissionDenied>
					<PermissionDenied.Title>
						<PermissionDenied.Icon />
						Permission Denied
					</PermissionDenied.Title>
					<PermissionDenied.Message>
						{this.state.errorMessage ||
							"You do not have permission to access this module."}
					</PermissionDenied.Message>
					<PermissionDenied.Action
						onClick={() => console.log("Redirecting to login service...")}
					>
						Login with another account
					</PermissionDenied.Action>
				</PermissionDenied>
			);
		}

		return this.props.children;
	}
}

ModuleInjection.PermissionGate = PermissionGate;

// --- Body ---
export interface BodyProps {
	children: ReactNode;
}

ModuleInjection.Body = function Body({ children }: BodyProps) {
	// We can enforce that Body is only rendered if permitted by also checking context here,
	// but explicitly wrapping it in PermissionGate is the intended pattern for the consumer.
	return <main className="module-injection-body py-4">{children}</main>;
};

// --- Footer ---
export interface FooterProps {
	children: ReactNode;
}

ModuleInjection.Footer = function Footer({ children }: FooterProps) {
	return (
		<footer className="module-injection-footer pt-4 border-t mt-4 flex justify-end gap-2">
			{children}
		</footer>
	);
};
