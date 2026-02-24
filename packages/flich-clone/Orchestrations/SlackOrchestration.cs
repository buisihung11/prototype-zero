using System.Text;
using FlichClone.Functions;
using FlichClone.Models;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.DurableTask;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.Extensions.Logging;

namespace FlichClone.Orchestrations;

/// <summary>
/// Durable orchestration triggered by a Slack slash command (via <c>SlackTrigger</c>).
///
/// Flow:
///   1. SupervisorAgent determines whether the user wants to book a ride or check a status.
///   2. The appropriate sub-orchestration (<see cref="RideBookingOrchestration.BookRide"/> or
///      <see cref="RideStatusOrchestration.CheckRideStatus"/>) is called.
///   3. The typed result is formatted into Slack markdown and posted back to the user's
///      Slack channel via the <c>PostSlackReply</c> activity and the <c>response_url</c>.
/// </summary>
public static class SlackOrchestration
{
    [Function("SlackOrchestration")]
    public static async Task RunAsync(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        SlackInput input = context.GetInput<SlackInput>()
            ?? throw new ArgumentNullException(nameof(input), "SlackInput is required.");

        ILogger logger = context.CreateReplaySafeLogger(nameof(SlackOrchestration));

        // ── Step 0: Establish the Slack thread ────────────────────────────────
        // When triggered by an app_mention inside an existing thread (ThreadTs is set),
        // we skip posting a new thread-starter message and reply directly into the
        // existing thread.  When triggered by a slash command we post the visible
        // "asked" announcement first so the channel sees the request immediately.
        string threadTs;
        if (!string.IsNullOrEmpty(input.ThreadTs))
        {
            // Triggered via bot @mention inside a thread — reuse that thread.
            threadTs = input.ThreadTs;
            logger.LogInformation("Slack orchestration using existing thread_ts={ThreadTs} (app_mention path).", threadTs);
        }
        else
        {
            // Triggered via slash command — post the thread-starter and get its ts.
            threadTs = await context.CallActivityAsync<string>(
                nameof(SlackActivities.PostThreadStarter),
                new SlackThreadStarterPayload(input.ChannelId, input.UserName, input.UserMessage));
        }

        // ── Step 1: Route the user's intent via the SupervisorAgent ──────────
        DurableAIAgent supervisor = context.GetAgent("SupervisorAgent");
        AgentResponse<RoutingDecision> routing =
            await supervisor.RunAsync<RoutingDecision>(input.UserMessage);

        string intent = routing.Result.Intent;
        logger.LogInformation("Slack orchestration routing intent: {Intent}", intent);

        // ── Step 2: Delegate to the correct sub-orchestration ─────────────────
        string replyText;

        if (intent == "ride_status")
        {
            RideStatus status = await context.CallSubOrchestratorAsync<RideStatus>(
                orchestratorName: nameof(RideStatusOrchestration.CheckRideStatus),
                input: input.UserMessage);

            replyText = FormatRideStatus(status);
        }
        else
        {
            // ── Step 2a: Pre-extract ride details to detect missing fields ────
            // All other intents (ride_request, driver_match, pricing) are handled as bookings.
            DurableAIAgent rideRequestAgent = context.GetAgent("RideRequestAgent");
            AgentResponse<RideRequest> preCheck =
                await rideRequestAgent.RunAsync<RideRequest>(input.UserMessage);

            string effectiveMessage = input.UserMessage;

            bool missingPickup  = string.IsNullOrWhiteSpace(preCheck.Result.Pickup)
                                  || string.Equals(preCheck.Result.Pickup,  "unknown", StringComparison.OrdinalIgnoreCase);
            bool missingDropoff = string.IsNullOrWhiteSpace(preCheck.Result.Dropoff)
                                  || string.Equals(preCheck.Result.Dropoff, "unknown", StringComparison.OrdinalIgnoreCase);

            if (missingPickup || missingDropoff)
            {
                logger.LogInformation(
                    "Ride details incomplete (Pickup='{Pickup}', Dropoff='{Dropoff}') — asking user via Slack.",
                    preCheck.Result.Pickup, preCheck.Result.Dropoff);

                // Ask the user to fill in the missing locations via a Slack modal.
                await context.CallActivityAsync(
                    nameof(SlackActivities.PostAskForDetailsBlock),
                    new SlackAskDetailsPayload(input.ChannelId, threadTs, context.InstanceId));

                using var detailsCts = new CancellationTokenSource();

                Task<RideDetailsInput> detailsTask =
                    context.WaitForExternalEvent<RideDetailsInput>("RideDetailsProvided");
                Task detailsTimeout =
                    context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(5), detailsCts.Token);

                Task detailsWinner = await Task.WhenAny(detailsTask, detailsTimeout);

                if (detailsWinner != detailsTask)
                {
                    // Timed out — notify the user and exit early.
                    replyText = ":timer_clock: Ride booking timed out — you didn't provide your pickup and dropoff locations. Please try again.";
                    await context.CallActivityAsync(
                        nameof(SlackActivities.PostSlackReply),
                        new SlackReplyPayload(input.ChannelId, threadTs, replyText));
                    return;
                }

                detailsCts.Cancel();
                RideDetailsInput details = await detailsTask;

                // Enrich the effective message so RideRequestAgent inside BookRide
                // can extract the now-complete details without ambiguity.
                effectiveMessage = $"{input.UserMessage}\nPickup: {details.Pickup}\nDropoff: {details.Dropoff}";

                logger.LogInformation(
                    "Received ride details — Pickup='{Pickup}', Dropoff='{Dropoff}'. Proceeding with booking.",
                    details.Pickup, details.Dropoff);
            }

            // ── Step 2b: Book the ride ────────────────────────────────────────
            RideBookingResult booking = await context.CallSubOrchestratorAsync<RideBookingResult>(
                orchestratorName: nameof(RideBookingOrchestration.BookRide),
                input: effectiveMessage);

            // ── Step 2b: Human-in-the-loop confirmation ───────────────────────
            // Post a Block Kit message with Confirm / Cancel buttons, then pause.
            // The instanceId is embedded in each button value so the interactive
            // handler (/api/slack/actions) can route the click back here.
            await context.CallActivityAsync(
                nameof(SlackActivities.PostApprovalBlock),
                new SlackApprovalPayload(input.ChannelId, threadTs, context.InstanceId, booking));

            using var timerCts = new CancellationTokenSource();

            Task<ApprovalDecision> approvalTask =
                context.WaitForExternalEvent<ApprovalDecision>("RideApproval");
            Task timeoutTask =
                context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(10), timerCts.Token);

