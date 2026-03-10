using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using RemediationApi.Models;

namespace RemediationApi.Services;

/// <summary>
/// Singleton SQLite-backed store for <see cref="Claim"/> and <see cref="ActiveRemediation"/> records.
/// All public methods are async. Uses <c>Microsoft.Data.Sqlite</c> directly — no ORM.
/// </summary>
public sealed class Database
{
    private readonly string _connectionString;
    private readonly ILogger<Database> _logger;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public Database(ILogger<Database> logger)
    {
        _logger = logger;
        string dbPath = Environment.GetEnvironmentVariable("DB_PATH") ?? "remediation.db";
        _connectionString = $"Data Source={dbPath}";
    }

    // ---------------------------------------------------------------------------
    // Initialisation — create tables and seed sample data once
    // ---------------------------------------------------------------------------

    public async Task InitializeAsync()
    {
        _logger.LogInformation("Initialising SQLite database...");

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS claims (
                id                  TEXT PRIMARY KEY,
                title               TEXT NOT NULL,
                description         TEXT NOT NULL,
                status              TEXT NOT NULL DEFAULT 'Pending',
                remediation_type    TEXT,
                remediation_version INTEGER,
                created_at          TEXT NOT NULL,
                updated_at          TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS remediations (
                claim_id     TEXT PRIMARY KEY,
                type         TEXT NOT NULL,
                version      INTEGER NOT NULL,
                status       TEXT NOT NULL DEFAULT 'InProgress',
                payload      TEXT NOT NULL,
                result       TEXT,
                started_at   TEXT NOT NULL,
                completed_at TEXT
            );
            """;
        await cmd.ExecuteNonQueryAsync();

        // Seed only when the table is empty
        await using var countCmd = connection.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(*) FROM claims;";
        long count = (long)(await countCmd.ExecuteScalarAsync() ?? 0L);

        if (count == 0)
        {
            _logger.LogInformation("Seeding sample claims...");
            await SeedAsync(connection);
        }

        _logger.LogInformation("Database ready.");
    }

    private static async Task SeedAsync(SqliteConnection connection)
    {
        var now = DateTimeOffset.UtcNow;

        var seeds = new[]
        {
            (Guid.NewGuid().ToString(), "Incorrect payment amount",
             "Customer was charged $150 instead of $100 for order #ORD-2024-001.",
             "Pending", (string?)null, (int?)null),

            (Guid.NewGuid().ToString(), "Misclassified insurance claim",
             "Claim was filed under 'auto' but should be categorised as 'home'.",
             "Pending", (string?)null, (int?)null),

            (Guid.NewGuid().ToString(), "Duplicate payment processed",
             "Payment for invoice INV-5542 was processed twice on 2024-01-15.",
             "Pending", (string?)null, (int?)null),

            (Guid.NewGuid().ToString(), "Wrong category assigned",
             "Product SKU-789 was classified as 'electronics' but belongs in 'appliances'.",
             "Pending", (string?)null, (int?)null),
        };

        foreach (var (id, title, description, status, remType, remVer) in seeds)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO claims (id, title, description, status, remediation_type, remediation_version, created_at, updated_at)
                VALUES ($id, $title, $description, $status, $remType, $remVer, $createdAt, $updatedAt);
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$title", title);
            cmd.Parameters.AddWithValue("$description", description);
            cmd.Parameters.AddWithValue("$status", status);
            cmd.Parameters.AddWithValue("$remType", (object?)remType ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$remVer", (object?)remVer ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$createdAt", now.ToString("O"));
            cmd.Parameters.AddWithValue("$updatedAt", now.ToString("O"));
            await cmd.ExecuteNonQueryAsync();
        }
    }

    // ---------------------------------------------------------------------------
    // Claims
    // ---------------------------------------------------------------------------

    public async Task<List<Claim>> GetClaimsAsync(string? status = null)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        if (string.IsNullOrWhiteSpace(status))
        {
            cmd.CommandText = "SELECT * FROM claims ORDER BY created_at DESC;";
        }
        else
        {
            cmd.CommandText = "SELECT * FROM claims WHERE status = $status ORDER BY created_at DESC;";
            cmd.Parameters.AddWithValue("$status", status);
        }

        var claims = new List<Claim>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            claims.Add(MapClaim(reader));

        return claims;
    }

    public async Task<Claim?> GetClaimAsync(string id)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM claims WHERE id = $id LIMIT 1;";
        cmd.Parameters.AddWithValue("$id", id);

        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapClaim(reader) : null;
    }

    public async Task<Claim> InsertClaimAsync(Claim claim)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO claims (id, title, description, status, remediation_type, remediation_version, created_at, updated_at)
            VALUES ($id, $title, $description, $status, $remType, $remVer, $createdAt, $updatedAt);
            """;
        cmd.Parameters.AddWithValue("$id", claim.Id);
        cmd.Parameters.AddWithValue("$title", claim.Title);
        cmd.Parameters.AddWithValue("$description", claim.Description);
        cmd.Parameters.AddWithValue("$status", claim.Status);
        cmd.Parameters.AddWithValue("$remType", (object?)claim.RemediationType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$remVer", (object?)claim.RemediationVersion ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$createdAt", claim.CreatedAt.ToString("O"));
        cmd.Parameters.AddWithValue("$updatedAt", claim.UpdatedAt.ToString("O"));
        await cmd.ExecuteNonQueryAsync();

        return claim;
    }

    public async Task<Claim?> UpdateClaimAsync(Claim claim)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE claims
            SET title               = $title,
                description         = $description,
                status              = $status,
                remediation_type    = $remType,
                remediation_version = $remVer,
                updated_at          = $updatedAt
            WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", claim.Id);
        cmd.Parameters.AddWithValue("$title", claim.Title);
        cmd.Parameters.AddWithValue("$description", claim.Description);
        cmd.Parameters.AddWithValue("$status", claim.Status);
        cmd.Parameters.AddWithValue("$remType", (object?)claim.RemediationType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$remVer", (object?)claim.RemediationVersion ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$updatedAt", claim.UpdatedAt.ToString("O"));

        int rows = await cmd.ExecuteNonQueryAsync();
        return rows > 0 ? claim : null;
    }

