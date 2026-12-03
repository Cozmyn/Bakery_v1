using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Bakery.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bakery.Api.Services;

/// <summary>
/// Versioned PostgreSQL migration runner.
///
/// Step 5 hardening replaces the previous startup schema mutation pattern:
///   - no EnsureCreatedAsync in this service
///   - no inline ALTER TABLE blocks in C#
///   - every schema change lives in an ordered SQL file
///   - every applied migration is recorded with a SHA-256 checksum
///   - a PostgreSQL advisory lock prevents multiple replicas from applying migrations concurrently
///
/// Production should run this service from the dedicated db-migrator container / --migrate-only mode,
/// then start the API with DatabaseMigrations:RunOnStartup=false so the API only verifies that no
/// migrations are pending.
/// </summary>
public static class DbMigrationService
{
    private const string HistoryTable = "__BakerySchemaMigrations";
    private const string DefaultMigrationsPath = "Database/Migrations";
    private const string DefaultAdvisoryLockKey = "bakery-ai-advisor-schema-migrations";

    public static async Task ApplyAsync(
        AppDbContext db,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger logger,
        CancellationToken ct = default,
        bool forceApplyAndExitMode = false)
    {
        var options = DatabaseMigrationOptions.From(configuration, environment);
        var migrations = LoadMigrations(options.MigrationsPath);

        if (migrations.Count == 0)
        {
            throw new InvalidOperationException($"No SQL migration files were found in '{options.MigrationsPath}'.");
        }

        if (environment.IsProduction() && !options.IsApplyAndExitMode && !forceApplyAndExitMode && !options.AllowStartupInProduction)
        {
            throw new InvalidOperationException(
                "Production startup blocked: run database migrations with --migrate-only or " +
                "DatabaseMigrations__Mode=ApplyAndExit before starting API replicas.");
        }

        var connection = db.Database.GetDbConnection();
        await EnsureOpenAsync(connection, ct);

        await ExecuteScalarAsync(connection, null, "SELECT pg_advisory_lock(hashtext(@lockKey));", ct,
            ("lockKey", options.AdvisoryLockKey));

        try
        {
            await ExecuteNonQueryAsync(connection, null, CreateHistoryTableSql, ct);
            var applied = await LoadAppliedMigrationsAsync(connection, ct);
            var pending = 0;

            foreach (var migration in migrations)
            {
                if (applied.TryGetValue(migration.Id, out var appliedChecksum))
                {
                    if (!string.Equals(appliedChecksum, migration.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            $"Migration checksum mismatch for '{migration.Id}'. " +
                            "A migration file was changed after it had already been applied. " +
                            "Create a new forward migration instead of editing applied SQL.");
                    }

                    continue;
                }

                pending++;
                logger.LogInformation("Applying database migration {MigrationId} from {FileName}.", migration.Id, migration.FileName);

                await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                await ExecuteNonQueryAsync(connection, transaction, migration.Sql, ct);
                await ExecuteNonQueryAsync(connection, transaction, InsertHistorySql, ct,
                    ("migrationId", migration.Id),
                    ("description", migration.Description),
                    ("checksumSha256", migration.ChecksumSha256),
                    ("appVersion", typeof(DbMigrationService).Assembly.GetName().Version?.ToString() ?? "unknown"));
                await transaction.CommitAsync(ct);
            }

            if (pending == 0)
            {
                logger.LogInformation("Database schema is current. {MigrationCount} migrations already applied.", applied.Count);
            }
            else
            {
                logger.LogInformation("Database schema migration complete. Applied {PendingCount} new migration(s).", pending);
            }
        }
        finally
        {
            await ExecuteScalarAsync(connection, null, "SELECT pg_advisory_unlock(hashtext(@lockKey));", CancellationToken.None,
                ("lockKey", options.AdvisoryLockKey));
        }
    }

    public static async Task AssertNoPendingMigrationsAsync(
        AppDbContext db,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger logger,
        CancellationToken ct = default)
    {
        var options = DatabaseMigrationOptions.From(configuration, environment);
        var migrations = LoadMigrations(options.MigrationsPath);

        if (migrations.Count == 0)
        {
            throw new InvalidOperationException($"No SQL migration files were found in '{options.MigrationsPath}'.");
        }

        var connection = db.Database.GetDbConnection();
        await EnsureOpenAsync(connection, ct);

        var hasHistoryTable = await HistoryTableExistsAsync(connection, ct);
        if (!hasHistoryTable)
        {
            throw new InvalidOperationException(
                $"Migration history table '{HistoryTable}' does not exist. " +
                "Run the dedicated database migrator before starting the API.");
        }

        var applied = await LoadAppliedMigrationsAsync(connection, ct);
        var pending = migrations.Where(m => !applied.ContainsKey(m.Id)).Select(m => m.Id).ToList();
        if (pending.Count > 0)
        {
            throw new InvalidOperationException(
                "Database schema is not current. Pending migration(s): " + string.Join(", ", pending) +
                ". Run --migrate-only before starting the API.");
        }

        var checksumMismatch = migrations
            .Where(m => applied.TryGetValue(m.Id, out var checksum) &&
                        !string.Equals(checksum, m.ChecksumSha256, StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Id)
            .ToList();

        if (checksumMismatch.Count > 0)
        {
            throw new InvalidOperationException(
                "Applied migration checksum mismatch for: " + string.Join(", ", checksumMismatch) +
                ". Do not edit applied migration files; create a new forward migration.");
        }

        logger.LogInformation("Database migration verification passed. {MigrationCount} migration(s) applied.", migrations.Count);
    }

    private static async Task EnsureOpenAsync(DbConnection connection, CancellationToken ct)
    {
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
        }
    }

