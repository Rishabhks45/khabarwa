namespace Khabarwa.Domain.Entities;

public sealed class SocialPost
{
    public Guid Id {get;set;} = Guid.NewGuid();
    public Guid ArticleId {get;set;}
    public Guid AccountId {get;set;}
    public Guid CreatedBy {get;set;}
    public string Status {get;set;} = "";
    public string Caption {get;set;} = "";
    public string ArticleUrl {get;set;} = "";
    public string ImageUrl {get;set;} = "";
    public string ContainerId {get;set;} = "";
    public string ExternalPostId {get;set;} = "";
    public bool LinkInComment {get;set;} = true;
    public string CommentId {get;set;} = "";
    public string ErrorCode {get;set;} = "";
    public int Attempts {get;set;}
    public DateTimeOffset CreatedAt {get;set;}
    public DateTimeOffset UpdatedAt {get;set;}
    public DateTimeOffset? PublishedAt {get;set;}
}
