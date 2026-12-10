using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class SiteSettingsTests
{
    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Public_profile_and_policies_require_valid_versioned_explicit_configuration()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="settings_"+Guid.NewGuid().ToString("N")};
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var service=new SiteSettingsService(db,TimeProvider.System);
            var initial=await service.PublicAsync(default);
            Assert.Equal("खबरवा",initial.Profile.BrandName);
            Assert.Empty(initial.PublishedPolicyKeys);
            Assert.Equal(4,(await service.PoliciesAsync(default)).Count);
            Assert.Null(await service.PublicPolicyAsync("privacy-policy",default));
            var request=initial.Profile with {PublisherName="Example publisher",ContactEmail="editor@example.test",FacebookUrl="https://www.facebook.com/example"};
            Assert.Equal(SettingsResult.Invalid,(await service.SaveProfileAsync(request with {FacebookUrl="https://facebook.com.evil.test/"},default)).Result);
            Assert.Equal(SettingsResult.Invalid,(await service.SaveProfileAsync(request with {ContactEmail="bad\nmail@example.test"},default)).Result);
            var saved=await service.SaveProfileAsync(request,default);
            Assert.Equal(SettingsResult.Success,saved.Result);
            Assert.Equal(1,saved.Profile!.Version);
            Assert.Equal(SettingsResult.Conflict,(await service.SaveProfileAsync(request,default)).Result);
            Assert.Equal("editor@example.test",(await service.PublicAsync(default)).Profile.ContactEmail);
            Assert.Equal(SettingsResult.Invalid,(await service.SavePolicyAsync("privacy-policy",new("Privacy","",true,0),default)).Result);
            Assert.Equal(SettingsResult.NotFound,(await service.SavePolicyAsync("unknown",new("Unknown","text",true,0),default)).Result);
            var draft=await service.SavePolicyAsync("privacy-policy",new("Privacy","Draft text",false,0),default);
            Assert.Equal(SettingsResult.Success,draft.Result);
            Assert.Null(await service.PublicPolicyAsync("privacy-policy",default));
            var published=await service.SavePolicyAsync("privacy-policy",new("Privacy","Reviewed text",true,1),default);
            Assert.Equal(SettingsResult.Success,published.Result);
            Assert.Equal("Reviewed text",(await service.PublicPolicyAsync("privacy-policy",default))!.Body);
            Assert.Equal("privacy-policy",Assert.Single((await service.PublicAsync(default)).PublishedPolicyKeys));
            Assert.Equal(SettingsResult.Conflict,(await service.SavePolicyAsync("privacy-policy",new("Privacy","Outdated",true,1),default)).Result);
            Assert.Equal(SettingsResult.Success,(await service.SavePolicyAsync("privacy-policy",new("Privacy","Reviewed text",false,2),default)).Result);
            Assert.Empty((await service.PublicAsync(default)).PublishedPolicyKeys);
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }
}
