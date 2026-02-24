using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlichClone.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;

namespace FlichClone.Functions;

/// <summary>
/// Handles incoming Slack Events API callbacks — specifically <c>app_mention</c> events
/// so users can @mention the bot inside threads (where slash commands are not supported).
///
/// Flow:
///   1. Handle the one-time <c>url_verification</c> challenge Slack sends on first setup.
///   2. Verify the Slack request signature (HMAC-SHA256) to authenticate the request.
///   3. Parse the <c>app_mention</c> event, stripping the bot mention tag from the text.
///   4. Schedule a <c>SlackOrchestration</c> passing the existing <c>thread_ts</c> so the
///      reply lands inside the correct thread rather than starting a new one.
///   5. Return an immediate HTTP 200 to satisfy Slack's 3-second timeout.
///
/// Slack App setup (dashboard):
///   • Event Subscriptions → Request URL: <c>https://&lt;host&gt;/api/slack/events</c>
///   • Subscribe to bot events: add <c>app_mention</c>
///   • OAuth &amp; Permissions → Bot Token Scopes: add <c>app_mentions:read</c>
/// </summary>
public static class SlackEventHandler
{
    // Matches a Slack user/bot mention like <@U012AB3CD> anywhere in the message text.
    private static readonly Regex _mentionPattern =
        new(@"<@[A-Z0-9]+>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    [Function(nameof(SlackEventCallback))]
    public static async Task<IActionResult> SlackEventCallback(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "slack/events")] HttpRequest req,
        [DurableClient] DurableTaskClient durableClient,
        FunctionContext ctx)
    {
        ILogger logger = ctx.GetLogger(nameof(SlackEventHandler));
        string signingSecret = Environment.GetEnvironmentVariable("SLACK_SIGNING_SECRET") ?? string.Empty;

        // Buffer the body so we can read it twice:
        //   once for HMAC-SHA256 signature verification, once for JSON parsing.
        req.EnableBuffering();
        string body = await new StreamReader(req.Body, leaveOpen: true).ReadToEndAsync();
        req.Body.Position = 0;

        // ── url_verification challenge ───────────────────────────────────────
        // Slack sends this when you first register the Events API URL.
        // Respond before signature verification — Slack uses a different format here.
        using JsonDocument doc = JsonDocument.Parse(body);
        JsonElement root = doc.RootElement;

        if (root.TryGetProperty("type", out JsonElement rootTypeEl)
            && rootTypeEl.GetString() == "url_verification")
        {
            string challenge = root.TryGetProperty("challenge", out JsonElement challengeEl)
                ? challengeEl.GetString() ?? string.Empty
                : string.Empty;

            logger.LogInformation("Slack url_verification challenge received and echoed back.");
            return new OkObjectResult(new { challenge });
        }

        // ── Signature verification ──────────────────────────────────────────
        string timestamp = req.Headers["X-Slack-Request-Timestamp"].FirstOrDefault() ?? string.Empty;
        string signature = req.Headers["X-Slack-Signature"].FirstOrDefault() ?? string.Empty;

        if (!VerifySlackSignature(signingSecret, timestamp, body, signature))
        {
            logger.LogWarning("Slack event handler: signature verification failed — rejecting request.");
            return new UnauthorizedResult();
        }

        // ── Guard: only handle event_callback envelopes ──────────────────────
        string payloadType = root.TryGetProperty("type", out JsonElement payloadTypeEl)
            ? payloadTypeEl.GetString() ?? string.Empty
            : string.Empty;

        if (payloadType != "event_callback")
        {
            // ACK any other envelope types so Slack doesn't retry them.
            return new OkResult();
        }

        if (!root.TryGetProperty("event", out JsonElement eventEl))
        {
            logger.LogWarning("Slack event handler: 'event_callback' envelope missing 'event' property.");
            return new OkResult();
        }

        string eventType = eventEl.TryGetProperty("type", out JsonElement eventTypeEl)
            ? eventTypeEl.GetString() ?? string.Empty
            : string.Empty;

        if (eventType != "app_mention")
        {
            // Only process app_mention; ACK everything else without starting an orchestration.
            return new OkResult();
        }

        // ── Extract app_mention fields ───────────────────────────────────────
        string rawText   = eventEl.TryGetProperty("text",    out JsonElement textEl)    ? textEl.GetString()    ?? string.Empty : string.Empty;
        string userId    = eventEl.TryGetProperty("user",    out JsonElement userEl)    ? userEl.GetString()    ?? string.Empty : string.Empty;
        string channelId = eventEl.TryGetProperty("channel", out JsonElement channelEl) ? channelEl.GetString() ?? string.Empty : string.Empty;

        // thread_ts is present when the message is posted inside an existing thread.
        // Fall back to the message's own ts for root-level mentions.
        string threadTs = eventEl.TryGetProperty("thread_ts", out JsonElement threadTsEl)
            ? threadTsEl.GetString() ?? string.Empty
            : (eventEl.TryGetProperty("ts", out JsonElement tsEl) ? tsEl.GetString() ?? string.Empty : string.Empty);

        // Strip all <@UXXXXXXXX> mention tags so the AI agents receive clean text.
        string userMessage = _mentionPattern.Replace(rawText, string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(userMessage))
        {
            logger.LogInformation(
                "app_mention from user {UserId} in channel {ChannelId} had no text after stripping mention — ignoring.",
                userId, channelId);
            return new OkResult();
        }

        // ── Deduplicate retries via Slack's event_id ─────────────────────────
        // Slack retries events that don't receive a timely 200 response.
        // Using the event_id as the durable instanceId makes the schedule idempotent:
        // a second attempt with the same event_id will simply find the already-running
        // orchestration and return without starting a duplicate.
        string eventId = root.TryGetProperty("event_id", out JsonElement eventIdEl)
            ? eventIdEl.GetString() ?? Guid.NewGuid().ToString()
            : Guid.NewGuid().ToString();

        // ── Start orchestration ─────────────────────────────────────────────
        // Passing ThreadTs instructs SlackOrchestration to skip PostThreadStarter
        // and reply directly into the existing thread.
        var input = new SlackInput(
            UserMessage: userMessage,
            UserName:    userId,
            ChannelId:   channelId,
            ThreadTs:    threadTs);

        string instanceId = await durableClient.ScheduleNewOrchestrationInstanceAsync(
            orchestratorName: "SlackOrchestration",
            input: input,
            options: new StartOrchestrationOptions { InstanceId = $"mention-{eventId}" });

        logger.LogInformation(
            "Started SlackOrchestration {InstanceId} for user {UserId} " +
            "in channel {ChannelId} thread {ThreadTs} via app_mention.",
            instanceId, userId, channelId, threadTs);

        // Immediately ACK — Slack requires a 200 within 3 seconds.
        return new OkResult();
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Slack HMAC-SHA256 request signature verification
    // https://api.slack.com/authentication/verifying-requests-from-slack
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
