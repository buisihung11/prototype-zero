using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlichClone.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;

namespace FlichClone.Functions;

/// <summary>
/// Handles interactive Slack payload callbacks — specifically button clicks from Block Kit
/// approval messages sent by <see cref="SlackActivities.PostApprovalBlock"/>.
///
/// Flow:
///   1. Verify the Slack request signature (HMAC-SHA256).
///   2. URL-decode and parse the <c>payload</c> form field (JSON).
///   3. Extract <c>action_id</c> and <c>value</c> (durable orchestration instanceId).
///   4. Raise the <c>RideApproval</c> external event on the waiting orchestration.
///   5. Return an immediate <c>200 OK</c> to satisfy Slack's 3-second timeout.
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

        // Extract the first action's action_id and value (which encodes the instanceId).
        if (!root.TryGetProperty("actions", out JsonElement actionsEl)
            || actionsEl.GetArrayLength() == 0)
        {
            logger.LogWarning("Slack interactive handler: no actions in payload.");
            return new OkResult(); // ACK to Slack so it doesn't retry
        }

        JsonElement action = actionsEl[0];
        string actionId  = action.TryGetProperty("action_id",  out JsonElement aid)  ? aid.GetString()  ?? string.Empty : string.Empty;
        string instanceId = action.TryGetProperty("value",      out JsonElement val)  ? val.GetString()  ?? string.Empty : string.Empty;
        string userId    = root.TryGetProperty("user",          out JsonElement user) &&
                           user.TryGetProperty("id",            out JsonElement uid)  ? uid.GetString()  ?? string.Empty : string.Empty;

        if (string.IsNullOrEmpty(instanceId))
        {
            logger.LogWarning("Slack interactive handler: action value (instanceId) is empty.");
            return new OkResult();
        }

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

    // ──────────────────────────────────────────────────────────────────────────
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
