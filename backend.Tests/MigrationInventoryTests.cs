using Xunit;

namespace Bakery.Api.Tests;

public class MigrationInventoryTests
{
    [Fact]
    public void CanonicalMigrationInventory_UsesBackendDatabaseTreeOnly()
    {
        var root = RepoRoot();
        var migrationDir = Path.Combine(root, "backend", "Database", "Migrations");
        var rollbackDir = Path.Combine(root, "backend", "Database", "Rollbacks");
        var legacyMigrationDir = Path.Combine(root, "db", "migrations");
        var legacyRollbackDir = Path.Combine(root, "db", "rollbacks");

        Assert.True(Directory.Exists(migrationDir), "Canonical backend/Database/Migrations directory is missing.");
        Assert.True(Directory.Exists(rollbackDir), "Canonical backend/Database/Rollbacks directory is missing.");
        Assert.Empty(Directory.Exists(legacyMigrationDir) ? Directory.EnumerateFiles(legacyMigrationDir, "*.sql") : Array.Empty<string>());
        Assert.Empty(Directory.Exists(legacyRollbackDir) ? Directory.EnumerateFiles(legacyRollbackDir, "*.sql") : Array.Empty<string>());

        var migrations = Directory.EnumerateFiles(migrationDir, "*.sql")
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.NotEmpty(migrations);

        foreach (var migration in migrations)
        {
            var name = Path.GetFileNameWithoutExtension(migration);
            if (name.Contains("baseline", StringComparison.OrdinalIgnoreCase)) continue;
            var rollback = Path.Combine(rollbackDir, $"{name}.rollback.sql");
            Assert.True(File.Exists(rollback), $"Missing rollback for canonical migration {Path.GetFileName(migration)}");
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "backend", "Database", "Migrations")))
                return dir.FullName;
            dir = dir.Parent;
        }

        // Source checkout fallback for local test runners that run from the repository root.
        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current != null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, "backend", "Database", "Migrations")))
                return current.FullName;
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing backend/Database/Migrations.");
    }
}
