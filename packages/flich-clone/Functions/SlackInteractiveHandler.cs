using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlichClone.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlichClone.Functions;

/// <summary>
/// Handles interactive Slack payload callbacks — button clicks from Block Kit messages
/// sent by <see cref="SlackActivities.PostApprovalBlock"/> and
/// <see cref="SlackActivities.PostAskForDetailsBlock"/>, and modal view submissions.
///
/// Supported flows:
///   • <c>confirm_booking</c> / <c>cancel_booking</c> buttons → raise <c>RideApproval</c> event.
///   • <c>provide_ride_details</c> button → open a Slack modal (<c>views.open</c>) with
///     pickup and dropoff text inputs; <c>instanceId</c> stored in <c>private_metadata</c>.
///   • Modal <c>view_submission</c> → parse pickup/dropoff, raise <c>RideDetailsProvided</c> event.
///
/// Slack App setup: In the Slack App dashboard → Interactivity &amp; Shortcuts
/// → set Request URL to <c>https://&lt;function-app-host&gt;/api/slack/actions</c>.
/// </summary>
public static class SlackInteractiveHandler
{
    [Function(nameof(SlackActions))]
    public static async Task<IActionResult> SlackActions(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "slack/actions")] HttpRequest req,
        [DurableClient] DurableTaskClient durableClient,
        FunctionContext ctx)
    {
        ILogger logger = ctx.GetLogger(nameof(SlackInteractiveHandler));
        IHttpClientFactory httpFactory = ctx.InstanceServices.GetRequiredService<IHttpClientFactory>();
        string signingSecret = Environment.GetEnvironmentVariable("SLACK_SIGNING_SECRET") ?? string.Empty;

        // Buffer the body so we can read it twice (signature check + form parse).
        req.EnableBuffering();
        string body = await new StreamReader(req.Body, leaveOpen: true).ReadToEndAsync();
        req.Body.Position = 0;

        // ── Signature verification ────────────────────────────────────────────
        string timestamp = req.Headers["X-Slack-Request-Timestamp"].FirstOrDefault() ?? string.Empty;
        string signature = req.Headers["X-Slack-Signature"].FirstOrDefault() ?? string.Empty;

        if (!VerifySlackSignature(signingSecret, timestamp, body, signature))
        {
            logger.LogWarning("Slack interactive handler: signature verification failed.");
            return new UnauthorizedResult();
        }

        // ── Parse the interactive payload ─────────────────────────────────────
        // Slack sends `application/x-www-form-urlencoded` with a single `payload` key
        // whose value is a URL-encoded JSON string.
        IFormCollection form = await req.ReadFormAsync();
        string? rawPayload = form["payload"].FirstOrDefault();

        if (string.IsNullOrEmpty(rawPayload))
        {
            logger.LogWarning("Slack interactive handler: missing payload field.");
            return new BadRequestObjectResult("Missing payload.");
        }

        using JsonDocument payloadDoc = JsonDocument.Parse(rawPayload);
        JsonElement root = payloadDoc.RootElement;

        // ── Modal view submission ─────────────────────────────────────────────
        string payloadType = root.TryGetProperty("type", out JsonElement typeEl)
            ? typeEl.GetString() ?? string.Empty
            : string.Empty;

        if (payloadType == "view_submission")
        {
            return await HandleModalSubmission(root, durableClient, logger);
        }

        // ── Block Kit button action ───────────────────────────────────────────
        // Extract the first action's action_id and value (which encodes the instanceId).
        if (!root.TryGetProperty("actions", out JsonElement actionsEl)
            || actionsEl.GetArrayLength() == 0)
        {
            logger.LogWarning("Slack interactive handler: no actions in payload.");
            return new OkResult(); // ACK to Slack so it doesn't retry
        }

        JsonElement action    = actionsEl[0];
        string actionId   = action.TryGetProperty("action_id",  out JsonElement aid)  ? aid.GetString()  ?? string.Empty : string.Empty;
        string instanceId = action.TryGetProperty("value",      out JsonElement val)  ? val.GetString()  ?? string.Empty : string.Empty;
        string triggerId  = root.TryGetProperty("trigger_id",   out JsonElement trig) ? trig.GetString() ?? string.Empty : string.Empty;
        string userId     = root.TryGetProperty("user",         out JsonElement user) &&
                            user.TryGetProperty("id",           out JsonElement uid)  ? uid.GetString()  ?? string.Empty : string.Empty;

        if (string.IsNullOrEmpty(instanceId))
        {
            logger.LogWarning("Slack interactive handler: action value (instanceId) is empty.");
            return new OkResult();
        }

        // ── provide_ride_details: open a modal so the user can enter locations ─
        if (actionId == "provide_ride_details")
        {
            if (string.IsNullOrEmpty(triggerId))
            {
                logger.LogWarning("Slack interactive handler: trigger_id missing — cannot open modal.");
                return new OkResult();
            }

            await OpenRideDetailsModal(httpFactory, triggerId, instanceId, logger);
            // Returning an empty 200 clears the button's loading state.
            return new OkResult();
        }

        // ── track_driver: start a new status-check orchestration ──────────────
        // The button value encodes {rideId}|{channelId}|{threadTs}.
        if (actionId == "track_driver")
        {
            string[] parts     = instanceId.Split('|', 3);
            string rideId      = parts.Length > 0 ? parts[0] : string.Empty;
            string channelId   = parts.Length > 1 ? parts[1] : string.Empty;
            string threadTs    = parts.Length > 2 ? parts[2] : string.Empty;

            if (string.IsNullOrEmpty(rideId) || string.IsNullOrEmpty(channelId))
            {
                logger.LogWarning("track_driver: could not parse rideId/channelId from value '{Value}'", instanceId);
                return new OkResult();
            }

            var statusInput = new SlackInput(
                UserMessage: $"where is the driver for ride {rideId}",
                UserName:    userId,
                ChannelId:   channelId,
                ThreadTs:    string.IsNullOrEmpty(threadTs) ? null : threadTs);

            string newInstanceId = await durableClient.ScheduleNewOrchestrationInstanceAsync(
                orchestratorName: "SlackOrchestration",
                input: statusInput);

            logger.LogInformation(
                "Started status-check SlackOrchestration {InstanceId} for ride {RideId} via track_driver button.",
                newInstanceId, rideId);

            return new OkObjectResult(new { text = ":hourglass_flowing_sand: Checking driver status..." });
        }

        // ── confirm_booking / cancel_booking ──────────────────────────────────
        // ── Raise the external event to unblock the waiting orchestration ──────
        bool approved = actionId == "confirm_booking";
        var decision  = new ApprovalDecision(approved, userId);

        await durableClient.RaiseEventAsync(instanceId, "RideApproval", decision);

        logger.LogInformation(
            "Raised RideApproval event on instance {InstanceId}: Approved={Approved}, UserId={UserId}",
            instanceId, approved, userId);

        // Acknowledge to Slack immediately; the orchestration will post the follow-up reply.
        return new OkObjectResult(new { text = approved ? ":hourglass_flowing_sand: Confirming your booking..." : ":x: Cancelling booking..." });
    }

    // ── Modal helpers ─────────────────────────────────────────────────────────

    /// <summary>
    /// Opens a Slack modal with two <c>plain_text_input</c> blocks for pickup and dropoff.
    /// The durable orchestration <c>instanceId</c> is stored in <c>private_metadata</c>
    /// so the view_submission handler can raise the external event on the right instance.
    /// </summary>
    private static async Task OpenRideDetailsModal(
        IHttpClientFactory httpFactory,
        string triggerId,
        string instanceId,
        ILogger logger)
    {
        string botToken = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN") ?? string.Empty;
        if (string.IsNullOrEmpty(botToken))
        {
            logger.LogWarning("SLACK_BOT_TOKEN missing — cannot open ride-details modal.");
            return;
        }

        var view = new
        {
            type             = "modal",
            callback_id      = "ride_details_modal",
            private_metadata = instanceId,
            title            = new { type = "plain_text", text = "Ride Details" },
            submit           = new { type = "plain_text", text = "Book Ride" },
            close            = new { type = "plain_text", text = "Cancel" },
            blocks = new object[]
            {
                new
                {
                    type     = "input",
                    block_id = "pickup_block",
                    label    = new { type = "plain_text", text = "Pickup location" },
                    element  = new
                    {
                        type        = "plain_text_input",
                        action_id   = "pickup_input",
                        placeholder = new { type = "plain_text", text = "e.g. Downtown Manhattan" },
                    },
                },
                new
                {
                    type     = "input",
                    block_id = "dropoff_block",
                    label    = new { type = "plain_text", text = "Dropoff location" },
                    element  = new
                    {
                        type        = "plain_text_input",
                        action_id   = "dropoff_input",
                        placeholder = new { type = "plain_text", text = "e.g. JFK Airport" },
                    },
                },
            },
        };

        using HttpClient http = httpFactory.CreateClient("slack");
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", botToken);

        HttpResponseMessage response =
            await http.PostAsJsonAsync("https://slack.com/api/views.open",
                new { trigger_id = triggerId, view });

        string json = await response.Content.ReadAsStringAsync();
        using JsonDocument doc = JsonDocument.Parse(json);
        bool ok = doc.RootElement.TryGetProperty("ok", out JsonElement okEl) && okEl.GetBoolean();
        if (!ok)
        {
            string error = doc.RootElement.TryGetProperty("error", out JsonElement errEl)
                ? errEl.GetString() ?? "unknown" : "unknown";
            logger.LogError("views.open failed: {Error} — {Json}", error, json);
        }
        else
        {
            logger.LogInformation("Ride-details modal opened for instance {InstanceId}", instanceId);
        }
    }

    /// <summary>
    /// Handles a Slack <c>view_submission</c> callback from the ride-details modal.
    /// Parses pickup and dropoff from <c>view.state.values</c>, then raises the
    /// <c>RideDetailsProvided</c> external event on the waiting durable orchestration.
    /// </summary>
    private static async Task<IActionResult> HandleModalSubmission(
        JsonElement root,
        DurableTaskClient durableClient,
        ILogger logger)
    {
        // Validate this is our modal.
        string callbackId = root.TryGetProperty("view", out JsonElement viewEl) &&
                            viewEl.TryGetProperty("callback_id", out JsonElement cbEl)
            ? cbEl.GetString() ?? string.Empty : string.Empty;

        if (callbackId != "ride_details_modal")
        {
            logger.LogInformation("Ignoring view_submission for callback_id '{CallbackId}'", callbackId);
            return new OkResult();
        }

        // Extract instanceId from private_metadata.
        string instanceId = viewEl.TryGetProperty("private_metadata", out JsonElement pmEl)
            ? pmEl.GetString() ?? string.Empty : string.Empty;

        if (string.IsNullOrEmpty(instanceId))
        {
            logger.LogWarning("Modal submission: private_metadata (instanceId) is empty.");
            return new OkResult();
        }

        // Parse state values.
        if (!viewEl.TryGetProperty("state",  out JsonElement stateEl) ||
            !stateEl.TryGetProperty("values", out JsonElement valuesEl))
        {
            logger.LogWarning("Modal submission: missing state.values.");
            return new OkResult();
        }

        string pickup  = valuesEl.TryGetProperty("pickup_block",  out JsonElement pb) &&
                         pb.TryGetProperty("pickup_input",         out JsonElement pi) &&
                         pi.TryGetProperty("value",                out JsonElement pv)
            ? pv.GetString() ?? string.Empty : string.Empty;

        string dropoff = valuesEl.TryGetProperty("dropoff_block", out JsonElement db) &&
                         db.TryGetProperty("dropoff_input",        out JsonElement di) &&
                         di.TryGetProperty("value",                out JsonElement dv)
            ? dv.GetString() ?? string.Empty : string.Empty;

        if (string.IsNullOrEmpty(pickup) || string.IsNullOrEmpty(dropoff))
        {
            // Return a Block Kit validation error inside the modal.
            var errors = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(pickup))  errors["pickup_block"]  = "Pickup location is required.";
            if (string.IsNullOrEmpty(dropoff)) errors["dropoff_block"] = "Dropoff location is required.";
            return new OkObjectResult(new { response_action = "errors", errors });
        }

        var details = new RideDetailsInput(pickup, dropoff);
        await durableClient.RaiseEventAsync(instanceId, "RideDetailsProvided", details);

        logger.LogInformation(
            "Raised RideDetailsProvided event on instance {InstanceId}: Pickup='{Pickup}', Dropoff='{Dropoff}'",
            instanceId, pickup, dropoff);

        // Returning an empty 200 (no response_action) closes the modal automatically.
        return new OkResult();
    }
    // Slack HMAC-SHA256 request signature verification
    // https://api.slack.com/authentication/verifying-requests-from-slack
    // (Duplicated from SlackTrigger — consider extracting to a shared helper.)
    // ──────────────────────────────────────────────────────────────────────────
    private static bool VerifySlackSignature(
        string signingSecret, string timestamp, string body, string signature)
    {
        if (string.IsNullOrEmpty(signingSecret)
            || string.IsNullOrEmpty(timestamp)
            || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        // Reject timestamps older than 5 minutes to prevent replay attacks.
        if (long.TryParse(timestamp, out long ts)
            && Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts) > 300)
        {
            return false;
        }

        byte[] key  = Encoding.UTF8.GetBytes(signingSecret);
        byte[] data = Encoding.UTF8.GetBytes($"v0:{timestamp}:{body}");
        byte[] hash = HMACSHA256.HashData(key, data);
        string expected = $"v0={Convert.ToHexString(hash).ToLowerInvariant()}";

        // Constant-time comparison prevents timing-based attacks.
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signature));
    }
}
