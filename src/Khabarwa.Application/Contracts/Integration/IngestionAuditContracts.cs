namespace Khabarwa.Application.Contracts.Integration;
public sealed record IngestionLogItem(Guid Id, Guid ApiKeyId, string KeyName, int StatusCode, long DurationMs, DateTimeOffset CreatedAt);
public sealed record IngestionLogPage(IReadOnlyList<IngestionLogItem> Items, int Total, int Page, int PageSize);
public sealed record IntegrationOverview(int ActiveKeys, int IngestedArticles, int PendingApproval, int Published, int Accepted24Hours, int Rejected24Hours);
