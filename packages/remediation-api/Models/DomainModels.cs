using System.Text.Json.Serialization;

namespace RemediationApi.Models;

// ---------------------------------------------------------------------------
// Enums
// ---------------------------------------------------------------------------

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClaimStatus
{
    Pending,
    InProgress,
    Completed,
    Failed,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RemediationStatus
{
    Pending,
    InProgress,
    Completed,
    Failed,
}

// ---------------------------------------------------------------------------
// Domain records — all sealed, positional where appropriate
// ---------------------------------------------------------------------------

public sealed record Claim(
    string Id,
    string Title,
    string Description,
    string Status,
    string? RemediationType,
    int? RemediationVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Stored in the <c>remediations</c> table with <c>Payload</c> and <c>Result</c>
/// as raw JSON strings so SQLite can store them without schema migration per type.
/// </summary>
public sealed record ActiveRemediation(
    string ClaimId,
    string Type,
    int Version,
    string Status,
    string Payload,
    string? Result,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt);

// ---------------------------------------------------------------------------
// Request DTOs
// ---------------------------------------------------------------------------

public sealed record CreateClaimRequest(string Title, string Description);

public sealed record StartRemediationRequest(
    string Type,
    int Version,
    object Payload);

public sealed record CompleteRemediationRequest(object Output);
