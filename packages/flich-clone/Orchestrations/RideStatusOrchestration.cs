using FlichClone.Models;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.DurableTask;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;

namespace FlichClone.Orchestrations;

/// <summary>
/// Orchestrates a ride status check:
///   1. SupervisorAgent confirms the intent is ride_status
///   2. RideStatusAgent returns the current ride status
/// </summary>
public static class RideStatusOrchestration
{
    [Function(nameof(CheckRideStatus))]
    public static async Task<RideStatus> CheckRideStatus(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        string userMessage = context.GetInput<string>()
            ?? throw new ArgumentNullException("Input message is required.");

        // Step 1 — Supervisor confirms this is a status check
        DurableAIAgent supervisor = context.GetAgent("SupervisorAgent");
        await supervisor.RunAsync<RoutingDecision>(userMessage);

        // Step 2 — RideStatusAgent retrieves the status
        DurableAIAgent statusAgent = context.GetAgent("RideStatusAgent");
        AgentResponse<RideStatus> statusResponse =
            await statusAgent.RunAsync<RideStatus>(userMessage);

        return statusResponse.Result;
    }
}
