using Khabarwa.Application.Contracts.Settings;
namespace Khabarwa.Application.Services;
public interface IGrievanceService
{
    Task<bool> EnabledAsync(CancellationToken ct);
    Task<(GrievanceResult Result,GrievanceReceipt? Receipt)> SubmitAsync(SubmitGrievanceRequest request,CancellationToken ct);
    Task<PublicGrievanceStatus?> TrackAsync(string reference,CancellationToken ct);
    Task<GrievancePage> ListAsync(int page,string? status,CancellationToken ct);
    Task<IReadOnlyList<GrievanceEventItem>> HistoryAsync(Guid id,CancellationToken ct);
    Task<GrievanceResult> ResolveAsync(Guid id,Guid actor,ResolveGrievanceRequest request,CancellationToken ct);
    Task<GrievanceResult> CorrectAsync(Guid id,Guid actor,AddCorrectionRequest request,CancellationToken ct);
}
