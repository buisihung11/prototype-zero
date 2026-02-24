# flich-clone — Codebase Structure & Code Standards

## Project Structure Conventions

### Namespace

All C# code uses the root namespace `FlichClone`. Sub-namespaces follow directory structure:

```
FlichClone              → Program.cs (top-level statements, no explicit namespace)
FlichClone.Models       → Models/
FlichClone.Orchestrations → Orchestrations/
```

### File Naming

- One class/record/enum per file
- File name matches the primary type name (e.g., `DomainModels.cs` for all domain records — exception: grouped small value types are acceptable in one file)
- Orchestration files are named `<Domain>Orchestration.cs`

---

## Language & Compiler Settings

| Setting | Value | Why |
|---|---|---|
| `TargetFramework` | `net9.0` | Latest LTS, required by Functions v4 isolated |
| `Nullable` | `enable` | Enforces null-safety at compile time |
| `ImplicitUsings` | `enable` | Reduces boilerplate `using` directives |
| `OutputType` | `Exe` | Required for isolated worker model |

---

## Domain Model Rules

- All domain types are `sealed record` — never `class`
- Records are defined in `Models/DomainModels.cs` unless they are private implementation details of a single file
- Use positional record syntax (`record Foo(string A, int B)`) for simple value types
- Use `?` nullable annotations for truly optional fields (e.g., `Driver? DriverInfo`, `string? EstimatedArrival`)
- Enum definition follows the model it belongs to in the same file

---

## Agent Definition Standards

All `AIAgent` instances are defined in `Program.cs` before the host is built:

```csharp
// Pattern:
AIAgent <name>Agent = chatClient.AsAIAgent(
    name: "<AgentName>",
    instructions: "...<focused system prompt>...");
```

Rules:
- Agent names use `PascalCase` and end with `Agent` (e.g., `SupervisorAgent`, `PricingAgent`)
- Each agent has a **single, focused responsibility**
- Agent instructions explicitly define the JSON schema of the expected output
- All agents share one `ChatClient` instance (cost-efficient; client is thread-safe)

---

## Orchestration Standards

### Structure

```csharp
public static class <Domain>Orchestration
{
    [Function(nameof(<FunctionName>))]
    public static async Task<TResult> <FunctionName>(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        // 1. Extract input
        // 2. Sequential agent steps (supervision/routing)
        // 3. Fan-out parallel tasks (Task.WhenAll)
        // 4. Fan-in and return aggregate result
    }
}
```

Rules:
- All orchestration classes are `public static`
- One orchestration method per class
- Function name matches the method name (`nameof(...)` pattern — avoids magic strings)
- Input is always `string` (raw user message); structured parsing is delegated to `RideRequestAgent`
- Use `context.GetAgent("<AgentName>")` — never instantiate agents directly inside orchestrations
- Parallel work uses `Task.WhenAll` + named `Task<T>` variables (not `.Result` before await)
- `await`-before-`Result` pattern for fan-in:

```csharp
// Correct
FareEstimate fare = (await fareTask).Result;

// Wrong — accesses .Result before awaiting
FareEstimate fare = fareTask.Result;
```

### Error Handling

- Input validation uses `?? throw new ArgumentNullException(...)` (null-coalescing throw)
- No try/catch in orchestrations — let Durable Functions handle retry/compensation

---

## Infrastructure (Bicep) Standards

### Module Pattern

Each Azure resource type has its own module under `infra/modules/`:

```
modules/
  identity.bicep          # Managed identity
  storage.bicep           # Storage account
  openai.bicep            # Cognitive Services / OpenAI
  durable-task-scheduler.bicep  # Durable Task Scheduler
  function-app.bicep      # Function App + hosting plan
```

### Parameter Convention

- All modules accept `name`, `location`, `tags` as standard parameters
- RBAC role assignments are done *inside* the resource module that owns the resource (e.g., OpenAI RBAC is in `openai.bicep`)
- Managed identity `principalId` is threaded through via module outputs
- No hardcoded resource names — use `resourceToken` from `main.bicep` for uniqueness

### Naming Convention

Resource names are constructed as:
```
abbrs.<resourceType> + name/resourceToken
```

Where `abbrs` comes from `abbreviations.json`:

| Prefix | Resource Type |
|---|---|
| `rg-` | Resource Group |
| `id-` | User-Assigned Managed Identity |
| `st` | Storage Account |
| `cog-` | Azure OpenAI / Cognitive Services |
| `func-` | Function App |
| `plan-` | App Service Plan |

---

## Authentication Standards

- **Never use connection strings or API keys** — all Azure service access uses managed identity
- `DefaultAzureCredential` in application code covers both local dev (via Azure CLI/VS Code login) and production (via user-assigned managed identity)
- The managed identity `clientId` is injected as the `AZURE_CLIENT_ID` app setting
- Storage access uses `AzureWebJobsStorage__credential = managedidentity` pattern

---

## Local Development

1. Copy `local.settings.sample.json` → `local.settings.json` and fill in your Azure OpenAI endpoint
2. Start Azurite: `pnpm nx run flich-clone:docker:azurite`
3. Build: `pnpm nx run flich-clone:build`
4. Serve: `pnpm nx run flich-clone:serve`

---

## Nx Task Conventions

All tasks are run via Nx (never `dotnet` or `func` directly):

```bash
pnpm nx run flich-clone:<target>
```

This ensures caching, dependency ordering, and CI consistency.