            Task winner = await Task.WhenAny(approvalTask, timeoutTask);

            if (winner == approvalTask)
            {
                timerCts.Cancel(); // prevent the timer from firing
                ApprovalDecision decision = await approvalTask;

                if (decision.Approved)
                {
                    // Post the booking confirmation as a Block Kit message with
                    // a "Track Driver" button instead of plain text.
                    await context.CallActivityAsync(
                        nameof(SlackActivities.PostRideBookedBlock),
                        new SlackRideBookedPayload(input.ChannelId, threadTs, booking));
                    return; // PostRideBookedBlock already wrote to the thread.
                }

                replyText = ":x: Ride booking cancelled at your request.";
            }
            else
            {
                replyText = ":timer_clock: Booking request timed out — no confirmation received. Please try again.";
            }
        }

        // ── Step 3: Post the formatted result back to Slack ───────────────────
        await context.CallActivityAsync(
            nameof(SlackActivities.PostSlackReply),
            new SlackReplyPayload(input.ChannelId, threadTs, replyText));
    }

    // ── Slack message formatters ───────────────────────────────────────────────

    private static string FormatBookingResult(RideBookingResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"*Ride booked!* :taxi:  ID: `{result.RideId}`");
        sb.AppendLine($"*Rider:*  {result.Request.RiderName}");
        sb.AppendLine($"*From:*   {result.Request.Pickup}");
        sb.AppendLine($"*To:*     {result.Request.Dropoff}");
        sb.AppendLine($"*Driver:* {result.AssignedDriver.Name}  ({result.AssignedDriver.DriverId})  — currently at _{result.AssignedDriver.Location}_");
        sb.AppendLine($"*Fare:*   ${result.Fare.TotalFare:F2} {result.Fare.Currency}  (surge ×{result.Fare.SurgeFactor:F1})");
        return sb.ToString().TrimEnd();
    }

    private static string FormatRideStatus(RideStatus status)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"*Ride ID:* `{status.RideId}`  ·  *Status:* {status.Status}");

        if (status.DriverInfo is not null)
        {
            sb.AppendLine($"*Driver:* {status.DriverInfo.Name} — currently at _{status.DriverInfo.Location}_");
        }

        if (!string.IsNullOrEmpty(status.EstimatedArrival))
        {
            sb.AppendLine($"*ETA:* {status.EstimatedArrival}");
        }

        return sb.ToString().TrimEnd();
    }
}
