namespace Khabarwa.Domain.Entities;
public sealed class Grievance
{
    public Guid Id {get;set;} = Guid.NewGuid();
    public Guid? ArticleId {get;set;}
    public string ReferenceHash {get;set;} = "";
    public string Email {get;set;} = "";
    public string Kind {get;set;} = "";
    public string Message {get;set;} = "";
    public string Status {get;set;} = "";
    public string Resolution {get;set;} = "";
    public DateTimeOffset CreatedAt {get;set;}
    public DateTimeOffset UpdatedAt {get;set;}
    public int Version {get;set;}
}
