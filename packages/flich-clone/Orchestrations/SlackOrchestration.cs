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

        // ── Step 0: Post the visible "asked" message, start the thread ────────
        // This is the first thing we do so the channel sees the request immediately.
        // The activity returns the Slack message ts, which becomes thread_ts for the reply.
        string threadTs = await context.CallActivityAsync<string>(
            nameof(SlackActivities.PostThreadStarter),
            new SlackThreadStarterPayload(input.ChannelId, input.UserName, input.UserMessage));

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
            // All other intents (ride_request, driver_match, pricing) are handled as bookings.
            RideBookingResult booking = await context.CallSubOrchestratorAsync<RideBookingResult>(
                orchestratorName: nameof(RideBookingOrchestration.BookRide),
                input: input.UserMessage);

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

                replyText = decision.Approved
                    ? FormatBookingResult(booking)
                    : ":x: Ride booking cancelled at your request.";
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
