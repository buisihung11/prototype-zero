using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting.AzureFunctions;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Chat;
using Serilog;
using Serilog.Events;

// ---------------------------------------------------------------------------
// Logging — configure Serilog before anything else so startup errors are captured
// ---------------------------------------------------------------------------
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    // Suppress verbose noise from the Azure Functions / ASP.NET Core infrastructure
    .MinimumLevel.Override("Microsoft",                         LogEventLevel.Warning)
    .MinimumLevel.Override("Worker",                            LogEventLevel.Warning)
    .MinimumLevel.Override("Host",                              LogEventLevel.Warning)
    .MinimumLevel.Override("System",                            LogEventLevel.Warning)
    .MinimumLevel.Override("Azure.Core",                        LogEventLevel.Warning)
    .MinimumLevel.Override("Azure.Identity",                    LogEventLevel.Warning)
    // Keep our own orchestration / activity logs at Information
    .MinimumLevel.Override("FlichClone",                        LogEventLevel.Information)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .Enrich.WithThreadId()
    .WriteTo.Console(
        outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}{NewLine}"
          + "           {Message:lj}{NewLine}"
          + "{Exception}",
        theme: Serilog.Sinks.SystemConsole.Themes.AnsiConsoleTheme.Code)
    .CreateLogger();

// ---------------------------------------------------------------------------
// Configuration
// ---------------------------------------------------------------------------
string deploymentName = Environment.GetEnvironmentVariable("AZURE_OPENAI_DEPLOYMENT") ?? "gpt-4o-mini";
string? azureEndpoint = Environment.GetEnvironmentVariable("AZURE_OPENAI_ENDPOINT");
string? openAIApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");

// Auto-detect: prefer Azure OpenAI when endpoint is set, fall back to OpenAI API key
ChatClient chatClient = !string.IsNullOrEmpty(azureEndpoint)
    ? new AzureOpenAIClient(new Uri(azureEndpoint), new DefaultAzureCredential())
          .GetChatClient(deploymentName)
    : !string.IsNullOrEmpty(openAIApiKey)
        ? new OpenAIClient(openAIApiKey).GetChatClient(deploymentName)
        : throw new InvalidOperationException(
            "Set either AZURE_OPENAI_ENDPOINT (for Azure OpenAI) or OPENAI_API_KEY (for OpenAI) in local.settings.json.");

// ---------------------------------------------------------------------------
// Agent Definitions
// ---------------------------------------------------------------------------

// 1. Supervisor Agent — routes user intent to the correct sub-agent
AIAgent supervisorAgent = chatClient.AsAIAgent(
    name: "SupervisorAgent",
    instructions: """
        You are a ride-hailing assistant router for Flich, a minimal Uber-like service.
        Analyze the user's request and determine which operation is needed.

        Respond ONLY with a JSON object (no markdown fences) with these fields:
        - "intent": one of "ride_request", "driver_match", "pricing", "ride_status"
        - "summary": a one-sentence summary of what the user wants

        Examples:
        User: "I need a ride from Times Square to JFK"
        {"intent":"ride_request","summary":"User wants to book a ride from Times Square to JFK airport."}

        User: "How much would it cost to go from downtown to the airport?"
        {"intent":"pricing","summary":"User wants a fare estimate from downtown to the airport."}

        User: "Where is my driver?"
        {"intent":"ride_status","summary":"User wants to check the status of their current ride."}
        """);

// 2. Ride Request Agent — extracts structured ride details from natural language
AIAgent rideRequestAgent = chatClient.AsAIAgent(
    name: "RideRequestAgent",
    instructions: """
        You process ride booking requests for Flich, a ride-hailing service.
        Extract pickup location, dropoff location, and rider details from the user's message.

        Respond ONLY with a JSON object (no markdown fences):
        {
          "pickup": "<pickup location or \"unknown\" if not provided>",
          "dropoff": "<dropoff location or \"unknown\" if not provided>",
          "riderName": "<name if provided, otherwise 'Anonymous'>",
          "timestamp": "<ISO 8601 timestamp of now>"
        }

        IMPORTANT: If the user does not clearly state a pickup or dropoff location,
        you MUST use the exact string "unknown" for that field. Do NOT infer, guess,
        or fabricate a location. Only extract locations that are explicitly mentioned
        in the message.
        """);

// 3. Driver Match Agent — matches riders with nearest available drivers
AIAgent driverMatchAgent = chatClient.AsAIAgent(
    name: "DriverMatchAgent",
    instructions: """
        You match riders with available drivers for Flich, a ride-hailing service.
        Given ride details (pickup/dropoff), determine the best driver match.

        Simulate a realistic driver match by generating plausible driver data.
        Respond ONLY with a JSON object (no markdown fences):
        {
          "driverId": "<unique ID like DRV-XXXX>",
          "name": "<realistic driver name>",
          "location": "<driver's current location near the pickup>",
          "available": true
        }

        Consider proximity to pickup location when generating the match.
        """);

// 4. Pricing Agent — calculates fare estimates
AIAgent pricingAgent = chatClient.AsAIAgent(
    name: "PricingAgent",
    instructions: """
        You calculate ride fares for Flich, a ride-hailing service.
        Given pickup and dropoff locations, compute a realistic fare estimate.

        Use these base rates:
        - Base fare: $2.50
        - Per mile: $1.75
        - Per minute: $0.35
        - Minimum fare: $8.00
        - Surge multiplier: 1.0x (normal), up to 3.0x during peak hours

        Estimate distance and duration based on the locations provided.
        Respond ONLY with a JSON object (no markdown fences):
        {
          "baseFare": <number>,
          "surgeFactor": <number>,
          "totalFare": <number>,
          "currency": "USD"
        }
        """);

// 5. Ride Status Agent — tracks ride progress
AIAgent rideStatusAgent = chatClient.AsAIAgent(
    name: "RideStatusAgent",
    instructions: """
        You track ride status for Flich, a ride-hailing service.
        Given a ride ID or context about the user's current ride, return the status.

        Simulate a realistic ride status response.
        Respond ONLY with a JSON object (no markdown fences):
        {
          "rideId": "<the ride ID>",
          "status": "<one of: Requested, DriverAssigned, EnRoute, Arrived, InProgress, Completed, Cancelled>",
          "driverInfo": {
            "driverId": "<driver ID>",
            "name": "<driver name>",
            "location": "<current driver location>",
            "available": false
          },
          "estimatedArrival": "<estimated arrival time or null>"
        }
        """);

// ---------------------------------------------------------------------------
// Host Configuration — register all agents with the Durable Functions host
// ---------------------------------------------------------------------------
var appBuilder = FunctionsApplication
    .CreateBuilder(args)
    .ConfigureFunctionsWebApplication()
    .ConfigureDurableAgents(options =>
    {
        options.AddAIAgent(supervisorAgent);
        options.AddAIAgent(rideRequestAgent);
        options.AddAIAgent(driverMatchAgent);
        options.AddAIAgent(pricingAgent);
        options.AddAIAgent(rideStatusAgent);
    });

// Register IHttpClientFactory used by the PostSlackReply activity
appBuilder.Services.AddHttpClient();

// Replace the default Azure Functions logger with Serilog
appBuilder.Services.AddLogging(lb =>
{
    lb.ClearProviders();
    lb.AddSerilog(dispose: true);
});

using IHost app = appBuilder.Build();
app.Run();
