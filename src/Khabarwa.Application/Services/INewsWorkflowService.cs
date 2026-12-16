using Khabarwa.Application.Contracts.News;

namespace Khabarwa.Application.Services;

public interface INewsWorkflowService
{
    Task<(WorkflowResult Result, NewsTransitionResponse? Article)> TransitionAsync(Guid id, Guid actorId, NewsAction action, NewsTransitionRequest request, CancellationToken ct);
    Task<BulkNewsWorkflowResult> BulkTransitionAsync(Guid actorId, NewsAction action, BulkNewsWorkflowRequest request, CancellationToken ct);
    Task<IReadOnlyList<NewsHistoryItem>?> HistoryAsync(Guid id, Guid actorId, CancellationToken ct);
    Task<IReadOnlyList<DuplicateCandidate>?> FindDuplicatesAsync(Guid id, Guid actorId, CancellationToken ct);
}
