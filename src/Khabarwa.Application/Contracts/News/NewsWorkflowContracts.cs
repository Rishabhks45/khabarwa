using System.ComponentModel.DataAnnotations;

namespace Khabarwa.Application.Contracts.News;

public enum NewsAction { Submit, Review, Approve, Reject, Publish, Archive }
public enum WorkflowResult { Success, NotFound, Forbidden, Conflict, InvalidState, Invalid }
public sealed record NewsTransitionRequest([Range(1, int.MaxValue)] int Version, [StringLength(2000)] string? Note = null);
public sealed record NewsTransitionResponse(Guid ArticleId, string Status, int Version, DateTimeOffset UpdatedAt, DateTimeOffset? PublishedAt);
public sealed record NewsHistoryItem(string FromStatus, string ToStatus, Guid ActorId, string ActorName, int Version, string Note, DateTimeOffset CreatedAt);
public sealed record DuplicateCandidate(Guid Id, string Title, string Status, double HeadlineSimilarity, bool SharedSource);
public sealed record BulkNewsWorkflowRequest(List<Guid>? Ids = null, string? Status = null, [StringLength(2000)] string? Note = null, [Range(1, 50)] int Limit = 50);
public sealed record BulkNewsWorkflowItemResult(Guid ArticleId, string Status, bool Succeeded, string? Error = null);
public sealed record BulkNewsWorkflowResult(int Requested, int Succeeded, int Failed, IReadOnlyList<BulkNewsWorkflowItemResult> Items);
