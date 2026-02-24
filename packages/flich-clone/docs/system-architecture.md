# flich-clone — System Architecture

## High-Level Architecture

```
┌─────────────────────────────────────────────────────────────────────┐
│                        Azure (Cloud)                                 │
│                                                                     │
│  ┌──────────────────────────────────────────────────────────────┐  │
│  │              Azure Functions App (Flex Consumption)          │  │
│  │                                                              │  │
│  │  ┌──────────────────────┐  ┌──────────────────────────────┐ │  │
│  │  │  BookRide            │  │  CheckRideStatus             │ │  │
│  │  │  Orchestration       │  │  Orchestration               │ │  │
│  │  │                      │  │                              │ │  │
│  │  │  SupervisorAgent     │  │  SupervisorAgent             │ │  │
│  │  │  RideRequestAgent    │  │  RideStatusAgent             │ │  │
│  │  │  PricingAgent ─┐     │  │                              │ │  │
│  │  │  DriverMatchAgent─┘  │  │                              │ │  │
│  │  └──────────────────────┘  └──────────────────────────────┘ │  │
│  │                │                        │                    │  │
│  │                └──────────┬─────────────┘                    │  │
│  │                           │ AIAgent.RunAsync<T>              │  │
│  │                           ▼                                  │  │
│  │              ┌────────────────────────┐                      │  │
│  │              │   Azure OpenAI         │                      │  │
│  │              │   gpt-4o-mini          │                      │  │
│  │              │   (managed identity)   │                      │  │
│  │              └────────────────────────┘                      │  │
│  │                                                              │  │
│  │  Durable state ──►  Azure Durable Task Scheduler             │  │
│  │                      + Azure Storage                         │  │
│  └──────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─────────────────────┐  ┌─────────────────────────────────────┐  │
│  │  User-Assigned      │  │  Azure Storage Account              │  │
│  │  Managed Identity   │  │  (AzureWebJobsStorage + blobs)      │  │
│  └─────────────────────┘  └─────────────────────────────────────┘  │
└─────────────────────────────────────────────────────────────────────┘
```

---

## Agent Architecture

Five AI agents are registered at startup and made available to all orchestrations:

```
                        ┌───────────────────┐
                        │  AzureOpenAIClient │
                        │  (shared instance) │
                        │  DefaultAzureCred  │
                        └────────┬──────────┘
                                 │ GetChatClient("gpt-4o-mini")
                                 ▼
                         ┌──────────────┐
                         │  ChatClient  │
                         └──────┬───────┘
                                │ .AsAIAgent(name, instructions)
                ┌───────────────┼───────────────┐
                │               │               │
         SupervisorAgent  RideRequestAgent  PricingAgent
                                │               │
                         DriverMatchAgent  RideStatusAgent
```

Each agent wraps the same `ChatClient` with distinct system instructions, producing different typed outputs via `RunAsync<T>`.

---

## Booking Flow (BookRide Orchestration)

```
Caller Input: string (natural language ride request)
                │
                ▼
┌──────────────────────────────────┐
│ Step 1: SupervisorAgent          │
│  → validates intent              │
│  → returns RoutingDecision       │
│    { Intent: "ride_request",     │
│      Summary: "..." }            │
└──────────────────────────────────┘
                │
                ▼
┌──────────────────────────────────┐
│ Step 2: RideRequestAgent         │
│  → parses natural language       │
│  → returns RideRequest           │
│    { Pickup, Dropoff,            │
│      RiderName, Timestamp }      │
└──────────────────────────────────┘
                │
        ┌───────┴───────┐
        │               │  ← Task.WhenAll (parallel)
        ▼               ▼
┌──────────────┐  ┌──────────────────┐
│ PricingAgent │  │ DriverMatchAgent │
│ → FareEstimate│  │ → Driver         │
│ {BaseFare,   │  │ {DriverId, Name, │
│  SurgeFactor,│  │  Location,       │
│  TotalFare,  │  │  Available}      │
│  Currency}   │  │                  │
└──────┬───────┘  └────────┬─────────┘
       │                   │
       └─────────┬─────────┘
                 ▼
┌──────────────────────────────────┐
│ Fan-in: Build RideBookingResult  │
│  → RideId = "RIDE-XXXXXXXX"     │
│  → RideBookingResult             │
│    { Request, Fare,              │
│      AssignedDriver, RideId }    │
└──────────────────────────────────┘
```

