namespace Khabarwa.Domain.Entities;

public sealed class SocialAccount
{
    public Guid Id {get;set;} = Guid.NewGuid();
    public string Platform {get;set;} = "";
    public string ExternalId {get;set;} = "";
    public string Name {get;set;} = "";
    public string EncryptedToken {get;set;} = "";
    public bool IsActive {get;set;}
    public DateTimeOffset CreatedAt {get;set;}
}
