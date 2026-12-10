using Khabarwa.Application.Contracts.Advertising;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class AdvertisementTests
{
    [Fact]
    public void Ads_txt_uses_only_valid_configured_publisher()
    {
        using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().Options);
        var config=new ConfigurationBuilder().AddInMemoryCollection().Build();
        var service=new AdvertisementService(db,config,TimeProvider.System);
        Assert.Null(service.AdsTxt());
        config["Advertising:PublisherId"]="pub-1234567890123456\ninvalid";
        Assert.Null(service.AdsTxt());
        config["Advertising:PublisherId"]="pub-1234567890123456";
        Assert.Equal("google.com, pub-1234567890123456, DIRECT, f08c47fec0942fa0\n",service.AdsTxt());
        Assert.False(service.Settings().AdSenseEnabled);
        config["Advertising:AdSenseEnabled"]="true";
        Assert.True(service.Settings().AdSenseEnabled);
    }

    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Placements_default_disabled_validate_campaigns_and_enforce_version()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="ads_"+Guid.NewGuid().ToString("N")};
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        var clock=new TestClock(DateTimeOffset.Parse("2026-12-10T10:00:00Z"));
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Advertising:PublisherId"]="pub-1234567890123456",["Advertising:AdSenseEnabled"]="false"}).Build();
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var service=new AdvertisementService(db,config,clock);
            var defaults=await service.ListAsync(default);
            Assert.Equal(4,defaults.Count);
            Assert.All(defaults,x=>Assert.False(x.Enabled));
            Assert.Empty(await service.ActiveAsync(default));
            var now=clock.GetUtcNow();
            var request=new SaveAdvertisementRequest("House",true,"Local sponsor","Details","https://example.test/sponsor","",now.AddHours(1),now.AddHours(2),0);
            Assert.Equal(AdvertisementResult.NotFound,(await service.SaveAsync("unknown",request,default)).Result);
            Assert.Equal(AdvertisementResult.Invalid,(await service.SaveAsync("home-top",request with {DestinationUrl="javascript:alert(1)"},default)).Result);
            Assert.Equal(AdvertisementResult.Invalid,(await service.SaveAsync("home-top",request with {EndsAt=now},default)).Result);
            var saved=await service.SaveAsync("home-top",request,default);
            Assert.Equal(AdvertisementResult.Success,saved.Result);
            Assert.Equal(1,saved.Item!.Version);
            Assert.Equal(AdvertisementResult.Conflict,(await service.SaveAsync("home-top",request,default)).Result);
            Assert.Empty(await service.ActiveAsync(default));
            clock.Now=now.AddHours(1);
            Assert.Single(await service.ActiveAsync(default));
            clock.Now=now.AddHours(2);
            Assert.Empty(await service.ActiveAsync(default));
            var adsense=new SaveAdvertisementRequest("AdSense",true,"","","","1234567890",null,null,0);
            Assert.Equal(AdvertisementResult.Invalid,(await service.SaveAsync("article-before-body",adsense with {AdUnitId="bad-id"},default)).Result);
            Assert.Equal(AdvertisementResult.Success,(await service.SaveAsync("article-before-body",adsense,default)).Result);
            Assert.Empty(await service.ActiveAsync(default));
            config["Advertising:AdSenseEnabled"]="true";
            var active=Assert.Single(await service.ActiveAsync(default));
            Assert.Equal("ca-pub-1234567890123456",active.AdClient);
            Assert.Equal("1234567890",active.AdUnitId);
            Assert.Equal(AdvertisementResult.Success,(await service.SaveAsync("article-before-body",adsense with {Enabled=false,Version=1},default)).Result);
            Assert.Empty(await service.ActiveAsync(default));
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }
    private sealed class TestClock(DateTimeOffset now):TimeProvider
    {
        public DateTimeOffset Now{get;set;}=now;
        public override DateTimeOffset GetUtcNow()=>Now;
    }
}