    private static async Task<bool> HistoryTableExistsAsync(DbConnection connection, CancellationToken ct)
    {
        var result = await ExecuteScalarAsync(connection, null, @"
SELECT EXISTS (
  SELECT 1
  FROM information_schema.tables
  WHERE table_schema = 'public'
    AND table_name = @tableName
);", ct, ("tableName", HistoryTable));

        return result is bool exists && exists;
    }

    private static async Task<Dictionary<string, string>> LoadAppliedMigrationsAsync(DbConnection connection, CancellationToken ct)
    {
        var applied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = $@"SELECT ""MigrationId"", ""ChecksumSha256"" FROM ""{HistoryTable}"" ORDER BY ""MigrationId"";";
        command.CommandTimeout = 300;

        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            applied[reader.GetString(0)] = reader.GetString(1);
        }

        return applied;
    }

    private static async Task<object?> ExecuteScalarAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        CancellationToken ct,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        return await command.ExecuteScalarAsync(ct);
    }

    private static async Task ExecuteNonQueryAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        CancellationToken ct,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static DbCommand CreateCommand(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        command.CommandTimeout = 300;

        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    public static IReadOnlyList<DatabaseMigrationFile> LoadMigrations(string configuredPath)
    {
        var migrationsPath = ResolveMigrationsPath(configuredPath);
        if (!Directory.Exists(migrationsPath))
        {
            return Array.Empty<DatabaseMigrationFile>();
        }

        return Directory.EnumerateFiles(migrationsPath, "*.sql", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Select(path =>
            {
                var fileName = Path.GetFileName(path);
                var id = Path.GetFileNameWithoutExtension(path);
                var sql = File.ReadAllText(path);
                return new DatabaseMigrationFile(
                    id,
                    fileName,
                    DescriptionFromId(id),
                    ComputeSha256(sql),
                    sql);
            })
            .ToList();
    }

    private static string ResolveMigrationsPath(string configuredPath)
    {
        if (Path.IsPathRooted(configuredPath))
        {
            return configuredPath;
        }

        var outputPath = Path.Combine(AppContext.BaseDirectory, configuredPath);
        if (Directory.Exists(outputPath))
        {
            return outputPath;
        }

        var currentPath = Path.Combine(Directory.GetCurrentDirectory(), configuredPath);
        if (Directory.Exists(currentPath))
        {
            return currentPath;
        }

        return outputPath;
    }

    private static string DescriptionFromId(string id)
    {
        var parts = id.Split('_', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 3 ? parts[2].Replace('_', ' ') : id.Replace('_', ' ');
    }

    private static string ComputeSha256(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value.Replace("\r\n", "\n")));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private const string CreateHistoryTableSql = """
CREATE TABLE IF NOT EXISTS "__BakerySchemaMigrations" (
  "MigrationId" varchar(160) PRIMARY KEY,
  "Description" text NOT NULL,
  "AppliedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "ChecksumSha256" char(64) NOT NULL,
  "AppVersion" text NULL
);
""";

    private const string InsertHistorySql = """
INSERT INTO "__BakerySchemaMigrations" (
  "MigrationId",
  "Description",
  "AppliedAtUtc",
  "ChecksumSha256",
  "AppVersion"
)
VALUES (
  @migrationId,
  @description,
  now(),
  @checksumSha256,
  @appVersion
);
""";
}

public sealed record DatabaseMigrationFile(
    string Id,
    string FileName,
    string Description,
    string ChecksumSha256,
    string Sql);

public sealed class DatabaseMigrationOptions
{
    public string Mode { get; init; } = "Startup";
    public bool RunOnStartup { get; init; }
    public bool AllowStartupInProduction { get; init; }
    public string MigrationsPath { get; init; } = DefaultMigrationsPath;
    public string AdvisoryLockKey { get; init; } = DefaultAdvisoryLockKey;

    public bool IsApplyAndExitMode =>
        string.Equals(Mode, "ApplyAndExit", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Mode, "MigrateOnly", StringComparison.OrdinalIgnoreCase);

    private const string DefaultMigrationsPath = "Database/Migrations";
    private const string DefaultAdvisoryLockKey = "bakery-ai-advisor-schema-migrations";

    public static DatabaseMigrationOptions From(IConfiguration configuration, IHostEnvironment environment)
    {
        var section = configuration.GetSection("DatabaseMigrations");
        return new DatabaseMigrationOptions
        {
            Mode = section.GetValue<string>("Mode") ?? "Startup",
            RunOnStartup = section.GetValue<bool?>("RunOnStartup") ?? !environment.IsProduction(),
            AllowStartupInProduction = section.GetValue<bool>("AllowStartupInProduction"),
            MigrationsPath = section.GetValue<string>("MigrationsPath") ?? DefaultMigrationsPath,
            AdvisoryLockKey = section.GetValue<string>("AdvisoryLockKey") ?? DefaultAdvisoryLockKey
        };
    }
}
