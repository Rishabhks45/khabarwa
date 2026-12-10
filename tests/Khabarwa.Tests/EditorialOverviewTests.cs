using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class EditorialOverviewTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Overview_returns_seeded_counts_and_hides_staff_for_backoffice()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "overview_" + Guid.NewGuid().ToString("N") };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            var service = new EditorialOverviewService(db);
            var admin = await service.GetAsync(true, default);
            Assert.Equal(1, admin.States);
            Assert.Equal(9, admin.Divisions);
            Assert.Equal(38, admin.Districts);
            Assert.Equal(14, admin.Categories);
            Assert.Equal(0, admin.ActiveStaff);
            var staff = await service.GetAsync(false, default);
            Assert.Null(staff.ActiveStaff);
            Assert.Null(staff.InactiveStaff);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
