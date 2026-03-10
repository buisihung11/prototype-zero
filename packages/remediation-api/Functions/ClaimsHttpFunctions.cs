using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using RemediationApi.Models;
using RemediationApi.Services;

namespace RemediationApi.Functions;

/// <summary>
/// HTTP trigger functions for <c>/api/claims</c> CRUD operations.
/// </summary>
public sealed class ClaimsHttpFunctions
{
    private readonly Database _db;
    private readonly ILogger<ClaimsHttpFunctions> _logger;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public ClaimsHttpFunctions(Database db, ILogger<ClaimsHttpFunctions> logger)
    {
        _db = db;
        _logger = logger;
    }

    // ---------------------------------------------------------------------------
    // GET /api/claims?status=<optional>
    // ---------------------------------------------------------------------------

    [Function(nameof(GetClaims))]
    public async Task<IActionResult> GetClaims(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "claims")] HttpRequest req)
    {
        string? status = req.Query["status"].FirstOrDefault();
        _logger.LogInformation("GetClaims called. status filter: {Status}", status ?? "(none)");

        List<Claim> claims = await _db.GetClaimsAsync(status);
        return new OkObjectResult(claims);
    }

    // ---------------------------------------------------------------------------
    // GET /api/claims/{id}
    // ---------------------------------------------------------------------------

    [Function(nameof(GetClaim))]
    public async Task<IActionResult> GetClaim(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "claims/{id}")] HttpRequest req,
        string id)
    {
        _logger.LogInformation("GetClaim called. id: {ClaimId}", id);

        Claim? claim = await _db.GetClaimAsync(id);
        if (claim is null)
        {
            _logger.LogWarning("Claim {ClaimId} not found.", id);
            return new NotFoundObjectResult(new { error = $"Claim '{id}' not found." });
        }

        return new OkObjectResult(claim);
    }

    // ---------------------------------------------------------------------------
    // POST /api/claims
    // ---------------------------------------------------------------------------

    [Function(nameof(CreateClaim))]
    public async Task<IActionResult> CreateClaim(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "claims")] HttpRequest req)
    {
        CreateClaimRequest? request;
        try
        {
            request = await JsonSerializer.DeserializeAsync<CreateClaimRequest>(
                req.Body, _jsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "CreateClaim: invalid JSON body.");
            return new BadRequestObjectResult(new { error = "Invalid JSON body." });
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Title))
            return new BadRequestObjectResult(new { error = "Title is required." });

        var now = DateTimeOffset.UtcNow;
        var claim = new Claim(
            Id: Guid.NewGuid().ToString(),
            Title: request.Title,
            Description: request.Description ?? string.Empty,
            Status: "Pending",
            RemediationType: null,
            RemediationVersion: null,
            CreatedAt: now,
            UpdatedAt: now);

        await _db.InsertClaimAsync(claim);
        _logger.LogInformation("Created claim {ClaimId}: {Title}", claim.Id, claim.Title);

        return new ObjectResult(claim) { StatusCode = StatusCodes.Status201Created };
    }
}
