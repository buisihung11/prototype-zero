using System.Security.Cryptography;
using System.Text;
using FlichClone.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;
using SlackNet.Interaction;

namespace FlichClone.Functions;

/// <summary>
/// Handles incoming Slack slash commands (e.g. <c>/ride book me a cab from downtown to JFK</c>).
///
/// Flow:
///   1. Verify the Slack request signature (HMAC-SHA256) to authenticate the request.
///   2. Parse the slash command form body.
///   3. Schedule a <c>SlackOrchestration</c> durable orchestration.
///   4. Return an immediate ephemeral ACK (&lt;100 ms) to satisfy Slack's 3-second timeout.
///
/// All Slack API calls (posting the visible message + threaded reply) happen
/// asynchronously inside the orchestration, never here.
/// </summary>
public static class SlackTrigger
{
    [Function(nameof(SlackSlashCommand))]
    public static async Task<IActionResult> SlackSlashCommand(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "slack/command")] HttpRequest req,
        [DurableClient] DurableTaskClient durableClient,
        FunctionContext ctx)
    {
        ILogger logger = ctx.GetLogger(nameof(SlackTrigger));
        string signingSecret = Environment.GetEnvironmentVariable("SLACK_SIGNING_SECRET") ?? string.Empty;

        // Buffer the body so we can read it twice:
        //   once for HMAC-SHA256 signature verification, once for form parsing.
        req.EnableBuffering();
        string body = await new StreamReader(req.Body, leaveOpen: true).ReadToEndAsync();
        req.Body.Position = 0;

        // ── Signature verification ──────────────────────────────────────────
        string timestamp = req.Headers["X-Slack-Request-Timestamp"].FirstOrDefault() ?? string.Empty;
        string signature = req.Headers["X-Slack-Signature"].FirstOrDefault() ?? string.Empty;

        if (!VerifySlackSignature(signingSecret, timestamp, body, signature))
        {
            logger.LogWarning("Slack signature verification failed — rejecting request.");
            return new UnauthorizedResult();
        }

        // ── Parse slash command ─────────────────────────────────────────────
        IFormCollection form = await req.ReadFormAsync();

        // Use SlackNet's SlashCommand model to hold the parsed fields.
        var command = new SlashCommand
        {
            Command     = form["command"].FirstOrDefault()      ?? "/ride",
            Text        = form["text"].FirstOrDefault()         ?? string.Empty,
            ResponseUrl = form["response_url"].FirstOrDefault() ?? string.Empty,
            UserId      = form["user_id"].FirstOrDefault()      ?? string.Empty,
            UserName    = form["user_name"].FirstOrDefault()    ?? "anonymous",
            ChannelId   = form["channel_id"].FirstOrDefault()   ?? string.Empty,
            ChannelName = form["channel_name"].FirstOrDefault() ?? string.Empty,
            TriggerId   = form["trigger_id"].FirstOrDefault()   ?? string.Empty,
            TeamId      = form["team_id"].FirstOrDefault()      ?? string.Empty,
            TeamDomain  = form["team_domain"].FirstOrDefault()  ?? string.Empty,
        };

        if (string.IsNullOrWhiteSpace(command.Text))
        {
            return new OkObjectResult(new
            {
                response_type = "ephemeral",
                text = "Usage: `/ride <your request>` — e.g. `/ride book a cab from downtown to the airport`",
            });
        }

        // ── Start orchestration ─────────────────────────────────────────
        // PostThreadStarter (makes the command visible in Slack) and PostSlackReply
        // both run asynchronously inside the orchestration — never in this trigger.
        var input = new SlackInput(command.Text, command.UserName, command.ChannelId);
        string instanceId = await durableClient.ScheduleNewOrchestrationInstanceAsync(
            orchestratorName: "SlackOrchestration",
            input: input);

        logger.LogInformation(
            "Started SlackOrchestration {InstanceId} for @{UserName} in channel {ChannelId}.",
            instanceId, command.UserName, command.ChannelId);

        // Immediate ephemeral ACK — Slack requires a response within 3 seconds.
        // We return here with no Slack API calls made, so this is always <100 ms.
        return new OkObjectResult(new
        {
            response_type = "ephemeral",
            text = ":hourglass_flowing_sand: On it! The result will appear in a thread shortly.",
        });
    }

    // ──────────────────────────────────────────────────────────────────────────────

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
