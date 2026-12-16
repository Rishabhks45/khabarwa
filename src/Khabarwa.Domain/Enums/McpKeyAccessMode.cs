namespace Khabarwa.Domain.Enums;

public enum McpKeyAccessMode
{
    Draft = 0,
    Publish = 1
}

[Flags]
public enum McpKeyPermissions
{
    None = 0,
    ReadLookups = 1 << 0,
    ManageMedia = 1 << 1,
    DraftArticles = 1 << 2,
    ManageEnglishDrafts = 1 << 3,
    DraftSocialPosts = 1 << 4,
    ReviewAndPublishNews = 1 << 5,
    BulkNewsWorkflow = 1 << 6,
    PublishSocialPosts = 1 << 7,

    DraftDefault = ReadLookups | ManageMedia | DraftArticles | ManageEnglishDrafts | DraftSocialPosts,
    PublishDefault = DraftDefault | ReviewAndPublishNews | BulkNewsWorkflow | PublishSocialPosts,
    PublishOnlyMask = ReviewAndPublishNews | BulkNewsWorkflow | PublishSocialPosts
}
