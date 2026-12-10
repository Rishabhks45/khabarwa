using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.Advertising;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;

public sealed class AdvertisementService(AppDbContext db,IConfiguration configuration,TimeProvider clock):IAdvertisementService
{
    private static readonly IReadOnlyDictionary<string,string> Slots=new Dictionary<string,string>(StringComparer.Ordinal)
    {
        ["home-top"]="Homepage top",
        ["home-between-sections"]="Homepage between sections",
        ["article-before-body"]="Article before body",
        ["article-after-body"]="Article after body"
    };
    private string? Publisher()
    {
        var value=configuration["Advertising:PublisherId"]?.Trim();
        return value is not null&&Regex.IsMatch(value,@"\Apub-[0-9]{16}\z")?value:null;
    }
    public AdvertisementSettings Settings()
    {
        var publisher=Publisher();
        return new(publisher is not null,publisher is not null&&bool.TryParse(configuration["Advertising:AdSenseEnabled"],out var enabled)&&enabled,publisher);
    }
    public string? AdsTxt()=>Publisher() is { } publisher?$"google.com, {publisher}, DIRECT, f08c47fec0942fa0\n":null;
    private static AdvertisementPlacementItem Item(AdvertisementPlacement row)=>new(row.Key,Slots[row.Key],row.Mode,row.Enabled,row.Title,
        row.Description,row.DestinationUrl,row.AdUnitId,row.StartsAt,row.EndsAt,row.UpdatedAt,row.Version);
    public async Task<IReadOnlyList<AdvertisementPlacementItem>> ListAsync(CancellationToken ct)
    {
        var rows=await db.AdvertisementPlacements.AsNoTracking().ToDictionaryAsync(x=>x.Key,ct);
        return Slots.Select(x=>rows.TryGetValue(x.Key,out var row)?Item(row):new AdvertisementPlacementItem(x.Key,x.Value,"House",false,"","","","",null,null,null,0)).ToList();
    }
    public async Task<IReadOnlyList<PublicAdvertisement>> ActiveAsync(CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        var settings=Settings();
        var rows=await db.AdvertisementPlacements.AsNoTracking().Where(x=>x.Enabled
            && (x.StartsAt==null||x.StartsAt<=now)&&(x.EndsAt==null||x.EndsAt>now)).ToListAsync(ct);
        return rows.Where(x=>Slots.ContainsKey(x.Key))
            .Where(x=>x.Mode=="House"||x.Mode=="AdSense"&&settings.AdSenseEnabled)
            .Select(x=>new PublicAdvertisement(x.Key,x.Mode,x.Title,x.Description,x.DestinationUrl,
                x.Mode=="AdSense"?"ca-"+settings.PublisherId:null,x.Mode=="AdSense"?x.AdUnitId:null)).ToList();
    }
    public async Task<(AdvertisementResult Result,AdvertisementPlacementItem? Item)> SaveAsync(string key,SaveAdvertisementRequest request,CancellationToken ct)
    {
        if(!Slots.ContainsKey(key))return(AdvertisementResult.NotFound,null);
        if(request.Mode is not ("House" or "AdSense")||request.Version<0||request.Version==int.MaxValue
            ||request.Title is null||request.Title.Length>160||request.Description is null||request.Description.Length>300
            ||request.DestinationUrl is null||request.DestinationUrl.Length>2048||request.AdUnitId is null||request.AdUnitId.Length>32
            ||request.StartsAt.HasValue&&request.EndsAt.HasValue&&request.EndsAt<=request.StartsAt)return(AdvertisementResult.Invalid,null);
        var title=request.Title.Trim();var description=request.Description.Trim();var url=request.DestinationUrl.Trim();var unit=request.AdUnitId.Trim();
        if(request.Mode=="House")
        {
            if((request.Enabled||url.Length>0)&&(!Uri.TryCreate(url,UriKind.Absolute,out var destination)||destination.Scheme!="https"
                ||destination.UserInfo!=""||string.IsNullOrWhiteSpace(destination.Host)))return(AdvertisementResult.Invalid,null);
            if(request.Enabled&&title.Length==0)return(AdvertisementResult.Invalid,null);
            unit="";
        }
        else
        {
            if((request.Enabled||unit.Length>0)&&!Regex.IsMatch(unit,@"\A[0-9]{1,32}\z"))return(AdvertisementResult.Invalid,null);
            title=description=url="";
        }
        var row=await db.AdvertisementPlacements.SingleOrDefaultAsync(x=>x.Key==key,ct);
        if((row?.Version??0)!=request.Version)return(AdvertisementResult.Conflict,null);
        if(row is null){row=new AdvertisementPlacement{Key=key};db.AdvertisementPlacements.Add(row);}
        row.Mode=request.Mode;row.Enabled=request.Enabled;row.Title=title;row.Description=description;row.DestinationUrl=url;row.AdUnitId=unit;
        row.StartsAt=request.StartsAt?.ToUniversalTime();row.EndsAt=request.EndsAt?.ToUniversalTime();row.UpdatedAt=clock.GetUtcNow();row.Version++;
        try{await db.SaveChangesAsync(ct);return(AdvertisementResult.Success,Item(row));}
        catch(DbUpdateConcurrencyException){db.ChangeTracker.Clear();return(AdvertisementResult.Conflict,null);}
        catch(DbUpdateException ex) when(ex.InnerException is PostgresException{SqlState:PostgresErrorCodes.UniqueViolation})
        {db.ChangeTracker.Clear();return(AdvertisementResult.Conflict,null);}
    }
}
