using System.Net;
using Khabarwa.Api.Seo;
using Khabarwa.Application.Contracts.News;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Khabarwa.Tests;
public sealed class PublicSeoTests
{
    [Fact]
    public void Rendered_article_contains_encoded_content_metadata_and_canonical_url()
    {
        var now=DateTimeOffset.Parse("2026-12-10T10:00:00Z");
        var imageId=Guid.NewGuid();
        var card=new PublicNewsItem("patna-test","पटना <script>alert(1)</script>","Summary & details","General","general","Patna","patna",imageId,"Image",now,false,true);
        var article=new PublicArticle(card,"## विवरण\n<script>alert(2)</script>","SEO <title>","Description",null,now,"Credit",["बिहार"],[new ArticleSourceInput("Source","https://example.test/news")],[]);
        var renderer=new PublicSeoRenderer(new Uri("https://news.example.test/"),"खबरवा");
        var result=renderer.Article(article);
        Assert.Contains("https://news.example.test/news/patna-test",result.Head);
        Assert.Contains("application/ld+json",result.Head);
        Assert.Contains("NewsArticle",result.Head);
        Assert.Contains("og:image",result.Head);
        Assert.Contains("SEO &lt;title&gt;",result.Head);
        Assert.Contains("&lt;script&gt;alert(2)&lt;/script&gt;",result.Body);
        Assert.DoesNotContain("<script>alert",result.Head);
        Assert.DoesNotContain("<script>alert",result.Body);
        Assert.Contains("https://example.test/news",result.Body);
        const string template="<html><head><!-- SEO_HEAD_START -->default<!-- SEO_HEAD_END --></head><body><div id=\"app\"><!-- SEO_BODY_START -->loading<!-- SEO_BODY_END --></div><script src=\"_framework/blazor.webassembly.js\"></script></body></html>";
        var html=PublicSeoRenderer.Inject(template,result.Head,result.Body);
        Assert.Contains("<div id=\"app\"><main",html);
        Assert.Contains("_framework/blazor.webassembly.js",html);
        Assert.DoesNotContain("<!-- SEO_",html);
        Assert.Throws<InvalidOperationException>(()=>PublicSeoRenderer.Inject("<html/>","",""));

        var splitRenderer=new PublicSeoRenderer(new Uri("https://www.khabarwa.live/"),"खबरवा",new Uri("https://khabarwa.runasp.net/"));
        var split=splitRenderer.Article(article);
        Assert.Contains("https://www.khabarwa.live/news/patna-test",split.Head);
        Assert.Contains($"https://khabarwa.runasp.net/api/v1/media/{imageId}/social.jpg",split.Head);
        Assert.Contains($"https://khabarwa.runasp.net/api/v1/media/{imageId}/content",split.Body);
    }

    [Fact]
    public async Task Headless_seo_maps_robots_and_rejects_invalid_render_paths_without_host_wasm()
    {
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Testing").ConfigureAppConfiguration(config =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = "",
                    ["Seo:HostWasm"] = "false",
                    ["Seo:PublicOrigin"] = "https://www.khabarwa.live/",
                    ["Seo:MediaOrigin"] = "https://khabarwa.runasp.net/"
                })));
        using var client = app.CreateClient();

        var robots = await client.GetStringAsync("/robots.txt");
        Assert.Contains("Sitemap: https://www.khabarwa.live/sitemap.xml", robots);
        Assert.Contains("Sitemap: https://www.khabarwa.live/news-sitemap.xml", robots);

        var badRender = await client.GetAsync("/api/v1/seo/render?path=relative-path");
        Assert.Equal(HttpStatusCode.BadRequest, badRender.StatusCode);
    }
}
