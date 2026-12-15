using System.Xml.Linq;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.WebUtilities;

namespace Khabarwa.Api.Seo;

public static class PublicSeoEndpoints
{
    private const int Chunk = 1000;
    private static readonly XNamespace SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private static readonly XNamespace NewsNs = "http://www.google.com/schemas/sitemap-news/0.9";

    public sealed record RenderedSeoPayload(int StatusCode, string Head, string Body);

    private static bool TryValidHttpsOrigin(string? raw, out Uri? origin)
    {
        if (Uri.TryCreate(raw, UriKind.Absolute, out var parsed) &&
            parsed.Scheme == Uri.UriSchemeHttps &&
            parsed.UserInfo == "" &&
            parsed.AbsolutePath == "/" &&
            parsed.Query == "" &&
            parsed.Fragment == "")
        {
            origin = parsed;
            return true;
        }

        origin = null;
        return false;
    }

    public static void MapPublicSeo(this WebApplication app)
    {
        var hostWasm = app.Configuration.GetValue<bool>("Seo:HostWasm");
        var raw = app.Configuration["Seo:PublicOrigin"];
        var validOrigin = TryValidHttpsOrigin(raw, out var origin);

        if (!hostWasm && !validOrigin)
            return;

        if (!validOrigin || origin is null)
            throw new InvalidOperationException("Seo:PublicOrigin must be an HTTPS origin.");

        Uri? mediaOrigin = null;
        var rawMediaOrigin = app.Configuration["Seo:MediaOrigin"] ?? app.Configuration["Social:PublicApiOrigin"];
        if (TryValidHttpsOrigin(rawMediaOrigin, out var parsedMedia))
            mediaOrigin = parsedMedia;

        var publisher = app.Configuration["Seo:PublisherName"] ?? "खबरवा";
        var renderer = new PublicSeoRenderer(origin, publisher, mediaOrigin);

        static RenderedSeoPayload MissingPayload() =>
            new(404, PublicSeoRenderer.MissingHead, "<main><h1>पेज उपलब्ध नहीं है।</h1></main>");

        static async Task<RenderedSeoPayload> RenderFeedAsync(
            PublicSeoRenderer renderer,
            IPublicNewsService service,
            IMasterDataService masters,
            string kind,
            string? key,
            int? pageNumber,
            string? search,
            CancellationToken ct)
        {
            var number = pageNumber ?? 1;
            if (number < 1 || number > 100000) return MissingPayload();
            string title, path;
            PublicNewsPage result;
            switch (kind)
            {
                case "category":
                    var category = (await masters.CategoriesAsync(false, ct)).FirstOrDefault(x => x.Slug == key);
                    if (category is null) return MissingPayload();
                    title = category.NameHindi + " की खबरें";
                    path = "category/" + Uri.EscapeDataString(category.Slug);
                    result = await service.ListAsync(category.Slug, null, null, false, number, 20, ct);
                    break;
                case "district":
                case "state":
                case "subdivision":
                case "block":
                    var level = kind switch
                    {
                        "district" => RegionLevel.District,
                        "state" => RegionLevel.State,
                        "subdivision" => RegionLevel.Subdivision,
                        _ => RegionLevel.Block
                    };
                    var local = level is RegionLevel.Subdivision or RegionLevel.Block;
                    Guid.TryParse(key, out var localId);
                    var region = (await masters.RegionsAsync(level, null, false, ct))
                        .FirstOrDefault(x => local ? x.Id == localId : x.Slug == key);
                    if (region is null) return MissingPayload();
                    title = region.NameHindi + " की खबरें";
                    path = kind + "/" + (local ? region.Id.ToString() : Uri.EscapeDataString(region.Slug));
                    result = level switch
                    {
                        RegionLevel.State => await service.StateAsync(region.Slug, number, 20, ct),
                        RegionLevel.District => await service.ListAsync(null, region.Slug, null, false, number, 20, ct),
                        _ => await service.LocalAsync(region.Id, level == RegionLevel.Block, number, 20, ct)
                    };
                    break;
                case "breaking":
                    title = "ब्रेकिंग न्यूज़";
                    path = kind;
                    result = await service.ListAsync(null, null, null, true, number, 20, ct);
                    break;
                case "trending":
                    title = "चर्चित खबरें";
                    path = kind;
                    result = await service.TrendingAsync(number, 20, ct);
                    break;
                case "search":
                    var term = (search ?? "").Trim();
                    if (term.Length > 200) return new(400, PublicSeoRenderer.MissingHead, "<main><h1>खोज अमान्य है।</h1></main>");
                    title = "खोज: " + term;
                    path = "search?q=" + Uri.EscapeDataString(term);
                    result = string.IsNullOrWhiteSpace(term)
                        ? new PublicNewsPage([], 0, number, 20)
                        : await service.ListAsync(null, null, term, false, number, 20, ct);
                    break;
                default:
                    title = "ताज़ा खबरें";
                    path = "latest";
                    result = await service.ListAsync(null, null, null, false, number, 20, ct);
                    break;
            }

            if (number > 1 && result.Items.Count == 0) return MissingPayload();
            var rendered = renderer.Feed(title, path, result, kind != "search" && result.Items.Count > 0);
            return new(200, rendered.Head, rendered.Body);
        }

        static async Task<RenderedSeoPayload> RenderPathAsync(
            string rawPath,
            PublicSeoRenderer renderer,
            IPublicNewsService service,
            IMasterDataService masters,
            ISiteSettingsService settings,
            CancellationToken ct)
        {
            var qIndex = rawPath.IndexOf('?');
            var routePath = (qIndex >= 0 ? rawPath[..qIndex] : rawPath).Trim();
            if (routePath.Length > 1) routePath = routePath.TrimEnd('/');
            var query = qIndex >= 0
                ? QueryHelpers.ParseQuery(rawPath[qIndex..])
                : new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>(StringComparer.OrdinalIgnoreCase);

            int? pageNumber = query.TryGetValue("page", out var pageVal) && int.TryParse(pageVal.FirstOrDefault(), out var p) ? p : null;

            if (routePath == "/")
            {
                var links = (await masters.CategoriesAsync(false, ct)).Select(x => (x.NameHindi, "category/" + Uri.EscapeDataString(x.Slug)))
                    .Concat((await masters.RegionsAsync(RegionLevel.State, null, false, ct)).Select(x => (x.NameHindi, "state/" + Uri.EscapeDataString(x.Slug))))
                    .Concat((await masters.RegionsAsync(RegionLevel.District, null, false, ct)).DistinctBy(x => x.Slug).Select(x => (x.NameHindi, "district/" + Uri.EscapeDataString(x.Slug))));
                var page = renderer.Home(await service.HomeAsync(ct), links);
                return new(200, page.Head, page.Body);
            }

            var segments = routePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 2 && segments[0] == "news")
            {
                var slug = Uri.UnescapeDataString(segments[1]);
                var article = await service.ArticleAsync(slug, ct);
                if (article is null)
                    return new(404, PublicSeoRenderer.MissingHead, "<main><h1>खबर उपलब्ध नहीं है।</h1></main>");
                var page = renderer.Article(article);
                return new(200, page.Head, page.Body);
            }

            if (segments.Length == 1 && segments[0] is "latest" or "breaking" or "trending")
                return await RenderFeedAsync(renderer, service, masters, segments[0], null, pageNumber, null, ct);

            if (segments.Length == 2 && segments[0] is "category" or "district" or "state" or "subdivision" or "block")
                return await RenderFeedAsync(renderer, service, masters, segments[0], Uri.UnescapeDataString(segments[1]), pageNumber, null, ct);

            if (segments.Length == 1 && segments[0] == "search")
            {
                var search = query.TryGetValue("q", out var qVal) ? qVal.FirstOrDefault() : null;
                return await RenderFeedAsync(renderer, service, masters, "search", null, pageNumber, search, ct);
            }

            if (segments.Length == 1 && segments[0] == "about")
            {
                var page = renderer.Info("हमारे बारे में", "about",
                    ["अपनी मिट्टी, अपनी खबर।", "खबरवा का उद्देश्य बिहार की स्थानीय खबरों को पाठकों तक हिंदी में पहुँचाना है। राज्य, जिले और विषय के आधार पर समाचार खोजे जा सकते हैं।", "समाचारों को प्रकाशन से पहले संपादकीय समीक्षा के लिए भेजा जाता है। प्रकाशित खबरों में उपलब्ध स्रोतों के लिंक दिए जा सकते हैं।"],
                    [("संपादकीय प्रक्रिया", "editorial-policy")]);
                return new(200, page.Head, page.Body);
            }

            if (segments.Length == 1 && segments[0] == "editorial-policy")
            {
                var page = renderer.Info("संपादकीय प्रक्रिया", "editorial-policy",
                    ["खबरवा में बाहरी इंटीग्रेशन से प्राप्त समाचार अपने आप प्रकाशित नहीं होते। वे संपादकीय समीक्षा और स्वीकृति के लिए भेजे जाते हैं।", "प्रकाशन से पहले समाचार के स्रोत, शीर्षक और विवरण की जाँच करना संपादकीय प्रक्रिया का हिस्सा है। किसी समाचार को अस्वीकृत या संग्रहित किया जा सकता है।", "पाठक प्रकाशित समाचार के साथ उपलब्ध स्रोतों को देख सकते हैं।"],
                    []);
                return new(200, page.Head, page.Body);
            }

            if (segments.Length == 1 && segments[0] is "privacy-policy" or "terms" or "corrections-policy" or "grievance-policy")
            {
                var policy = await settings.PublicPolicyAsync(segments[0], ct);
                if (policy is null) return MissingPayload();
                var page = renderer.Info(policy.Title, segments[0],
                    policy.Body.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries),
                    [("संपर्क", "contact")]);
                return new(200, page.Head, page.Body);
            }

