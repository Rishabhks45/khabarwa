using System.ComponentModel.DataAnnotations;
namespace Khabarwa.Application.Contracts.Advertising;

public sealed record AdvertisementSettings(bool AdSenseConfigured,bool AdSenseEnabled,string? PublisherId);
public sealed record AdvertisementPlacementItem(string Key,string Label,string Mode,bool Enabled,string Title,string Description,
    string DestinationUrl,string AdUnitId,DateTimeOffset? StartsAt,DateTimeOffset? EndsAt,DateTimeOffset? UpdatedAt,int Version);
public sealed record SaveAdvertisementRequest([Required,RegularExpression("^(House|AdSense)$")]string Mode,bool Enabled,
    [StringLength(160)]string Title,[StringLength(300)]string Description,[StringLength(2048)]string DestinationUrl,
    [StringLength(32)]string AdUnitId,DateTimeOffset? StartsAt,DateTimeOffset? EndsAt,[Range(0,int.MaxValue)]int Version);
public sealed record PublicAdvertisement(string Key,string Mode,string Title,string Description,string DestinationUrl,string? AdClient,string? AdUnitId);
public enum AdvertisementResult { Success,Invalid,NotFound,Conflict }
