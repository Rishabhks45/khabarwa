namespace Khabarwa.Domain.Entities;

public sealed class AdvertisementPlacement
{
    public string Key {get;set;} = "";
    public string Mode {get;set;} = "House";
    public bool Enabled {get;set;}
    public string Title {get;set;} = "";
    public string Description {get;set;} = "";
    public string DestinationUrl {get;set;} = "";
    public string AdUnitId {get;set;} = "";
    public DateTimeOffset? StartsAt {get;set;}
    public DateTimeOffset? EndsAt {get;set;}
    public DateTimeOffset UpdatedAt {get;set;}
    public int Version {get;set;}
}