            if (segments.Length == 1 && segments[0] == "contact")
            {
                var profile = await settings.ProfileAsync(ct);
                var lines = new List<string>();
                if (profile.PublisherName.Length > 0) lines.Add("प्रकाशक: " + profile.PublisherName);
                if (profile.ContactEmail.Length > 0) lines.Add("ईमेल: " + profile.ContactEmail);
                if (profile.OfficeAddress.Length > 0) lines.Add("कार्यालय: " + profile.OfficeAddress);
                if (profile.GrievanceOfficer.Length > 0) lines.Add("शिकायत अधिकारी: " + profile.GrievanceOfficer);
                if (profile.GrievanceEmail.Length > 0) lines.Add("शिकायत ईमेल: " + profile.GrievanceEmail);
                if (lines.Count == 0) lines.Add("संपर्क विवरण अभी प्रकाशित नहीं हैं।");
                var page = renderer.Info("संपर्क", "contact", lines, []);
                return new(200, page.Head, page.Body);
            }

            if (segments.Length == 1 && segments[0] == "local-news")
            {
                var districts = await masters.RegionsAsync(RegionLevel.District, null, false, ct);
                var page = renderer.Info("अपने इलाके की खबरें", "local-news",
                    ["जिला, अनुमंडल और प्रखंड चुनें।"],
                    districts.DistinctBy(x => x.Slug).Select(x => (x.NameHindi, "district/" + Uri.EscapeDataString(x.Slug))));
                return new(200, page.Head, page.Body);
            }

