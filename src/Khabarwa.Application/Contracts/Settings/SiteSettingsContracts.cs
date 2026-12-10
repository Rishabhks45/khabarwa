using System.ComponentModel.DataAnnotations;
namespace Khabarwa.Application.Contracts.Settings;

public sealed record SiteProfile(
    [Required,StringLength(120)]string BrandName,[Required,StringLength(200)]string Tagline,
    [StringLength(200)]string PublisherName,[StringLength(254)]string ContactEmail,
    [StringLength(254)]string GrievanceEmail,[StringLength(160)]string GrievanceOfficer,
    [StringLength(1000)]string OfficeAddress,[StringLength(2048)]string FacebookUrl,[StringLength(2048)]string InstagramUrl,
    int Version)
{
    public static SiteProfile Default=>new("खबरवा","अपनी मिट्टी, अपनी खबर।","","","","","","","",0);
}
public sealed record PolicyItem(string Key,string Title,string Body,bool IsPublished,int Version,DateTimeOffset? UpdatedAt);
public sealed record SavePolicyRequest([Required,StringLength(160)]string Title,[StringLength(30000)]string Body,bool IsPublished,int Version);
public sealed record PublicSiteSettings(SiteProfile Profile,IReadOnlyList<string> PublishedPolicyKeys);
public enum SettingsResult { Success,Invalid,Conflict,NotFound }
