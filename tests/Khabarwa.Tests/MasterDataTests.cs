using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class MasterDataTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Bihar_seed_and_master_data_lifecycle()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "masters_" + Guid.NewGuid().ToString("N") };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var service = new MasterDataService(db);
            var bihar = Assert.Single(await service.RegionsAsync(RegionLevel.State, null, false, default));
            Assert.Equal("bihar", bihar.Slug);
            Assert.Equal(9, (await service.RegionsAsync(RegionLevel.Division, bihar.Id, false, default)).Count);
            Assert.Equal(38, (await service.RegionsAsync(RegionLevel.District, null, false, default)).Count);
            Assert.Equal(14, (await service.CategoriesAsync(false, default)).Count);
            var saran = (await service.RegionsAsync(RegionLevel.Division, bihar.Id, false, default)).Single(x => x.Slug == "saran");
            Assert.Equal(3, (await service.RegionsAsync(RegionLevel.District, saran.Id, false, default)).Count);
            Assert.Equal(MasterResult.InvalidParent, (await service.SaveRegionAsync(RegionLevel.District, null,
                new RegionRequest(Guid.NewGuid(), "Invalid", "अमान्य", "invalid", true), default)).Result);
            var created = await service.SaveCategoryAsync(null, new CategoryRequest("Test", "परीक्षण", "test-category", true, 100), default);
            Assert.Equal(MasterResult.Success, created.Result);
            Assert.Equal(MasterResult.Conflict, (await service.SaveCategoryAsync(null, new CategoryRequest("Duplicate", "परीक्षण", "test-category", true, 101), default)).Result);
            Assert.Equal(MasterResult.Success, (await service.SaveCategoryAsync(created.Item!.Id,
                new CategoryRequest("Test", "परीक्षण", "test-category", false, 100), default)).Result);
            Assert.DoesNotContain(await service.CategoriesAsync(false, default), x => x.Id == created.Item.Id);
            Assert.Equal(MasterResult.Success, (await service.SaveRegionAsync(RegionLevel.State, bihar.Id,
                new RegionRequest(null, bihar.Name, bihar.NameHindi, bihar.Slug, false), default)).Result);
            Assert.Empty(await service.RegionsAsync(RegionLevel.District, null, false, default));
            Assert.Equal(38, (await service.RegionsAsync(RegionLevel.District, null, true, default)).Count);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
