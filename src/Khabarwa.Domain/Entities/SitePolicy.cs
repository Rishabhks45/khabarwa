namespace Khabarwa.Domain.Entities;
public sealed class SitePolicy
{
    public string Key {get;set;} = "";
    public string Title {get;set;} = "";
    public string Body {get;set;} = "";
    public bool IsPublished {get;set;}
    public DateTimeOffset UpdatedAt {get;set;}
    public int Version {get;set;}
}
