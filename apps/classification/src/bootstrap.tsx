import { StrictMode } from "react";
import * as ReactDOM from "react-dom/client";
import App from "./app/app";
import "./styles.css";

const root = ReactDOM.createRoot(
	document.getElementById("root") as HTMLElement,
);

const MOCK_PROPS = {
	claimId: "CLM-DEV-001",
	onComplete: (res: unknown) => console.log("Mock Complete:", res),
	onError: (err: Error) => console.error("Mock Error:", err),
};

root.render(
	<StrictMode>
		<App {...MOCK_PROPS} />
	</StrictMode>,
);
