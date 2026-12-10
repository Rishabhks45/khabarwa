namespace Khabarwa.Domain.Entities;
public sealed class ArticleCorrection
{
    public Guid Id {get;set;} = Guid.NewGuid();
    public Guid ArticleId {get;set;}
    public Guid ActorId {get;set;}
    public string Notice {get;set;} = "";
    public DateTimeOffset CreatedAt {get;set;}
}
