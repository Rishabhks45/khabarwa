namespace Khabarwa.Domain.Entities;
public sealed class GrievanceEvent
{
    public Guid Id {get;set;} = Guid.NewGuid();
    public Guid GrievanceId {get;set;}
    public Guid ActorId {get;set;}
    public string Status {get;set;} = "";
    public string Note {get;set;} = "";
    public DateTimeOffset CreatedAt {get;set;}
}