---

## Status Check Flow (CheckRideStatus Orchestration)

```
Caller Input: string (natural language status query)
                │
                ▼
┌──────────────────────────────────┐
│ Step 1: SupervisorAgent          │
│  → confirms ride_status intent   │
│  → RoutingDecision (discarded)   │
└──────────────────────────────────┘
                │
                ▼
┌──────────────────────────────────┐
│ Step 2: RideStatusAgent          │
│  → returns RideStatus            │
│    { RideId, Status (enum),      │
│      DriverInfo?, ETA? }         │
└──────────────────────────────────┘
```

---

## Infrastructure Architecture

```
Azure Subscription
└── Resource Group: rg-<environmentName>
    │
    ├── User-Assigned Managed Identity: id-<token>
    │       └── RBAC Principal for all service access
    │
    ├── Azure Storage Account: st<token>
    │       └── Role: Storage Blob Data Owner → identity
    │       └── Role: Storage Queue Data Contributor → identity
    │       └── Role: Storage Table Data Contributor → identity
    │
    ├── Azure OpenAI: cog-<token>
    │       └── Deployment: gpt-4o-mini (Standard, 30K TPM)
    │       └── Role: Cognitive Services OpenAI User → identity
    │
    ├── Durable Task Scheduler: dts-<token>
    │       └── Task Hub: default
    │       └── Role: Durable Task Scheduler Worker → identity
    │
    ├── App Service Plan: plan-<token>  (Flex Consumption FC1)
    │
    └── Function App: func-<token>
            ├── Runtime: dotnet-isolated 9.0 / Linux
            ├── Identity: user-assigned (above)
            ├── Max instances: 100, Memory: 2048 MB
            └── App settings:
                AzureWebJobsStorage__accountName
                AzureWebJobsStorage__credential = managedidentity
                AZURE_CLIENT_ID
                AZURE_OPENAI_ENDPOINT
                AZURE_OPENAI_DEPLOYMENT
                TASKHUB_NAME
                extensions__durableTask__storageProvider__...
```

---

## Authentication Model

All Azure service calls use **passwordless authentication**:

| Context | Credential |
|---|---|
| Local development | `DefaultAzureCredential` → Azure CLI / VS Code login |
| Azure cloud | `DefaultAzureCredential` → user-assigned managed identity via `AZURE_CLIENT_ID` |

No connection strings or API keys are stored in configuration. Storage, OpenAI, and the Durable Task Scheduler are all accessed via RBAC role assignments to the managed identity.

---

## Data Flow Summary

```
User Message (string)
   ↓ [OrchestrationTrigger]
SupervisorAgent (intent validation)
   ↓
RideRequestAgent (structured extraction)
   ↓ (fan-out)
PricingAgent ──────────────┐
DriverMatchAgent ──────────┤
   ↓ (fan-in)              │
RideBookingResult ◄────────┘

All AIAgent calls → Azure OpenAI gpt-4o-mini
All orchestration state → Azure Durable Task Scheduler + Storage
```

---

## Deployment

The project uses Azure Developer CLI (`azd`) for infrastructure and app deployment:

```bash
# Full deploy (provision infra + deploy app)
pnpm nx run flich-clone:provision
pnpm nx run flich-clone:deploy

# Or combined (from project directory)
azd up
```

The `azure.yaml` manifest declares the `api` service pointing to the C# Functions project. `azd` handles building, packaging, and deploying to the Flex Consumption Function App.
