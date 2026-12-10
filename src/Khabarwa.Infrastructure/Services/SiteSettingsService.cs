using System.Net.Mail;
using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;
public sealed class SiteSettingsService(AppDbContext db,TimeProvider clock):ISiteSettingsService
{
    private static readonly IReadOnlyDictionary<string,string> Titles=new Dictionary<string,string>
    {
        ["privacy-policy"]="गोपनीयता नीति",["terms"]="नियम एवं शर्तें",["corrections-policy"]="सुधार नीति",["grievance-policy"]="शिकायत निवारण नीति"
    };
    private static SiteProfile Item(SiteSettings x)=>new(x.BrandName,x.Tagline,x.PublisherName,x.ContactEmail,x.GrievanceEmail,x.GrievanceOfficer,x.OfficeAddress,x.FacebookUrl,x.InstagramUrl,x.Version);
    private static PolicyItem Item(SitePolicy x)=>new(x.Key,x.Title,x.Body,x.IsPublished,x.Version,x.UpdatedAt);
    private static bool Text(string? value,int max,bool required=false)=>value is not null&&value.Length<=max&&(!required||!string.IsNullOrWhiteSpace(value))&&!value.Contains('\0');
    private static bool Email(string value)=>value.Length==0||MailAddress.TryCreate(value,out var address)&&address.Address==value&&!value.Any(char.IsControl);
    private static bool Social(string value,string domain)=>value.Length==0||Uri.TryCreate(value,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.UserInfo==""&&(u.Host.Equals(domain,StringComparison.OrdinalIgnoreCase)||u.Host.Equals("www."+domain,StringComparison.OrdinalIgnoreCase));
    public async Task<SiteProfile> ProfileAsync(CancellationToken ct)
    {
        var row=await db.SiteSettings.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==1,ct);
        return row is null?SiteProfile.Default:Item(row);
    }
    public async Task<PublicSiteSettings> PublicAsync(CancellationToken ct)=>
        new(await ProfileAsync(ct),(await db.SitePolicies.AsNoTracking().Where(x=>x.IsPublished).Select(x=>x.Key).ToListAsync(ct)).Where(Titles.ContainsKey).ToList());
    public async Task<(SettingsResult Result,SiteProfile? Profile)> SaveProfileAsync(SiteProfile request,CancellationToken ct)
    {
        if(request.Version<0||request.Version==int.MaxValue||!Text(request.BrandName,120,true)||!Text(request.Tagline,200,true)
            ||!Text(request.PublisherName,200)||!Text(request.ContactEmail,254)||!Text(request.GrievanceEmail,254)
            ||!Text(request.GrievanceOfficer,160)||!Text(request.OfficeAddress,1000)||!Text(request.FacebookUrl,2048)||!Text(request.InstagramUrl,2048)
            ||!Email(request.ContactEmail)||!Email(request.GrievanceEmail)||!Social(request.FacebookUrl,"facebook.com")||!Social(request.InstagramUrl,"instagram.com"))
            return(SettingsResult.Invalid,null);
        var row=await db.SiteSettings.SingleOrDefaultAsync(x=>x.Id==1,ct);
        if((row?.Version??0)!=request.Version)return(SettingsResult.Conflict,null);
        if(row is null){row=new SiteSettings();db.SiteSettings.Add(row);}
        row.BrandName=request.BrandName.Trim();row.Tagline=request.Tagline.Trim();row.PublisherName=request.PublisherName.Trim();
        row.ContactEmail=request.ContactEmail;row.GrievanceEmail=request.GrievanceEmail;row.GrievanceOfficer=request.GrievanceOfficer.Trim();
        row.OfficeAddress=request.OfficeAddress.Trim();row.FacebookUrl=request.FacebookUrl;row.InstagramUrl=request.InstagramUrl;
        row.UpdatedAt=clock.GetUtcNow();row.Version++;
        return await SaveAsync(ct)?(SettingsResult.Success,Item(row)):(SettingsResult.Conflict,null);
    }
    public async Task<IReadOnlyList<PolicyItem>> PoliciesAsync(CancellationToken ct)
    {
        var rows=await db.SitePolicies.AsNoTracking().ToDictionaryAsync(x=>x.Key,ct);
        return Titles.Select(x=>rows.TryGetValue(x.Key,out var row)?Item(row):new PolicyItem(x.Key,x.Value,"",false,0,null)).ToList();
    }
    public async Task<PolicyItem?> PublicPolicyAsync(string key,CancellationToken ct)
    {
        if(!Titles.ContainsKey(key))return null;
        var row=await db.SitePolicies.AsNoTracking().SingleOrDefaultAsync(x=>x.Key==key&&x.IsPublished,ct);
        return row is null?null:Item(row);
    }
    public async Task<(SettingsResult Result,PolicyItem? Policy)> SavePolicyAsync(string key,SavePolicyRequest request,CancellationToken ct)
    {
        if(!Titles.ContainsKey(key))return(SettingsResult.NotFound,null);
        if(request.Version<0||request.Version==int.MaxValue||!Text(request.Title,160,true)||!Text(request.Body,30000,request.IsPublished))
            return(SettingsResult.Invalid,null);
        var row=await db.SitePolicies.SingleOrDefaultAsync(x=>x.Key==key,ct);
        if((row?.Version??0)!=request.Version)return(SettingsResult.Conflict,null);
        if(row is null){row=new SitePolicy{Key=key};db.SitePolicies.Add(row);}
        row.Title=request.Title.Trim();row.Body=request.Body.Trim();row.IsPublished=request.IsPublished;row.Version++;row.UpdatedAt=clock.GetUtcNow();
        return await SaveAsync(ct)?(SettingsResult.Success,Item(row)):(SettingsResult.Conflict,null);
    }
    private async Task<bool> SaveAsync(CancellationToken ct)
    {
        try{await db.SaveChangesAsync(ct);return true;}
        catch(DbUpdateConcurrencyException){db.ChangeTracker.Clear();return false;}
        catch(DbUpdateException ex)when(ex.InnerException is PostgresException{SqlState:PostgresErrorCodes.UniqueViolation}){db.ChangeTracker.Clear();return false;}
    }
}
