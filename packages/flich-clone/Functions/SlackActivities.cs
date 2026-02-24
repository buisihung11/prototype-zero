using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FlichClone.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace FlichClone.Functions;

/// <summary>
/// Activity functions for Slack integration.
///
/// Non-static class to support <see cref="IHttpClientFactory"/> constructor injection —
/// required for posting deferred responses back to Slack via <c>response_url</c>.
/// The class is registered automatically by the Azure Functions isolated-worker host
/// because it contains at least one <c>[Function]</c>-decorated method.
/// </summary>
public sealed class SlackActivities
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<SlackActivities> _logger;

    public SlackActivities(IHttpClientFactory httpFactory, ILogger<SlackActivities> logger)
    {
        _httpFactory = httpFactory;
        _logger      = logger;
    }

    /// <summary>
    /// Posts a visible <c>in_channel</c> message announcing the user's command, starting
    /// the Slack thread.  Returns the message <c>ts</c> which is used as <c>thread_ts</c>
    /// for the reply.  Must be the first activity called by the orchestration.
    /// </summary>
    [Function(nameof(PostThreadStarter))]
    public async Task<string> PostThreadStarter(
        [ActivityTrigger] SlackThreadStarterPayload payload)
    {
        string botToken = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN") ?? string.Empty;

        if (string.IsNullOrEmpty(botToken) || string.IsNullOrEmpty(payload.ChannelId))
        {
            _logger.LogWarning("SLACK_BOT_TOKEN or ChannelId missing — thread starter skipped.");
            return string.Empty;
        }

        using HttpClient http = _httpFactory.CreateClient("slack");
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", botToken);

        var body = new
        {
            channel = payload.ChannelId,
            text    = $"*@{payload.UserName}* asked: _{payload.CommandText}_",
        };

        HttpResponseMessage response =
            await http.PostAsJsonAsync("https://slack.com/api/chat.postMessage", body);

        string json = await response.Content.ReadAsStringAsync();
        using JsonDocument doc = JsonDocument.Parse(json);

        // Slack ALWAYS returns HTTP 200 — success is determined by ok:true in the body.
        bool ok = doc.RootElement.TryGetProperty("ok", out JsonElement okEl) && okEl.GetBoolean();
        if (!ok)
        {
            string error = doc.RootElement.TryGetProperty("error", out JsonElement errEl)
                ? errEl.GetString() ?? "unknown"
                : "unknown";
            _logger.LogError("Thread starter chat.postMessage failed: {Error} — full response: {Json}", error, json);
            return string.Empty;
        }

        if (doc.RootElement.TryGetProperty("ts", out JsonElement tsEl))
        {
            string ts = tsEl.GetString() ?? string.Empty;
            _logger.LogInformation("Thread starter posted, ts={Ts}", ts);
            return ts;
        }

        _logger.LogWarning("Thread starter: ok=true but no ts field in response: {Json}", json);
        return string.Empty;
    }

    /// <summary>
    /// Posts a Block Kit message into the Slack thread showing the booking preview with
    /// Confirm / Cancel action buttons.  The orchestration <c>instanceId</c> is embedded in
    /// each button's <c>value</c> so the interactive handler can route the click back to
    /// the correct durable orchestration via <c>RaiseEventAsync</c>.
    /// </summary>
    [Function(nameof(PostApprovalBlock))]
    public async Task PostApprovalBlock(
        [ActivityTrigger] SlackApprovalPayload payload)
    {
        string botToken = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN") ?? string.Empty;

        if (string.IsNullOrEmpty(botToken) || string.IsNullOrEmpty(payload.ChannelId))
        {
            _logger.LogWarning("SLACK_BOT_TOKEN or ChannelId missing — approval block skipped.");
            return;
        }

        var r = payload.Booking;
        var body = new
        {
            channel   = payload.ChannelId,
            thread_ts = string.IsNullOrEmpty(payload.ThreadTs) ? (string?)null : payload.ThreadTs,
            text      = $"Confirm your ride from {r.Request.Pickup} to {r.Request.Dropoff}?",
            blocks = new object[]
            {
                new
                {
                    type = "section",
                    text = new
                    {
                        type = "mrkdwn",
                        text = $"*:taxi: Confirm your ride?*\n*From:* {r.Request.Pickup}\n*To:* {r.Request.Dropoff}\n*Driver:* {r.AssignedDriver.Name} — currently at _{r.AssignedDriver.Location}_\n*Fare:* ${r.Fare.TotalFare:F2} {r.Fare.Currency} (surge ×{r.Fare.SurgeFactor:F1})\n*Ride ID:* `{r.RideId}`",
                    },
                },
                new
                {
                    type = "actions",
                    elements = new object[]
                    {
                        new
                        {
                            type      = "button",
                            text      = new { type = "plain_text", text = ":white_check_mark: Confirm Booking", emoji = true },
                            style     = "primary",
                            action_id = "confirm_booking",
                            value     = payload.InstanceId,
                        },
                        new
                        {
                            type      = "button",
                            text      = new { type = "plain_text", text = ":x: Cancel", emoji = true },
                            style     = "danger",
                            action_id = "cancel_booking",
                            value     = payload.InstanceId,
                        },
                    },
                },
            },
        };

        using HttpClient http = _httpFactory.CreateClient("slack");
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", botToken);

        HttpResponseMessage response =
            await http.PostAsJsonAsync("https://slack.com/api/chat.postMessage", body);

        string json = await response.Content.ReadAsStringAsync();
        using JsonDocument doc = JsonDocument.Parse(json);

        bool ok = doc.RootElement.TryGetProperty("ok", out JsonElement okEl) && okEl.GetBoolean();
        if (!ok)
        {
            string error = doc.RootElement.TryGetProperty("error", out JsonElement errEl)
                ? errEl.GetString() ?? "unknown"
                : "unknown";
            _logger.LogError("PostApprovalBlock chat.postMessage failed: {Error} — {Json}", error, json);
            throw new InvalidOperationException($"Slack chat.postMessage (approval block) failed: {error}");
        }

        _logger.LogInformation("Approval block posted for instance {InstanceId}", payload.InstanceId);
    }

    /// <summary>
    /// started the conversation in Slack, using the Slack Web API <c>chat.postMessage</c>
    /// with <c>thread_ts</c>.  Falls back to a direct channel post when
    /// <c>ThreadTs</c> is empty (e.g. bot token was unavailable at request time).
    /// </summary>
    [Function(nameof(PostSlackReply))]
    public async Task PostSlackReply(
        [ActivityTrigger] SlackReplyPayload payload)
    {
        string botToken = Environment.GetEnvironmentVariable("SLACK_BOT_TOKEN") ?? string.Empty;

        if (string.IsNullOrEmpty(botToken) || string.IsNullOrEmpty(payload.ChannelId))
        {
            _logger.LogWarning("SLACK_BOT_TOKEN or ChannelId missing — skipping Slack reply.");
            return;
        }

        // Post the result as a reply inside the thread started by PostThreadStarterAsync.
        // When ThreadTs is empty (no thread was created) the message goes to the channel root.
        var body = new
        {
            channel   = payload.ChannelId,
            thread_ts = string.IsNullOrEmpty(payload.ThreadTs) ? (string?)null : payload.ThreadTs,
            text      = payload.Text,
        };

        using HttpClient http = _httpFactory.CreateClient("slack");
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", botToken);

        HttpResponseMessage response =
            await http.PostAsJsonAsync("https://slack.com/api/chat.postMessage", body);

        string json = await response.Content.ReadAsStringAsync();
        using JsonDocument doc = JsonDocument.Parse(json);

        // Slack ALWAYS returns HTTP 200 — success is determined by ok:true in the body.
        bool ok = doc.RootElement.TryGetProperty("ok", out JsonElement okEl) && okEl.GetBoolean();
        if (ok)
        {
            _logger.LogInformation("Slack threaded reply posted successfully.");
            return;
        }

        string error = doc.RootElement.TryGetProperty("error", out JsonElement errEl)
            ? errEl.GetString() ?? "unknown"
            : "unknown";

        _logger.LogError("Slack reply chat.postMessage failed: {Error} — full response: {Json}", error, json);

        // Throw so the Durable Functions runtime retries the activity automatically.
        throw new InvalidOperationException($"Slack chat.postMessage failed: {error}");
    }
}
