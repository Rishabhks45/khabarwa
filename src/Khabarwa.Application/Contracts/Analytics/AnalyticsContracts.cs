namespace Khabarwa.Application.Contracts.Analytics;

public sealed record DailyViews(DateOnly Day,long Views);
public sealed record GroupViews(Guid? Id,string Name,long Views,int ViewedArticles);
public sealed record TopArticle(Guid Id,string Title,string Slug,string Status,long Views);
public sealed record AnalyticsReport(DateOnly From,DateOnly Through,long Views,int ViewedArticles,
    int PublishedArticles,int AiSubmissions,int IngestionSuccesses,int IngestionFailures,int SocialPublications,
    IReadOnlyList<DailyViews> Daily,IReadOnlyList<GroupViews> Categories,IReadOnlyList<GroupViews> Districts,
    IReadOnlyList<TopArticle> TopArticles,bool AdSenseConfigured,bool AdSenseEnabled,decimal? AdSenseRevenue);
