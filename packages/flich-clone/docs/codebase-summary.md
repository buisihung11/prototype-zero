# flich-clone — Codebase Summary

## Directory Layout

```
packages/flich-clone/
├── flich-clone.csproj          # MSBuild project — .NET 9, Azure Functions v4 isolated
├── Program.cs                  # Host entry point; registers 5 AIAgent instances
├── host.json                   # Functions host config (logging, Durable Task hub)
├── local.settings.sample.json  # Dev environment variable template
├── azure.yaml                  # azd service manifest
├── project.json                # Nx project config (build, serve, deploy targets)
│
├── Models/
│   └── DomainModels.cs         # All domain record types and enums
│
├── Orchestrations/
│   ├── RideBookingOrchestration.cs   # BookRide durable orchestration
│   └── RideStatusOrchestration.cs   # CheckRideStatus durable orchestration
│
└── infra/
    ├── main.bicep              # Root Bicep (subscription scope, resource group)
    ├── main.parameters.json    # azd parameter bindings
    ├── abbreviations.json      # Resource-name prefix lookup table
    └── modules/
        ├── identity.bicep             # User-assigned managed identity
        ├── storage.bicep              # Azure Storage account + RBAC
        ├── openai.bicep               # Azure OpenAI account + deployment + RBAC
        ├── durable-task-scheduler.bicep  # Durable Task Scheduler + task hub
        └── function-app.bicep         # Flex Consumption Function App + hosting plan
```

---

## Source Files

### `Program.cs`

Entry point for the Azure Functions host. Responsibilities:

1. Reads `AZURE_OPENAI_ENDPOINT` and `AZURE_OPENAI_DEPLOYMENT` from environment.
2. Creates a single shared `AzureOpenAIClient` using `DefaultAzureCredential`.
3. Instantiates **5 named `AIAgent` objects**, each with a system-prompt instruction set:

| Agent | Role | Returns |
|---|---|---|
| `SupervisorAgent` | Routes user intent to one of: `ride_request`, `driver_match`, `pricing`, `ride_status` | `RoutingDecision` |
| `RideRequestAgent` | Extracts structured ride details from natural language | `RideRequest` |
| `DriverMatchAgent` | Simulates nearest driver lookup | `Driver` |
| `PricingAgent` | Estimates fare ($2.50 base, $1.75/mile, $0.35/min) | `FareEstimate` |
| `RideStatusAgent` | Simulates current ride state and ETA | `RideStatus` |

4. Builds the `IHost` via `FunctionsApplication.CreateBuilder`, `ConfigureDurableAgents`, and `.Build().Run()`.

---

### `Models/DomainModels.cs`

All domain types are `sealed record` values in the `FlichClone.Models` namespace:

| Type | Fields |
|---|---|
| `RideRequest` | `Pickup`, `Dropoff`, `RiderName`, `Timestamp` |
| `Driver` | `DriverId`, `Name`, `Location`, `Available` |
| `FareEstimate` | `BaseFare`, `SurgeFactor`, `TotalFare`, `Currency` |
| `RideState` (enum) | `Requested`, `DriverAssigned`, `EnRoute`, `Arrived`, `InProgress`, `Completed`, `Cancelled` |
| `RideStatus` | `RideId`, `Status`, `DriverInfo?`, `EstimatedArrival?` |
| `TextResponse` | `Text` |
| `RoutingDecision` | `Intent`, `Summary` |
| `RideBookingResult` | `Request`, `Fare`, `AssignedDriver`, `RideId` |

---

### `Orchestrations/RideBookingOrchestration.cs`

Durable orchestration function `BookRide`. Workflow:

```
Input (string: user message)
  │
  ▼
[1] SupervisorAgent      → RoutingDecision (intent guard)
  │
  ▼
[2] RideRequestAgent     → RideRequest (structured extraction)
  │
  ├──────────────────────────────────────┐
  ▼                                      ▼
[3a] PricingAgent → FareEstimate    [3b] DriverMatchAgent → Driver
  │                                      │
  └──────────────┬───────────────────────┘
                 ▼
[4] Fan-in → RideBookingResult(request, fare, driver, rideId)
```

Ride ID format: `RIDE-` + first 8 chars of a new GUID, uppercased (e.g., `RIDE-ABC12345`).

---

### `Orchestrations/RideStatusOrchestration.cs`

Durable orchestration function `CheckRideStatus`. Workflow:

```
Input (string: user message)
  │
  ▼
[1] SupervisorAgent   → RoutingDecision (confirms ride_status intent)
  │
  ▼
[2] RideStatusAgent   → RideStatus
  │
  ▼
Output: RideStatus
```

---

## NuGet Dependencies

| Package | Version | Purpose |
|---|---|---|
| `Azure.AI.OpenAI` | 2.* | Azure OpenAI client |
| `Azure.Identity` | 1.* | DefaultAzureCredential |
| `Microsoft.Agents.AI.OpenAI` | *-* (prerelease) | AIAgent + ChatClient extension |
| `Microsoft.Agents.AI.Hosting.AzureFunctions` | *-* (prerelease) | ConfigureDurableAgents integration |
| `Microsoft.Azure.Functions.Worker` | 2.50.* | Isolated worker host |
| `Microsoft.Azure.Functions.Worker.Extensions.Http` | 3.* | HTTP trigger support |
| `Microsoft.Azure.Functions.Worker.Extensions.Http.AspNetCore` | 2.* | ASP.NET Core integration |
| `Microsoft.Azure.Functions.Worker.Sdk` | 2.* | Build tooling |
| `Microsoft.Extensions.Hosting` | 10.* | Generic host |

---

## Nx Targets

| Target | Command | Notes |
|---|---|---|
| `build` | `dotnet build` | Cached |
| `serve` | `func start` | Depends on `build` |
| `test` | `dotnet test` | Depends on `build` |
| `restore` | `dotnet restore` | Cached |
| `publish` | `dotnet publish -c Release` | Output: `./publish` |
| `provision` | `azd provision` | Provisions Azure infra |
| `deploy` | `azd deploy` | Deploys app; depends on `build` |
| `docker:azurite` | `docker run ... azurite` | Local storage emulator |
