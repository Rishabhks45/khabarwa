using System.Net;
using System.Security.Cryptography;
using System.Xml.Linq;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class PublicSeoHttpTests
{
    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Public_html_and_sitemaps_are_canonical_and_exclude_unpublished_news()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="seo_"+Guid.NewGuid().ToString("N")};
        var root=Directory.CreateTempSubdirectory("khabarwa-seo-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName,"index.html"),"""
                <!doctype html><html lang="hi"><head><!-- SEO_HEAD_START --><title>Fallback</title><meta name="robots" content="noindex,follow"><!-- SEO_HEAD_END --></head><body><div id="app"><!-- SEO_BODY_START -->loading<!-- SEO_BODY_END --></div></body></html>
                """);
            var config=new Dictionary<string,string?>
            {
                ["ConnectionStrings:DefaultConnection"]=database.ConnectionString,
                ["Jwt:SigningKey"]=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["Seo:HostWasm"]="true",["Seo:PublicOrigin"]="https://news.example.test/",["Advertising:PublisherId"]="pub-1234567890123456"
            };
            await using var app=new WebApplicationFactory<Program>().WithWebHostBuilder(builder=>
                builder.UseEnvironment("Testing").UseWebRoot(root.FullName).ConfigureAppConfiguration(c=>c.AddInMemoryCollection(config)));
            await using var scope=app.Services.CreateAsyncScope();
            var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
            try
            {
                await db.Database.MigrateAsync();
                var user=new User{Email="seo@example.test",NormalizedEmail="SEO@EXAMPLE.TEST",DisplayName="Writer",Role=UserRole.BackOfficeUser};
                db.Users.Add(user);await db.SaveChangesAsync();
                var category=await db.NewsCategories.FirstAsync();
                var district=await db.Districts.FirstAsync();
                var division=await db.Divisions.SingleAsync(x=>x.Id==district.DivisionId);
                var state=await db.States.SingleAsync(x=>x.Id==division.StateId);
                var now=DateTimeOffset.UtcNow;
                var article=new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,DistrictId=district.Id,Title="Visible headline",SeoTitle="SEO headline",SeoDescription="SEO description",Slug="visible-news",Summary="Summary",Content="Visible article body",Fingerprint="visible-news",Status=NewsStatus.Published,PublishedAt=now,CreatedAt=now,UpdatedAt=now};
                var draft=new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,Title="Hidden draft",Slug="hidden-news",Summary="Summary",Content="Hidden body",Fingerprint="hidden-news",Status=NewsStatus.Draft,CreatedAt=now,UpdatedAt=now};
                db.NewsArticles.AddRange(article,draft);await db.SaveChangesAsync();
                using var client=app.CreateClient();
                client.DefaultRequestHeaders.Host="untrusted.example.test";
                var html=await client.GetStringAsync("/news/visible-news");
                Assert.Contains("Visible article body",html);
                Assert.Contains("SEO headline",html);
                Assert.Contains("https://news.example.test/news/visible-news",html);
                Assert.DoesNotContain("untrusted.example.test",html);
                Assert.Contains("application/ld+json",html);
                Assert.DoesNotContain("Hidden draft",html);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Googlebot/2.1");
                Assert.Equal(html,await client.GetStringAsync("/news/visible-news"));
                client.DefaultRequestHeaders.UserAgent.Clear();
                Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/news/hidden-news")).StatusCode);
                foreach(var path in new[]{"/category/"+category.Slug,"/district/"+district.Slug,"/state/"+state.Slug,"/latest"})
                {
                    var feed=await client.GetStringAsync(path);
                    Assert.Contains("Visible headline",feed);
                    Assert.Contains("https://news.example.test"+path,feed);
                }
                Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/district/not-a-real-district")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/latest?page=2")).StatusCode);
                Assert.Contains("noindex,follow",await client.GetStringAsync("/search?q=Visible"));
                Assert.Contains("noindex,follow",await client.GetStringAsync("/breaking"));
                Assert.Contains("https://news.example.test/about",await client.GetStringAsync("/about"));
                Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/api/v1/unknown-route")).StatusCode);
                var sitemap=XDocument.Parse(await client.GetStringAsync("/sitemaps/articles-1.xml"));
                XNamespace ns="http://www.sitemaps.org/schemas/sitemap/0.9";
                var urls=sitemap.Descendants(ns+"loc").Select(x=>x.Value).ToList();
                Assert.Contains("https://news.example.test/news/visible-news",urls);
                Assert.DoesNotContain("https://news.example.test/news/hidden-news",urls);
                var news=XDocument.Parse(await client.GetStringAsync("/news-sitemap.xml"));
                Assert.Single(news.Descendants(ns+"url"));
                Assert.Equal("google.com, pub-1234567890123456, DIRECT, f08c47fec0942fa0\n",await client.GetStringAsync("/ads.txt"));
                Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/admin/advertisements/placements")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/admin/analytics")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/v1/admin/settings/profile")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/privacy-policy")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/api/v1/site/policies/privacy-policy")).StatusCode);
                Assert.Contains("https://news.example.test/contact",await client.GetStringAsync("/contact"));
                Assert.Equal("[]",await client.GetStringAsync("/api/v1/advertisements/active"));
                var robots=await client.GetStringAsync("/robots.txt");
                Assert.Contains("https://news.example.test/sitemap.xml",robots);
                Assert.DoesNotContain("Disallow: /api/\n",robots);
                article.Status=NewsStatus.Archived;await db.SaveChangesAsync();
                Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("/news/visible-news")).StatusCode);
                Assert.Empty(XDocument.Parse(await client.GetStringAsync("/news-sitemap.xml")).Descendants(ns+"url"));
            }
            finally{await db.Database.EnsureDeletedAsync();}
        }
        finally{root.Delete(true);}
    }

    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Headless_seo_endpoints_serve_render_json_and_sitemaps_when_host_wasm_is_disabled()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="seo_headless_"+Guid.NewGuid().ToString("N")};
        var config=new Dictionary<string,string?>
        {
            ["ConnectionStrings:DefaultConnection"]=database.ConnectionString,
            ["Jwt:SigningKey"]=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Seo:HostWasm"]="false",
            ["Seo:PublicOrigin"]="https://www.khabarwa.live/",
            ["Seo:MediaOrigin"]="https://khabarwa.runasp.net/"
        };
        await using var app=new WebApplicationFactory<Program>().WithWebHostBuilder(builder=>
            builder.UseEnvironment("Testing").ConfigureAppConfiguration(c=>c.AddInMemoryCollection(config)));
        await using var scope=app.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            var user=new User{Email="seo2@example.test",NormalizedEmail="SEO2@EXAMPLE.TEST",DisplayName="Writer",Role=UserRole.BackOfficeUser};
            db.Users.Add(user);await db.SaveChangesAsync();
            var category=await db.NewsCategories.FirstAsync();
            var district=await db.Districts.FirstAsync();
            var media=new MediaFile{OwnerId=user.Id,OriginalName="pic.webp",AltText="Pic",RightsNote="Owned",Content=[1,2,3],Width=100,Height=100,CreatedAt=DateTimeOffset.UtcNow};
            db.MediaFiles.Add(media);await db.SaveChangesAsync();
            var now=DateTimeOffset.UtcNow;
            db.NewsArticles.AddRange(
                new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,DistrictId=district.Id,FeaturedMediaId=media.Id,Title="Live headline",SeoTitle="Live SEO headline",SeoDescription="Live SEO description",Slug="live-news",Summary="Summary",Content="Live body",Fingerprint="live-news",Status=NewsStatus.Published,PublishedAt=now,CreatedAt=now,UpdatedAt=now},
                new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,Title="Draft headline",Slug="draft-news",Summary="Summary",Content="Draft body",Fingerprint="draft-news",Status=NewsStatus.Draft,CreatedAt=now,UpdatedAt=now});
            await db.SaveChangesAsync();
            using var client=app.CreateClient();
            var renderJson=await client.GetStringAsync("/api/v1/seo/render?path=/news/live-news");
            Assert.Contains("\"statusCode\":200",renderJson);
            Assert.Contains("Live SEO headline",renderJson);
            Assert.Contains($"https://khabarwa.runasp.net/api/v1/media/{media.Id}/social.jpg",renderJson);
            Assert.Contains("https://www.khabarwa.live/news/live-news",renderJson);

            var missingJson=await client.GetStringAsync("/api/v1/seo/render?path=/news/draft-news");
            Assert.Contains("\"statusCode\":404",missingJson);
            Assert.Contains("noindex,follow",missingJson);

            var sitemap=await client.GetStringAsync("/sitemaps/articles-1.xml");
            Assert.Contains("https://www.khabarwa.live/news/live-news",sitemap);
            Assert.DoesNotContain("draft-news",sitemap);
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }
}
