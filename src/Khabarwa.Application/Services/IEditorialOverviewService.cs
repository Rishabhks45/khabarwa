using Khabarwa.Application.Contracts.Dashboard;

namespace Khabarwa.Application.Services;

public interface IEditorialOverviewService
{
    Task<EditorialOverview> GetAsync(bool includeStaff, CancellationToken ct);
}
