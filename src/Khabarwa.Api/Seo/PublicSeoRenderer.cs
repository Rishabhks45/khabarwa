using System.Net;
using System.Text;
using System.Text.Json;
using Khabarwa.Application.Contracts.News;

namespace Khabarwa.Api.Seo;
public sealed class PublicSeoRenderer(Uri origin,string publisher,Uri? mediaOrigin=null)
{
    private static string E(string? value)=>WebUtility.HtmlEncode(value??"");
    public string Url(string path)=>new Uri(origin,path).AbsoluteUri;
    public string ArticleUrl(string slug)=>Url("news/"+Uri.EscapeDataString(slug));
    public string ImageUrl(Guid id)=>new Uri(mediaOrigin??origin,$"api/v1/media/{id}/social.jpg").AbsoluteUri;
    private string BrandHeader() =>
        "<header class=\"border-b border-slate-200 bg-white\">" +
        "<div class=\"mx-auto flex max-w-5xl items-center justify-between gap-3 px-5 py-4\">" +
        "<a href=\"/\" class=\"flex items-center gap-3\"><span class=\"flex size-10 shrink-0 items-center justify-center rounded-lg bg-red-700 text-2xl font-black text-white\">ख</span><span><span class=\"block text-xl font-black tracking-tight text-slate-950\">" + E(publisher) + "</span><span class=\"block text-xs font-medium text-red-700\">अपनी मिट्टी, अपनी खबर।</span></span></a>" +
        "</div></header>";
    public (string Head,string Body) Article(PublicArticle article)
    {
        var n=article.News;
        var title=string.IsNullOrWhiteSpace(article.SeoTitle)?n.Title:article.SeoTitle;
        var description=string.IsNullOrWhiteSpace(article.SeoDescription)?n.Summary:article.SeoDescription;
        var canonical=ArticleUrl(n.Slug);
        var head=new StringBuilder(Head(title,description,canonical,"article"));
        head.Append(Meta("article:published_time",n.PublishedAt.ToString("O"),true));
        head.Append(Meta("article:modified_time",article.UpdatedAt.ToString("O"),true));
        head.Append(Meta("article:section",n.Category,true));
        var json=new Dictionary<string,object?>
        {
            ["@context"]="https://schema.org",["@type"]="NewsArticle",
            ["headline"]=n.Title,["description"]=description,["inLanguage"]="hi",
            ["datePublished"]=n.PublishedAt,["dateModified"]=article.UpdatedAt,
            ["mainEntityOfPage"]=new Dictionary<string,string>{["@type"]="WebPage",["@id"]=canonical},
            ["author"]=new Dictionary<string,string>{["@type"]="Organization",["name"]=publisher,["url"]=Url("about")},
            ["publisher"]=new Dictionary<string,string>{["@type"]="Organization",["name"]=publisher},
            ["articleSection"]=n.Category,["keywords"]=article.Tags
        };
        if(n.FeaturedMediaId is Guid media)
        {
            var image=ImageUrl(media);
            head.Append(Meta("og:image",image,true)).Append(Meta("og:image:alt",n.ImageAlt??n.Title,true))
                .Append(Meta("og:image:type","image/jpeg",true)).Append(Meta("og:image:width","1080",true)).Append(Meta("og:image:height","1080",true))
                .Append(Meta("twitter:image",image)).Append(Meta("twitter:image:alt",n.ImageAlt??n.Title));
            json["image"]=new[]{image};
        }
        // Default JSON serializer escapes HTML-sensitive characters, including script closing tags.
        head.Append("<script type=\"application/ld+json\">").Append(JsonSerializer.Serialize(json)).Append("</script>");
        var body=new StringBuilder("<main class=\"min-h-screen bg-slate-50 text-slate-950\">").Append(BrandHeader()).Append("<div class=\"mx-auto max-w-3xl p-5\"><article class=\"rounded-xl border border-slate-200 bg-white p-5\">");
        body.Append("<p class=\"text-sm text-red-700\">").Append(E(n.Category)).Append("</p><h1 class=\"text-3xl font-bold\">").Append(E(n.Title)).Append("</h1><p>").Append(E(n.Summary)).Append("</p><time datetime=\"").Append(E(n.PublishedAt.ToString("O"))).Append("\">").Append(E(n.PublishedAt.ToOffset(TimeSpan.FromMinutes(330)).ToString("dd/MM/yyyy HH:mm"))).Append(" IST</time>");
        if(n.FeaturedMediaId is Guid imageId)body.Append("<figure><img class=\"w-full\" src=\"").Append(E(new Uri(mediaOrigin??origin,$"api/v1/media/{imageId}/content").AbsoluteUri)).Append("\" alt=\"").Append(E(n.ImageAlt)).Append("\"><figcaption>").Append(E(article.ImageCredit)).Append("</figcaption></figure>");
        foreach(var raw in article.Content.Replace("\r","").Split('\n'))
        {
            var line=raw.Trim();
            if(line.Length==0)continue;
            if(line.StartsWith("## "))body.Append("<h2 class=\"mt-4 text-xl font-bold\">").Append(E(line[3..])).Append("</h2>");
            else body.Append("<p class=\"mt-3\">").Append(E(line)).Append("</p>");
        }
        if(article.Corrections is {Count:>0} corrections)
        {
            body.Append("<section aria-label=\"Correction notices\"><h2>सुधार एवं स्पष्टीकरण</h2>");
            foreach(var correction in corrections)body.Append("<time datetime=\"").Append(E(correction.CreatedAt.ToString("O"))).Append("\">").Append(E(correction.CreatedAt.ToString("O"))).Append("</time><p>").Append(E(correction.Notice)).Append("</p>");
            body.Append("</section>");
        }
        if(article.Sources.Count>0)
        {
            body.Append("<h2>समाचार स्रोत</h2><ul>");
            foreach(var s in article.Sources)
                if(Uri.TryCreate(s.Url,UriKind.Absolute,out var u)&&u.Scheme is "https" or "http")
                    body.Append("<li><a rel=\"noopener noreferrer\" href=\"").Append(E(u.AbsoluteUri)).Append("\">").Append(E(s.Name)).Append("</a></li>");
            body.Append("</ul>");
        }
        body.Append("</article><aside class=\"mt-6\"><h2>संबंधित खबरें</h2>").Append(Links(article.Related)).Append("</aside></div></main>");
        return(head.ToString(),body.ToString());
    }
    public (string Head,string Body) Home(PublicHome home,IEnumerable<(string Label,string Path)>? navigation=null)=>
        (Head(publisher+" | बिहार की ताज़ा खबरें","बिहार की स्थानीय खबरें। अपनी मिट्टी, अपनी खबर।",Url(""),"website"),
        "<main class=\"min-h-screen bg-slate-50 text-slate-950\">"+BrandHeader()+
        "<div class=\"mx-auto max-w-5xl p-5\"><h1 class=\"text-2xl font-bold text-slate-950 sm:text-3xl\">खबरवा — बिहार की खबरें</h1>"+
        Navigation([("ताज़ा खबरें","latest"),("ब्रेकिंग","breaking"),("चर्चित खबरें","trending"),("स्थानीय खबरें","local-news"),("हमारे बारे में","about")])+
        Navigation(navigation??[])+"<h2 class=\"mt-6 border-l-4 border-red-700 pl-3 text-lg font-bold\">ताज़ा खबरें</h2>"+Links(home.Latest)+"</div></main>");
    public (string Head,string Body) Feed(string title,string path,PublicNewsPage page,bool index=true)
    {
        string PagePath(int number)=>path+(number<=1?"":(path.Contains('?')?"&":"?")+"page="+number);
        var body="<main class=\"min-h-screen bg-slate-50 text-slate-950\">"+BrandHeader()+"<div class=\"mx-auto max-w-5xl p-5\"><h1 class=\"text-2xl font-bold text-slate-950 sm:text-3xl\">"+E(title)+"</h1>"+
            (page.Items.Count==0?"<p class=\"mt-4 rounded-lg border border-slate-200 bg-white p-5 text-slate-600\">कोई खबर नहीं मिली।</p>":Links(page.Items));
        var links=new List<(string Label,string Path)>();
        if(page.Page>1)links.Add(("पिछला",PagePath(page.Page-1)));
        if((long)page.Page*page.PageSize<page.Total)links.Add(("अगला",PagePath(page.Page+1)));
        return(Head(title+" | "+publisher,title,Url(PagePath(page.Page)),"website",index),body+Navigation(links)+"</div></main>");
    }
    public (string Head,string Body) Info(string title,string path,IEnumerable<string> paragraphs,IEnumerable<(string Label,string Path)> links)=>
        (Head(title+" | "+publisher,title,Url(path),"website"),"<main class=\"min-h-screen bg-slate-50 text-slate-950\">"+BrandHeader()+"<div class=\"mx-auto max-w-3xl p-5\"><h1 class=\"text-2xl font-bold text-slate-950 sm:text-3xl\">"+E(title)+"</h1>"+
            string.Concat(paragraphs.Select(x=>"<p class=\"mt-3 text-slate-700\">"+E(x)+"</p>"))+Navigation(links)+"</div></main>");
    private string Navigation(IEnumerable<(string Label,string Path)> links)=>"<nav class=\"my-3 flex flex-wrap gap-2\">"+string.Concat(links.Select(x=>"<a class=\"rounded-full border border-slate-200 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:border-red-300 hover:text-red-700\" href=\""+E(Url(x.Path))+"\">"+E(x.Label)+"</a>"))+"</nav>";
    public static string MissingHead=>"<title>खबर उपलब्ध नहीं है</title><meta name=\"robots\" content=\"noindex,follow\">";
    private string Links(IEnumerable<PublicNewsItem> items)=>"<ul class=\"mt-3 divide-y divide-slate-200 rounded-xl border border-slate-200 bg-white\">"+string.Concat(items.Select(x=>"<li class=\"px-4 py-3\"><a class=\"font-semibold text-slate-900 hover:text-red-700\" href=\""+E(ArticleUrl(x.Slug))+"\">"+E(x.Title)+"</a></li>"))+"</ul>";
    private static string Meta(string name,string content,bool property=false)=>"<meta "+(property?"property":"name")+"=\""+E(name)+"\" content=\""+E(content)+"\">";
    private string Head(string title,string description,string canonical,string type,bool index=true)=>
        "<title>"+E(title)+"</title><link rel=\"canonical\" href=\""+E(canonical)+"\">"+
        Meta("description",description)+Meta("robots",index?"index,follow,max-image-preview:large":"noindex,follow")+
        Meta("og:title",title,true)+Meta("og:description",description,true)+Meta("og:url",canonical,true)+Meta("og:type",type,true)+
        Meta("og:site_name",publisher,true)+Meta("og:locale","hi_IN",true)+Meta("twitter:card","summary_large_image")+
        Meta("twitter:title",title)+Meta("twitter:description",description);
    public static string Inject(string template,string head,string body)
    {
        static string Replace(string value,string start,string end,string content)
        {
            var a=value.IndexOf(start,StringComparison.Ordinal);
            var b=value.IndexOf(end,StringComparison.Ordinal);
            if(a<0||b<a)throw new InvalidOperationException("WASM SEO template markers missing.");
            return value[..a]+content+value[(b+end.Length)..];
        }
        return Replace(Replace(template,"<!-- SEO_HEAD_START -->","<!-- SEO_HEAD_END -->",head),
            "<!-- SEO_BODY_START -->","<!-- SEO_BODY_END -->",body);
    }
}
