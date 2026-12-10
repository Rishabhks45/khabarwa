using Khabarwa.Application.Contracts.News;
namespace Khabarwa.Application.Services;
public interface IArticleTranslationService
{
    Task<TranslationEditor?> GetAsync(Guid id,CancellationToken ct);
    Task<TranslationResult> SaveAsync(Guid id,SaveTranslationRequest request,CancellationToken ct);
}
