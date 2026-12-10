namespace Khabarwa.Domain.Entities;
public sealed class SiteSettings
{
    public int Id {get;set;} = 1;
    public string BrandName {get;set;} = "";
    public string Tagline {get;set;} = "";
    public string PublisherName {get;set;} = "";
    public string ContactEmail {get;set;} = "";
    public string GrievanceEmail {get;set;} = "";
    public string GrievanceOfficer {get;set;} = "";
    public string OfficeAddress {get;set;} = "";
    public string FacebookUrl {get;set;} = "";
    public string InstagramUrl {get;set;} = "";
    public DateTimeOffset UpdatedAt {get;set;}
    public int Version {get;set;}
}
