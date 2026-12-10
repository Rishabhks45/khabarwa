using Khabarwa.Application.Contracts.Analytics;
namespace Khabarwa.Application.Services;

public interface IAnalyticsService
{
    Task<AnalyticsReport> ReportAsync(int days,CancellationToken ct);
}
