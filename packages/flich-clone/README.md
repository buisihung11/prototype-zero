# flich-clone

A prototype ride-hailing backend built on **Azure Functions v4** and **Microsoft Agents AI**, demonstrating multi-agent orchestration with Azure Durable Functions.

> **This is a proof-of-concept.** Driver data, fare calculations, and ride status are AI-simulated — not backed by real data stores.

---

## What It Does

flich-clone implements the core booking and status-check flows of a ride-hailing service like Uber/Lyft using a pipeline of specialized AI agents:

| Flow | Agents Involved | Output |
|---|---|---|
| **Book a Ride** | Supervisor → RideRequest → Pricing + DriverMatch (parallel) | `RideBookingResult` |
| **Check Ride Status** | Supervisor → RideStatus | `RideStatus` |

Each agent is a named `AIAgent` backed by Azure OpenAI `gpt-4o-mini` with a focused system prompt.

---

## Tech Stack

- **.NET 9** — Azure Functions v4 isolated worker
- **Microsoft Agents AI** — `AIAgent`, `DurableAIAgent`, `ConfigureDurableAgents`
- **Azure Durable Functions** — stateful multi-step orchestrations
- **Azure Durable Task Scheduler** — managed orchestration backend
- **Azure OpenAI** — `gpt-4o-mini` via `DefaultAzureCredential`
- **Bicep + Azure Developer CLI** — one-command infrastructure provisioning

---

## Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download)
- [Azure Functions Core Tools v4](https://github.com/Azure/azure-functions-core-tools)
- [Docker](https://www.docker.com/) (for Azurite local storage emulator)
- [Azure CLI](https://docs.microsoft.com/cli/azure/install-azure-cli) + logged in (`az login`)
- [Azure Developer CLI](https://aka.ms/azd) (`azd`) for cloud deployment
- Node.js + pnpm (for Nx workspace tooling)

---

## Local Development

### 1. Configure local settings

```bash
cp packages/flich-clone/local.settings.sample.json packages/flich-clone/local.settings.json
```

Edit `local.settings.json` and fill in your Azure OpenAI endpoint:

```json
{
  "Values": {
    "AzureWebJobsStorage": "UseDevelopmentStorage=true",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    "AZURE_OPENAI_ENDPOINT": "https://<your-resource>.openai.azure.com",
    "AZURE_OPENAI_DEPLOYMENT": "gpt-4o-mini",
    "TASKHUB_NAME": "default"
  }
}
```

### 2. Start local storage emulator

```bash
pnpm nx run flich-clone:docker:azurite
```

### 3. Build and run

```bash
pnpm nx run flich-clone:build
pnpm nx run flich-clone:serve
```

---

## Testing with Slack

### Prerequisites

1. [Create a Slack app](https://api.slack.com/apps) → **From scratch**
2. Under **Slash Commands** → **Create New Command**:
   - Command: `/ride`
   - Request URL: `https://<your-ngrok-url>/api/slack/command`
3. Under **Event Subscriptions** → toggle **Enable Events** on:
   - Request URL: `https://<your-ngrok-url>/api/slack/events`
   - Under **Subscribe to bot events** → add `app_mention`
4. Under **OAuth & Permissions** → **Bot Token Scopes** → add `chat:write` and `app_mentions:read`
5. **Install App to Workspace**, then copy the `xoxb-...` **Bot Token**
6. Under **Basic Information** → copy the **Signing Secret**
7. Invite the bot to your test channel: `/invite @<your-app-name>`

### Local tunnel setup

```bash
# Terminal 1 — run the function app
pnpm nx run flich-clone:serve

# Terminal 2 — expose it via ngrok
ngrok http 7071
```

Update both Slack URLs to point at your ngrok tunnel:
- Slash Command **Request URL**: `https://<ngrok-id>.ngrok-free.app/api/slack/command`
- Event Subscriptions **Request URL**: `https://<ngrok-id>.ngrok-free.app/api/slack/events`

### Environment variables

Add to `local.settings.json`:

```json
{
  "Values": {
    "SLACK_SIGNING_SECRET": "<from Basic Information>",
    "SLACK_BOT_TOKEN": "xoxb-..."
  }
}
```

### Test scenarios

| Command | Expected behaviour |
|---|---|
| `/ride book a cab from Times Square to JFK` | Visible channel message → threaded booking result with driver + fare |
| `/ride where is my driver?` | Visible channel message → threaded ride status |
| `/ride how much from downtown Chicago to O'Hare at 5pm Friday?` | Pricing estimate in thread |
| `/ride` _(empty)_ | Ephemeral usage hint only — no channel message, no orchestration |
| `@flinch-clone where is RIDE-5B0F2BF2` _(inside a thread)_ | Reply posted inside the same thread — no new thread starter |
| `@flinch-clone book me a ride from SoHo to LaGuardia` _(in a thread)_ | Booking flow runs and replies inside the existing thread |

### What to look for in logs

```
[12:56:01 INF] FlichClone.Functions.SlackActivities
           Thread starter posted, ts=1740398161.123456

[12:56:04 INF] FlichClone.Orchestrations.SlackOrchestration
           Slack orchestration routing intent: ride_request

[12:56:08 INF] FlichClone.Functions.SlackActivities
           Slack threaded reply posted successfully.
```

If messages don't appear, check for `ERR` lines — common causes:

| Error | Fix |
|---|---|
| `not_in_channel` | `/invite @<your-app-name>` in the channel |
| `missing_scope` | Add `chat:write` and `app_mentions:read` scopes → reinstall app |
| `invalid_auth` | Re-copy `xoxb-...` token from OAuth & Permissions |
| `app_mention` events not arriving | Check Event Subscriptions URL is verified and `app_mention` is subscribed |

---

## Cloud Deployment

```bash
# Provision infrastructure (Resource Group, OpenAI, Storage, Durable Task Scheduler, Function App)
pnpm nx run flich-clone:provision

# Deploy the app
pnpm nx run flich-clone:deploy
```

Or run both together from the project directory:

```bash
cd packages/flich-clone
azd up
```

---

## Project Structure

```
packages/flich-clone/
├── Program.cs                        # Host entry point; 5 AIAgent registrations
├── Models/DomainModels.cs            # Domain record types (RideRequest, Driver, etc.)
├── Orchestrations/
│   ├── RideBookingOrchestration.cs   # BookRide durable orchestration
│   ├── RideStatusOrchestration.cs    # CheckRideStatus durable orchestration
│   └── SlackOrchestration.cs         # Slack entry-point orchestration (routes + threads)
├── Functions/
│   ├── SlackTrigger.cs               # POST /api/slack/command — verifies + ACKs instantly
│   └── SlackActivities.cs            # PostThreadStarter + PostSlackReply durable activities
├── infra/                            # Bicep infrastructure modules
└── docs/                             # Project documentation
```

---

## Documentation

| Document | Description |
|---|---|
| [docs/project-overview-pdr.md](docs/project-overview-pdr.md) | Product overview, goals, and design decisions |
| [docs/system-architecture.md](docs/system-architecture.md) | Architecture diagrams and data flow |
| [docs/codebase-summary.md](docs/codebase-summary.md) | File-by-file code summary |
| [docs/code-standards.md](docs/code-standards.md) | Coding conventions and standards |

---

## Available Nx Targets

| Target | Description |
|---|---|
| `build` | `dotnet build` |
| `serve` | `func start` (requires `build`) |
| `test` | `dotnet test` |
| `restore` | `dotnet restore` |
| `publish` | `dotnet publish -c Release` → `./publish` |
| `provision` | `azd provision` (infra) |
| `deploy` | `azd deploy` (app) |
| `docker:azurite` | Start local Azure Storage emulator |

Run any target with:
```bash
pnpm nx run flich-clone:<target>
```
