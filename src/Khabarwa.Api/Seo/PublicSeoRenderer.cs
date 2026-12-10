using System.Net;
using System.Text;
using System.Text.Json;
using Khabarwa.Application.Contracts.News;

namespace Khabarwa.Api.Seo;
public sealed class PublicSeoRenderer(Uri origin,string publisher)
{
    private static string E(string? value)=>WebUtility.HtmlEncode(value??"");
    public string Url(string path)=>new Uri(origin,path).AbsoluteUri;
    public string ArticleUrl(string slug)=>Url("news/"+Uri.EscapeDataString(slug));
    public string ImageUrl(Guid id)=>Url($"api/v1/media/{id}/social.jpg");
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
            head.Append(Meta("og:image",image,true)).Append(Meta("og:image:alt",n.ImageAlt??n.Title,true));
            json["image"]=new[]{image};
        }
        // Default JSON serializer escapes HTML-sensitive characters, including script closing tags.
        head.Append("<script type=\"application/ld+json\">").Append(JsonSerializer.Serialize(json)).Append("</script>");
        var body=new StringBuilder("<main class=\"mx-auto max-w-3xl p-5\"><nav><a href=\"/\">खबरवा</a></nav><article>");
        body.Append("<p class=\"text-sm text-red-700\">").Append(E(n.Category)).Append("</p><h1 class=\"text-3xl font-bold\">").Append(E(n.Title)).Append("</h1><p>").Append(E(n.Summary)).Append("</p><time datetime=\"").Append(E(n.PublishedAt.ToString("O"))).Append("\">").Append(E(n.PublishedAt.ToOffset(TimeSpan.FromMinutes(330)).ToString("dd/MM/yyyy HH:mm"))).Append(" IST</time>");
        if(n.FeaturedMediaId is Guid imageId)body.Append("<figure><img class=\"w-full\" src=\"").Append(E(Url($"api/v1/media/{imageId}/content"))).Append("\" alt=\"").Append(E(n.ImageAlt)).Append("\"><figcaption>").Append(E(article.ImageCredit)).Append("</figcaption></figure>");
        foreach(var raw in article.Content.Replace("\r","").Split('\n'))
        {
            var line=raw.Trim();
            if(line.Length==0)continue;
            if(line.StartsWith("## "))body.Append("<h2 class=\"mt-4 text-xl font-bold\">").Append(E(line[3..])).Append("</h2>");
            else body.Append("<p class=\"mt-3\">").Append(E(line)).Append("</p>");
        }
        if(article.Sources.Count>0)
        {
            body.Append("<h2>समाचार स्रोत</h2><ul>");
            foreach(var s in article.Sources)
                if(Uri.TryCreate(s.Url,UriKind.Absolute,out var u)&&u.Scheme is "https" or "http")
                    body.Append("<li><a rel=\"noopener noreferrer\" href=\"").Append(E(u.AbsoluteUri)).Append("\">").Append(E(s.Name)).Append("</a></li>");
            body.Append("</ul>");
        }
        body.Append("</article><aside><h2>संबंधित खबरें</h2>").Append(Links(article.Related)).Append("</aside></main>");
        return(head.ToString(),body.ToString());
    }
    public (string Head,string Body) Home(PublicHome home)=>
        (Head(publisher+" | बिहार की ताज़ा खबरें","बिहार की स्थानीय खबरें। अपनी मिट्टी, अपनी खबर।",Url(""),"website"),
        "<main class=\"mx-auto max-w-5xl p-5\"><h1 class=\"text-3xl font-bold\">खबरवा — बिहार की खबरें</h1><h2>ताज़ा खबरें</h2>"+Links(home.Latest)+"</main>");
    public (string Head,string Body) Feed(string title,string canonical,PublicNewsPage page)=>
        (Head(title+" | "+publisher,title,canonical,"website"),"<main class=\"mx-auto max-w-5xl p-5\"><a href=\"/\">खबरवा</a><h1 class=\"text-3xl font-bold\">"+E(title)+"</h1>"+Links(page.Items)+"</main>");
    public static string MissingHead=>"<title>खबर उपलब्ध नहीं है</title><meta name=\"robots\" content=\"noindex,follow\">";
    private string Links(IEnumerable<PublicNewsItem> items)=>"<ul>"+string.Concat(items.Select(x=>"<li class=\"py-2\"><a href=\""+E(ArticleUrl(x.Slug))+"\">"+E(x.Title)+"</a></li>"))+"</ul>";
    private static string Meta(string name,string content,bool property=false)=>"<meta "+(property?"property":"name")+"=\""+E(name)+"\" content=\""+E(content)+"\">";
    private string Head(string title,string description,string canonical,string type)=>
        "<title>"+E(title)+"</title><link rel=\"canonical\" href=\""+E(canonical)+"\">"+
        Meta("description",description)+Meta("robots","index,follow,max-image-preview:large")+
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
