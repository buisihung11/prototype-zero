using FlichClone.Models;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.DurableTask;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;

namespace FlichClone.Orchestrations;

/// <summary>
/// Orchestrates a full ride booking flow:
///   1. SupervisorAgent routes the request
///   2. RideRequestAgent extracts structured ride details
///   3. Fan-out: PricingAgent + DriverMatchAgent run in parallel
///   4. Fan-in: combine fare estimate + assigned driver into a booking result
/// </summary>
public static class RideBookingOrchestration
{
    [Function(nameof(BookRide))]
    public static async Task<RideBookingResult> BookRide(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        string userMessage = context.GetInput<string>()
            ?? throw new ArgumentNullException("Input message is required.");

        // Step 1 — Supervisor routes the intent
        DurableAIAgent supervisor = context.GetAgent("SupervisorAgent");
        AgentResponse<RoutingDecision> routing =
            await supervisor.RunAsync<RoutingDecision>(userMessage);

        // Step 2 — RideRequestAgent extracts structured details
        DurableAIAgent rideRequestAgent = context.GetAgent("RideRequestAgent");
        AgentResponse<RideRequest> rideDetails =
            await rideRequestAgent.RunAsync<RideRequest>(userMessage);

        RideRequest request = rideDetails.Result;

        // Step 3 — Fan-out: pricing + driver matching in parallel
        DurableAIAgent pricingAgent = context.GetAgent("PricingAgent");
        DurableAIAgent driverMatchAgent = context.GetAgent("DriverMatchAgent");

        string pricingPrompt = $"Calculate fare from {request.Pickup} to {request.Dropoff}";
        string matchPrompt = $"Find nearest driver for pickup at {request.Pickup}, dropoff at {request.Dropoff}";

        Task<AgentResponse<FareEstimate>> fareTask =
            pricingAgent.RunAsync<FareEstimate>(pricingPrompt);
        Task<AgentResponse<Driver>> driverTask =
            driverMatchAgent.RunAsync<Driver>(matchPrompt);

        await Task.WhenAll(fareTask, driverTask);

        // Step 4 — Fan-in: combine results
        FareEstimate fare = (await fareTask).Result;
        Driver driver = (await driverTask).Result;
        string rideId = $"RIDE-{context.NewGuid():N}"[..13].ToUpperInvariant();

        return new RideBookingResult(request, fare, driver, rideId);
    }
}
