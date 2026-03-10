using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using RemediationApi.Models;
using RemediationApi.Services;

namespace RemediationApi.Functions;

/// <summary>
/// HTTP trigger functions for remediation lifecycle under <c>/api/claims/{id}/remediation</c>.
/// </summary>
public sealed class RemediationHttpFunctions
{
    private readonly Database _db;
    private readonly ILogger<RemediationHttpFunctions> _logger;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public RemediationHttpFunctions(Database db, ILogger<RemediationHttpFunctions> logger)
    {
        _db = db;
        _logger = logger;
    }

    // ---------------------------------------------------------------------------
    // GET /api/claims/{id}/remediation/status
    // ---------------------------------------------------------------------------

    [Function(nameof(GetRemediationStatus))]
    public async Task<IActionResult> GetRemediationStatus(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "claims/{id}/remediation/status")] HttpRequest req,
        string id)
    {
        _logger.LogInformation("GetRemediationStatus called. claimId: {ClaimId}", id);

        Claim? claim = await _db.GetClaimAsync(id);
        if (claim is null)
        {
            _logger.LogWarning("GetRemediationStatus: claim {ClaimId} not found.", id);
            return new NotFoundObjectResult(new { error = $"Claim '{id}' not found." });
        }

        ActiveRemediation? remediation = await _db.GetRemediationAsync(id);
        if (remediation is null)
        {
            _logger.LogWarning("GetRemediationStatus: no remediation for claim {ClaimId}.", id);
            return new NotFoundObjectResult(new { error = $"No remediation found for claim '{id}'." });
        }

        return new OkObjectResult(ToEnvelope(remediation));
    }

    // ---------------------------------------------------------------------------
    // POST /api/claims/{id}/remediation
    // ---------------------------------------------------------------------------

    [Function(nameof(StartRemediation))]
    public async Task<IActionResult> StartRemediation(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "claims/{id}/remediation")] HttpRequest req,
        string id)
    {
        _logger.LogInformation("StartRemediation called. claimId: {ClaimId}", id);

        Claim? claim = await _db.GetClaimAsync(id);
        if (claim is null)
        {
            _logger.LogWarning("StartRemediation: claim {ClaimId} not found.", id);
            return new NotFoundObjectResult(new { error = $"Claim '{id}' not found." });
        }

        StartRemediationRequest? request;
        string rawBody;
        try
        {
            req.EnableBuffering();
            using var reader = new StreamReader(req.Body, leaveOpen: true);
            rawBody = await reader.ReadToEndAsync();
            req.Body.Position = 0;

            request = JsonSerializer.Deserialize<StartRemediationRequest>(rawBody, _jsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "StartRemediation: invalid JSON body.");
            return new BadRequestObjectResult(new { error = "Invalid JSON body." });
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Type))
            return new BadRequestObjectResult(new { error = "type and version are required." });

        // Extract the raw payload JSON string from the body to store in SQLite.
        string payloadJson = "{}";
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            if (doc.RootElement.TryGetProperty("payload", out JsonElement payloadEl))
                payloadJson = payloadEl.GetRawText();
        }
        catch { /* keep default empty object */ }

        var now = DateTimeOffset.UtcNow;
        var remediation = new ActiveRemediation(
            ClaimId: id,
            Type: request.Type,
            Version: request.Version,
            Status: "InProgress",
            Payload: payloadJson,
            Result: null,
            StartedAt: now,
            CompletedAt: null);

        await _db.UpsertRemediationAsync(remediation);

        // Update the claim to record the remediation type/version and move it to InProgress.
        var updatedClaim = claim with
        {
            Status = "InProgress",
            RemediationType = request.Type,
            RemediationVersion = request.Version,
            UpdatedAt = now,
        };
        await _db.UpdateClaimAsync(updatedClaim);

        _logger.LogInformation(
            "StartRemediation: claim {ClaimId} remediation started. type={Type} version={Version}",
            id, request.Type, request.Version);

        return new OkObjectResult(ToEnvelope(remediation));
    }

    // ---------------------------------------------------------------------------
    // POST /api/claims/{id}/remediation/complete
    // ---------------------------------------------------------------------------

    [Function(nameof(CompleteRemediation))]
    public async Task<IActionResult> CompleteRemediation(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "claims/{id}/remediation/complete")] HttpRequest req,
        string id)
    {
        _logger.LogInformation("CompleteRemediation called. claimId: {ClaimId}", id);

        Claim? claim = await _db.GetClaimAsync(id);
        if (claim is null)
        {
            _logger.LogWarning("CompleteRemediation: claim {ClaimId} not found.", id);
            return new NotFoundObjectResult(new { error = $"Claim '{id}' not found." });
        }

        ActiveRemediation? existing = await _db.GetRemediationAsync(id);
        if (existing is null)
        {
            _logger.LogWarning("CompleteRemediation: no remediation for claim {ClaimId}.", id);
            return new NotFoundObjectResult(new { error = $"No active remediation for claim '{id}'." });
        }

        // Extract the raw output JSON string.
        string outputJson = "{}";
        try
        {
            req.EnableBuffering();
            using var reader = new StreamReader(req.Body, leaveOpen: true);
            string rawBody = await reader.ReadToEndAsync();
            req.Body.Position = 0;

            using var doc = JsonDocument.Parse(rawBody);
            if (doc.RootElement.TryGetProperty("output", out JsonElement outputEl))
                outputJson = outputEl.GetRawText();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "CompleteRemediation: invalid JSON body.");
            return new BadRequestObjectResult(new { error = "Invalid JSON body." });
        }

        var now = DateTimeOffset.UtcNow;
        var completed = existing with
        {
            Status = "Completed",
            Result = outputJson,
            CompletedAt = now,
        };

        await _db.UpsertRemediationAsync(completed);

        var updatedClaim = claim with
        {
            Status = "Completed",
            UpdatedAt = now,
        };
        await _db.UpdateClaimAsync(updatedClaim);

        _logger.LogInformation(
            "CompleteRemediation: claim {ClaimId} remediation completed.", id);

        return new OkObjectResult(ToEnvelope(completed));
    }

    // ---------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------

    /// <summary>Shapes an <see cref="ActiveRemediation"/> into the envelope the frontend expects.</summary>
    private static object ToEnvelope(ActiveRemediation r) => new
    {
        claimId = r.ClaimId,
        type = r.Type,
        version = r.Version,
        status = r.Status,
        payload = ParseJson(r.Payload),
        result = r.Result is not null ? (object?)ParseJson(r.Result) : null,
        startedAt = r.StartedAt,
        completedAt = r.CompletedAt,
    };

    private static JsonElement ParseJson(string json)
    {
        try { return JsonDocument.Parse(json).RootElement.Clone(); }
        catch { return JsonDocument.Parse("{}").RootElement.Clone(); }
    }
}
