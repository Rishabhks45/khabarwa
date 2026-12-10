using System.Xml.Linq;
using Khabarwa.Application.Services;
using Khabarwa.Application.Contracts.News;

namespace Khabarwa.Api.Seo;
public static class PublicSeoEndpoints
{
    private const int Chunk=1000;
    private static readonly XNamespace SitemapNs="http://www.sitemaps.org/schemas/sitemap/0.9";
    private static readonly XNamespace NewsNs="http://www.google.com/schemas/sitemap-news/0.9";
    public static void MapPublicSeo(this WebApplication app)
    {
        if(!app.Configuration.GetValue<bool>("Seo:HostWasm"))return;
        var raw=app.Configuration["Seo:PublicOrigin"];
        if(!Uri.TryCreate(raw,UriKind.Absolute,out var origin)||origin.Scheme!="https"||origin.UserInfo!=""||origin.AbsolutePath!="/"||origin.Query!=""||origin.Fragment!="")
            throw new InvalidOperationException("Seo:PublicOrigin must be an HTTPS origin.");
        var template=Path.Combine(app.Environment.WebRootPath??Path.Combine(app.Environment.ContentRootPath,"wwwroot"),"index.html");
        if(!File.Exists(template))throw new InvalidOperationException("Deploy the published WASM wwwroot to API wwwroot.");
        var publisher=app.Configuration["Seo:PublisherName"]??"खबरवा";
        var renderer=new PublicSeoRenderer(origin,publisher);
        async Task<IResult> Html(HttpContext context,string head,string body,int status=200)
        {
            context.Response.Headers.CacheControl="no-store";
            var shell=await File.ReadAllTextAsync(template,context.RequestAborted);
            return Results.Content(PublicSeoRenderer.Inject(shell,head,body),"text/html; charset=utf-8",statusCode:status);
        }
        app.MapGet("/",async (HttpContext ctx,IPublicNewsService service)=>
        {
            var page=renderer.Home(await service.HomeAsync(ctx.RequestAborted));
            return await Html(ctx,page.Head,page.Body);
        }).AllowAnonymous();
        app.MapGet("/news/{slug}",async (string slug,HttpContext ctx,IPublicNewsService service)=>
        {
            var article=await service.ArticleAsync(slug,ctx.RequestAborted);
            if(article is null)return await Html(ctx,PublicSeoRenderer.MissingHead,"<main><h1>खबर उपलब्ध नहीं है।</h1></main>",404);
            var page=renderer.Article(article);
            return await Html(ctx,page.Head,page.Body);
        }).AllowAnonymous();
        app.MapGet("/latest",async (HttpContext ctx,IPublicNewsService service)=>
        {
            var page=renderer.Feed("ताज़ा खबरें",renderer.Url("latest"),await service.ListAsync(null,null,null,false,1,20,ctx.RequestAborted));
            return await Html(ctx,page.Head,page.Body);
        }).AllowAnonymous();
        app.MapGet("/robots.txt",()=>Results.Text("User-agent: *\nDisallow: /admin/\nDisallow: /editorial/\nDisallow: /backoffice/\nDisallow: /account/\nDisallow: /api/v1/admin/\nDisallow: /api/v1/editorial/\nDisallow: /api/v1/auth/\nDisallow: /api/v1/integration/\nSitemap: "+renderer.Url("sitemap.xml")+"\nSitemap: "+renderer.Url("news-sitemap.xml")+"\n","text/plain; charset=utf-8")).AllowAnonymous();
        app.MapGet("/sitemap.xml",async (IPublicNewsService service,CancellationToken ct)=>
        {
            var count=await service.SitemapCountAsync(ct);
            var pages=Math.Max(1,(int)Math.Ceiling(count/(double)Chunk));
            var root=new XElement(SitemapNs+"sitemapindex",Enumerable.Range(1,pages).Select(i=>new XElement(SitemapNs+"sitemap",new XElement(SitemapNs+"loc",renderer.Url($"sitemaps/articles-{i}.xml")))));
            return Xml(root);
        }).AllowAnonymous();
        app.MapGet("/sitemaps/articles-{page:int}.xml",async (int page,IPublicNewsService service,CancellationToken ct)=>
        {
            if(page<1||page>int.MaxValue/Chunk)return Results.NotFound();
            var rows=await service.SitemapAsync(false,(page-1)*Chunk,Chunk,ct);
            if(page>1&&rows.Count==0)return Results.NotFound();
            var root=new XElement(SitemapNs+"urlset");
            if(page==1){root.Add(new XElement(SitemapNs+"url",new XElement(SitemapNs+"loc",renderer.Url(""))));root.Add(new XElement(SitemapNs+"url",new XElement(SitemapNs+"loc",renderer.Url("latest"))));}
            foreach(var row in rows)root.Add(new XElement(SitemapNs+"url",new XElement(SitemapNs+"loc",renderer.ArticleUrl(row.Slug)),new XElement(SitemapNs+"lastmod",row.UpdatedAt.ToString("O"))));
            return Xml(root);
        }).AllowAnonymous();
        app.MapGet("/news-sitemap.xml",async (IPublicNewsService service,CancellationToken ct)=>
        {
            var rows=await service.SitemapAsync(true,0,Chunk,ct);
            var root=new XElement(SitemapNs+"urlset",new XAttribute(XNamespace.Xmlns+"news",NewsNs));
            foreach(var row in rows)root.Add(new XElement(SitemapNs+"url",new XElement(SitemapNs+"loc",renderer.ArticleUrl(row.Slug)),
                new XElement(NewsNs+"news",new XElement(NewsNs+"publication",new XElement(NewsNs+"name",publisher),new XElement(NewsNs+"language","hi")),new XElement(NewsNs+"publication_date",row.PublishedAt.ToString("O")),new XElement(NewsNs+"title",row.Title))));
            return Xml(root);
        }).AllowAnonymous();
    }
    private static IResult Xml(XElement root)=>Results.Text(new XDocument(new XDeclaration("1.0","utf-8",null),root).ToString(),"application/xml; charset=utf-8");
}
