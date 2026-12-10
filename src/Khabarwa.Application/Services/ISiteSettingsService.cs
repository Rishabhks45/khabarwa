using Khabarwa.Application.Contracts.Settings;
namespace Khabarwa.Application.Services;
public interface ISiteSettingsService
{
    Task<SiteProfile> ProfileAsync(CancellationToken ct);
    Task<PublicSiteSettings> PublicAsync(CancellationToken ct);
    Task<(SettingsResult Result,SiteProfile? Profile)> SaveProfileAsync(SiteProfile request,CancellationToken ct);
    Task<IReadOnlyList<PolicyItem>> PoliciesAsync(CancellationToken ct);
    Task<PolicyItem?> PublicPolicyAsync(string key,CancellationToken ct);
    Task<(SettingsResult Result,PolicyItem? Policy)> SavePolicyAsync(string key,SavePolicyRequest request,CancellationToken ct);
}
