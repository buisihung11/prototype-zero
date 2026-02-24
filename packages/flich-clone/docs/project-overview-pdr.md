# flich-clone — Project Overview & Product Design Record (PDR)

## Product Overview

**flich-clone** is a prototype ride-hailing backend that replicates the core booking and status-check flows of services like Uber/Lyft. It is built to demonstrate the **Microsoft Agents AI + Azure Durable Functions** multi-agent orchestration pattern on Azure.

The project is a proof-of-concept showing how specialized AI agents — each with a focused system prompt — can be composed into reliable, stateful workflows using Durable Functions orchestrations, without managing persistent state manually.

---

## Goals

| Goal | Description |
|---|---|
| Multi-agent orchestration demo | Show how 5 purpose-built `AIAgent` instances can collaborate inside a Durable Functions workflow |
| Ride-hailing domain simulation | Implement realistic booking (intent routing → extraction → fan-out pricing + driver match) and status check flows |
| Passwordless Azure deployment | Demonstrate `DefaultAzureCredential` + user-assigned managed identity throughout every Azure service |
| Developer experience | Provide a local dev experience via Azurite emulation and a one-command `azd up` cloud deployment |

---

## Non-Goals

- No real driver/rider database — all driver and fare data is AI-simulated
- No authentication/authorization layer for API callers
- No event-driven triggers (e.g., HTTP endpoints are not explicitly defined in the current codebase)
- Not production-grade (no retry policies, no real payment integration)

---

## Key Design Decisions

### 1. Microsoft Agents AI Framework

The project adopts `Microsoft.Agents.AI` (preview) rather than raw `ChatClient` calls. This gives each agent a name, instructions, and a typed `RunAsync<T>` interface that deserializes LLM responses into domain records automatically.

**Rationale:** Keeps orchestration code clean (no manual JSON parsing), and makes agents first-class objects visible to the Durable Task infrastructure.

### 2. Azure Durable Functions as the Orchestration Engine

Durable Functions handles all multi-step state management. The two orchestrations (`BookRide`, `CheckRideStatus`) leverage the `[OrchestrationTrigger]` pattern for replay-safe, durable execution.

**Rationale:** Durable Functions provides built-in retry, checkpointing, fan-out/fan-in, and long-running workflow support — ideal for multi-agent AI pipelines where individual LLM calls may be slow or fail.

### 3. Azure Durable Task Scheduler (Preview)

Infrastructure provisions a `Microsoft.DurableTask/schedulers` resource (API version `2025-04-01-preview`) on the Consumption SKU instead of relying on raw Azure Storage queue-based scheduling.

**Rationale:** The Durable Task Scheduler provides a managed, scalable backend for orchestration state. The managed identity-based connection string replaces connection-string-based access.

### 4. Flex Consumption Function App

The Azure Functions app is hosted on the **Flex Consumption** plan (FC1) with up to 100 instances and 2048 MB per instance.

**Rationale:** Flex Consumption provides per-second billing and fast cold-start for event-driven workloads, with no need to pre-provision capacity.

### 5. Immutable C# Record Types for Domain Models

All domain objects (`RideRequest`, `Driver`, `FareEstimate`, `RideStatus`, etc.) are defined as `sealed record` types with nullable reference types enabled.

**Rationale:** Records provide value-based equality and immutability by default, which is desirable for AI response deserialization targets.

---

## Constraints

- **Azure OpenAI dependency**: Requires an Azure OpenAI resource with a `gpt-4o-mini` (or equivalent) deployment.
- **Preview SDK dependency**: `Microsoft.Agents.AI.*` packages are pre-release; APIs may change.
- **No HTTP trigger functions**: The current codebase defines orchestration functions only — an external trigger (HTTP, queue, etc.) would be needed to start the workflows.
- **Simulated data**: Driver matching, fare calculation, and ride status are all LLM-simulated — not backed by real data stores.

---

## Technology Stack

| Layer | Technology |
|---|---|
| Runtime | .NET 9, Azure Functions v4 (isolated worker) |
| AI Framework | Microsoft Agents AI (`Microsoft.Agents.AI.OpenAI`, `Microsoft.Agents.AI.Hosting.AzureFunctions`) |
| LLM Provider | Azure OpenAI (`gpt-4o-mini`) via `Azure.AI.OpenAI` SDK v2 |
| Orchestration | Azure Durable Functions + Azure Durable Task Scheduler |
| Authentication | `DefaultAzureCredential` + user-assigned managed identity |
| Infrastructure as Code | Bicep + Azure Developer CLI (`azd`) |
| Local Storage Emulation | Azurite (Docker) |
| Monorepo Tooling | Nx 22.5.1 with `@nx/js` plugin |
