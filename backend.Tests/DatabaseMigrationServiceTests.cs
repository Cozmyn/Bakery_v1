using Bakery.Api.Services;
using Xunit;

namespace Bakery.Api.Tests;

public class DatabaseMigrationServiceTests
{
    [Fact]
    public void LoadMigrations_ReturnsOrderedMigrationFilesWithChecksums()
    {
        var migrations = DbMigrationService.LoadMigrations("Database/Migrations");

        Assert.True(migrations.Count >= 2);
        Assert.Equal(migrations.OrderBy(x => x.FileName, StringComparer.OrdinalIgnoreCase).Select(x => x.FileName),
            migrations.Select(x => x.FileName));
        Assert.All(migrations, migration =>
        {
            Assert.EndsWith(".sql", migration.FileName, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(64, migration.ChecksumSha256.Length);
            Assert.False(string.IsNullOrWhiteSpace(migration.Sql));
        });
    }

    [Fact]
    public void MigrationIds_AreUnique()
    {
        var migrations = DbMigrationService.LoadMigrations("Database/Migrations");
        Assert.Equal(migrations.Count, migrations.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}