    // ---------------------------------------------------------------------------
    // Remediations
    // ---------------------------------------------------------------------------

    public async Task<ActiveRemediation?> GetRemediationAsync(string claimId)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM remediations WHERE claim_id = $claimId LIMIT 1;";
        cmd.Parameters.AddWithValue("$claimId", claimId);

        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapRemediation(reader) : null;
    }

    public async Task<ActiveRemediation> UpsertRemediationAsync(ActiveRemediation remediation)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO remediations (claim_id, type, version, status, payload, result, started_at, completed_at)
            VALUES ($claimId, $type, $version, $status, $payload, $result, $startedAt, $completedAt)
            ON CONFLICT(claim_id) DO UPDATE SET
                type         = excluded.type,
                version      = excluded.version,
                status       = excluded.status,
                payload      = excluded.payload,
                result       = excluded.result,
                started_at   = excluded.started_at,
                completed_at = excluded.completed_at;
            """;
        cmd.Parameters.AddWithValue("$claimId", remediation.ClaimId);
        cmd.Parameters.AddWithValue("$type", remediation.Type);
        cmd.Parameters.AddWithValue("$version", remediation.Version);
        cmd.Parameters.AddWithValue("$status", remediation.Status);
        cmd.Parameters.AddWithValue("$payload", remediation.Payload);
        cmd.Parameters.AddWithValue("$result", (object?)remediation.Result ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$startedAt", remediation.StartedAt.ToString("O"));
        cmd.Parameters.AddWithValue("$completedAt",
            remediation.CompletedAt.HasValue
                ? remediation.CompletedAt.Value.ToString("O")
                : DBNull.Value);
        await cmd.ExecuteNonQueryAsync();

        return remediation;
    }

    // ---------------------------------------------------------------------------
    // Mappers
    // ---------------------------------------------------------------------------

    private static Claim MapClaim(SqliteDataReader r) => new(
        Id: r.GetString(r.GetOrdinal("id")),
        Title: r.GetString(r.GetOrdinal("title")),
        Description: r.GetString(r.GetOrdinal("description")),
        Status: r.GetString(r.GetOrdinal("status")),
        RemediationType: r.IsDBNull(r.GetOrdinal("remediation_type"))
            ? null
            : r.GetString(r.GetOrdinal("remediation_type")),
        RemediationVersion: r.IsDBNull(r.GetOrdinal("remediation_version"))
            ? null
            : r.GetInt32(r.GetOrdinal("remediation_version")),
        CreatedAt: DateTimeOffset.Parse(r.GetString(r.GetOrdinal("created_at"))),
        UpdatedAt: DateTimeOffset.Parse(r.GetString(r.GetOrdinal("updated_at"))));

    private static ActiveRemediation MapRemediation(SqliteDataReader r) => new(
        ClaimId: r.GetString(r.GetOrdinal("claim_id")),
        Type: r.GetString(r.GetOrdinal("type")),
        Version: r.GetInt32(r.GetOrdinal("version")),
        Status: r.GetString(r.GetOrdinal("status")),
        Payload: r.GetString(r.GetOrdinal("payload")),
        Result: r.IsDBNull(r.GetOrdinal("result"))
            ? null
            : r.GetString(r.GetOrdinal("result")),
        StartedAt: DateTimeOffset.Parse(r.GetString(r.GetOrdinal("started_at"))),
        CompletedAt: r.IsDBNull(r.GetOrdinal("completed_at"))
            ? null
            : DateTimeOffset.Parse(r.GetString(r.GetOrdinal("completed_at"))));
}