            return MissingPayload();
        }

        // Headless SEO endpoint consumed by Cloudflare Pages _worker.js (and usable when HostWasm=false).
        app.MapGet("/api/v1/seo/render", async (string? path, HttpContext ctx, IPublicNewsService service, IMasterDataService masters, ISiteSettingsService settings) =>
        {
            var normalized = string.IsNullOrWhiteSpace(path) ? "/" : path.Trim();
            if (!normalized.StartsWith('/') || normalized.Length > 512 || normalized.Contains('\r') || normalized.Contains('\n'))
                return Results.BadRequest();

            ctx.Response.Headers.CacheControl = "no-store";
            var payload = await RenderPathAsync(normalized, renderer, service, masters, settings, ctx.RequestAborted);
            return Results.Json(payload);
        }).AllowAnonymous();

        app.MapGet("/robots.txt", () => Results.Text(
            "User-agent: *\nDisallow: /admin/\nDisallow: /editorial/\nDisallow: /backoffice/\nDisallow: /account/\nDisallow: /api/v1/admin/\nDisallow: /api/v1/editorial/\nDisallow: /api/v1/auth/\nDisallow: /api/v1/integration/\nSitemap: " +
            renderer.Url("sitemap.xml") + "\nSitemap: " + renderer.Url("news-sitemap.xml") + "\n",
            "text/plain; charset=utf-8")).AllowAnonymous();

        app.MapGet("/sitemap.xml", async (IPublicNewsService service, CancellationToken ct) =>
        {
            var count = await service.SitemapCountAsync(ct);
            var pages = Math.Max(1, (int)Math.Ceiling(count / (double)Chunk));
            var root = new XElement(SitemapNs + "sitemapindex",
                Enumerable.Range(1, pages).Select(i => new XElement(SitemapNs + "sitemap",
                    new XElement(SitemapNs + "loc", renderer.Url($"sitemaps/articles-{i}.xml")))));
            return Xml(root);
        }).AllowAnonymous();

        app.MapGet("/sitemaps/articles-{page:int}.xml", async (int page, IPublicNewsService service, CancellationToken ct) =>
        {
            if (page < 1 || page > int.MaxValue / Chunk) return Results.NotFound();
            var rows = await service.SitemapAsync(false, (page - 1) * Chunk, Chunk, ct);
            if (page > 1 && rows.Count == 0) return Results.NotFound();
            var root = new XElement(SitemapNs + "urlset");
            if (page == 1)
                foreach (var p in new[] { "", "about", "editorial-policy", "local-news" })
                    root.Add(new XElement(SitemapNs + "url", new XElement(SitemapNs + "loc", renderer.Url(p))));
            foreach (var row in rows)
                root.Add(new XElement(SitemapNs + "url",
                    new XElement(SitemapNs + "loc", renderer.ArticleUrl(row.Slug)),
                    new XElement(SitemapNs + "lastmod", row.UpdatedAt.ToString("O"))));
            return Xml(root);
        }).AllowAnonymous();

        app.MapGet("/news-sitemap.xml", async (IPublicNewsService service, CancellationToken ct) =>
        {
            var rows = await service.SitemapAsync(true, 0, Chunk, ct);
            var root = new XElement(SitemapNs + "urlset", new XAttribute(XNamespace.Xmlns + "news", NewsNs));
            foreach (var row in rows)
                root.Add(new XElement(SitemapNs + "url",
                    new XElement(SitemapNs + "loc", renderer.ArticleUrl(row.Slug)),
                    new XElement(NewsNs + "news",
                        new XElement(NewsNs + "publication",
                            new XElement(NewsNs + "name", publisher),
                            new XElement(NewsNs + "language", "hi")),
                        new XElement(NewsNs + "publication_date", row.PublishedAt.ToString("O")),
                        new XElement(NewsNs + "title", row.Title))));
            return Xml(root);
        }).AllowAnonymous();

        if (!hostWasm)
            return;

        var template = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html");
        if (!File.Exists(template)) throw new InvalidOperationException("Deploy the published WASM wwwroot to API wwwroot.");

        async Task<IResult> Html(HttpContext context, RenderedSeoPayload payload)
        {
            if (payload.StatusCode == 400) return Results.BadRequest();
            context.Response.Headers.CacheControl = "no-store";
            var shell = await File.ReadAllTextAsync(template, context.RequestAborted);
            return Results.Content(PublicSeoRenderer.Inject(shell, payload.Head, payload.Body), "text/html; charset=utf-8", statusCode: payload.StatusCode);
        }

        async Task<IResult> HandleHtmlRoute(HttpContext ctx, IPublicNewsService service, IMasterDataService masters, ISiteSettingsService settings)
        {
            var rawPath = ctx.Request.Path.Value + ctx.Request.QueryString.Value;
            var payload = await RenderPathAsync(rawPath, renderer, service, masters, settings, ctx.RequestAborted);
            return await Html(ctx, payload);
        }

        app.MapGet("/", HandleHtmlRoute).AllowAnonymous();
        app.MapGet("/news/{slug}", HandleHtmlRoute).AllowAnonymous();
        foreach (var kind in new[] { "latest", "breaking", "trending" })
            app.MapGet("/" + kind, HandleHtmlRoute).AllowAnonymous();
        foreach (var kind in new[] { "category", "district", "state", "subdivision", "block" })
            app.MapGet("/" + kind + "/{key}", HandleHtmlRoute).AllowAnonymous();
        app.MapGet("/search", HandleHtmlRoute).AllowAnonymous();
        foreach (var pagePath in new[] { "about", "editorial-policy", "privacy-policy", "terms", "corrections-policy", "grievance-policy", "contact", "local-news" })
            app.MapGet("/" + pagePath, HandleHtmlRoute).AllowAnonymous();
    }

    private static IResult Xml(XElement root) =>
        Results.Text(new XDocument(new XDeclaration("1.0", "utf-8", null), root).ToString(), "application/xml; charset=utf-8");
}
