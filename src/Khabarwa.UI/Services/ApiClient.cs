using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Khabarwa.Application.Contracts;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Domain.Enums;
using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Contracts.Advertising;
using Khabarwa.Application.Contracts.Analytics;
using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Contracts.Dashboard;
using Khabarwa.Application.Contracts.Masters;

namespace Khabarwa.UI.Services;

public sealed class ApiClient(HttpClient httpClient)
{
    public async Task<bool> GrievancesEnabledAsync(CancellationToken ct)=>
        (await httpClient.GetFromJsonAsync("api/v1/grievances/availability",ApiJsonContext.Default.GrievanceAvailability,ct))?.Enabled==true;
    public async Task<GrievanceReceipt> SubmitGrievanceAsync(SubmitGrievanceRequest value,CancellationToken ct)
    {
        using var response=await httpClient.PostAsJsonAsync("api/v1/grievances",value,ApiJsonContext.Default.SubmitGrievanceRequest,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.GrievanceReceipt,ct)??throw new InvalidOperationException("Missing receipt.");
    }
    public async Task<PublicGrievanceStatus?> TrackGrievanceAsync(string reference,CancellationToken ct)
    {
        using var response=await httpClient.PostAsJsonAsync("api/v1/grievances/track",new TrackGrievanceRequest(reference),ApiJsonContext.Default.TrackGrievanceRequest,ct);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.PublicGrievanceStatus,ct);
    }
    public async Task<List<PublicAdvertisement>> GetActiveAdvertisementsAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync("api/v1/advertisements/active",ApiJsonContext.Default.ListPublicAdvertisement,ct) ?? [];
    public Task<PublicSiteSettings?> GetSiteSettingsAsync(CancellationToken ct)=>
        httpClient.GetFromJsonAsync("api/v1/site/settings",ApiJsonContext.Default.PublicSiteSettings,ct);
    public async Task<PolicyItem?> GetSitePolicyAsync(string key,CancellationToken ct)
    {
        using var response=await httpClient.GetAsync("api/v1/site/policies/"+Uri.EscapeDataString(key),ct);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.PolicyItem,ct);
    }
    public Task<PublicHome?> GetHomeAsync(CancellationToken ct) =>
        httpClient.GetFromJsonAsync("api/v1/homepage", ApiJsonContext.Default.PublicHome, ct);
    public async Task<PublicArticle?> GetPublicArticleAsync(string slug,CancellationToken ct)
    {
        using var response=await httpClient.GetAsync("api/v1/news/"+Uri.EscapeDataString(slug),ct);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.PublicArticle,ct);
    }
    public Task<PublicNewsPage?> GetNewsFeedAsync(string path, int page, CancellationToken ct, int pageSize = 20) =>
        httpClient.GetFromJsonAsync(path + (path.Contains('?') ? "&" : "?") + $"page={page}&pageSize={Math.Clamp(pageSize, 1, 50)}", ApiJsonContext.Default.PublicNewsPage, ct);
    public async Task RecordViewAsync(string slug,CancellationToken ct)
    {
        using var response=await httpClient.PostAsync("api/v1/news/"+Uri.EscapeDataString(slug)+"/view",null,ct);
    }
    public string PublicThumbnailUrl(Guid id)=>new Uri(httpClient.BaseAddress!,$"api/v1/media/{id}/thumbnail").AbsoluteUri;
    public string PublicImageUrl(Guid id)=>new Uri(httpClient.BaseAddress!,$"api/v1/media/{id}/content").AbsoluteUri;

    public async Task<bool> IsApiLiveAsync(CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync("health/live", cancellationToken);
        return response.StatusCode == HttpStatusCode.OK
            && (await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.HealthResponse, cancellationToken))?.Status == "live";
    }
    public async Task<List<CategoryItem>> GetPublicCategoriesAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync("api/v1/masters/categories", ApiJsonContext.Default.ListCategoryItem, ct) ?? [];
    public async Task<List<RegionItem>> GetPublicStatesAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync("api/v1/masters/regions/State",ApiJsonContext.Default.ListRegionItem,ct) ?? [];
    public async Task<List<RegionItem>> GetPublicChildrenAsync(RegionLevel level,Guid parent,CancellationToken ct) =>
        await httpClient.GetFromJsonAsync($"api/v1/masters/regions/{level}?parentId={parent}",ApiJsonContext.Default.ListRegionItem,ct) ?? [];
    public async Task<List<RegionItem>> GetPublicDistrictsAsync(CancellationToken ct) =>
        await httpClient.GetFromJsonAsync("api/v1/masters/regions/District", ApiJsonContext.Default.ListRegionItem, ct) ?? [];

    public async Task RequestPasswordResetAsync(string email, CancellationToken ct = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/v1/auth/forgot-password", new ForgotPasswordRequest(email), ApiJsonContext.Default.ForgotPasswordRequest, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> CompletePasswordResetAsync(string token, string password, CancellationToken ct = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/v1/auth/reset-password", new CompletePasswordResetRequest(token, password), ApiJsonContext.Default.CompletePasswordResetRequest, ct);
        if (response.StatusCode == HttpStatusCode.BadRequest) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }
}

internal sealed record GrievanceAvailability(bool Enabled);
[JsonSerializable(typeof(GrievanceAvailability))]
[JsonSerializable(typeof(SubmitGrievanceRequest))]
[JsonSerializable(typeof(GrievanceReceipt))]
[JsonSerializable(typeof(TrackGrievanceRequest))]
[JsonSerializable(typeof(PublicGrievanceStatus))]
[JsonSerializable(typeof(GrievancePage))]
[JsonSerializable(typeof(List<GrievanceEventItem>))]
[JsonSerializable(typeof(ResolveGrievanceRequest))]
[JsonSerializable(typeof(AddCorrectionRequest))]
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(HealthResponse))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(AuthResponse))]
[JsonSerializable(typeof(AuthUser))]
[JsonSerializable(typeof(StaffPage))]
[JsonSerializable(typeof(StaffUserDto))]
[JsonSerializable(typeof(CreateStaffRequest))]
[JsonSerializable(typeof(UpdateStaffRequest))]
[JsonSerializable(typeof(ResetStaffPasswordRequest))]
[JsonSerializable(typeof(ChangePasswordRequest))]
[JsonSerializable(typeof(ForgotPasswordRequest))]
[JsonSerializable(typeof(CompletePasswordResetRequest))]
[JsonSerializable(typeof(List<RegionItem>))]
[JsonSerializable(typeof(List<CategoryItem>))]
[JsonSerializable(typeof(RegionRequest))]
[JsonSerializable(typeof(CategoryRequest))]
[JsonSerializable(typeof(EditorialOverview))]
[JsonSerializable(typeof(UpdateProfileRequest))]
[JsonSerializable(typeof(ArticlePage))]
[JsonSerializable(typeof(ArticleDetail))]
[JsonSerializable(typeof(SaveArticleRequest))]
[JsonSerializable(typeof(List<RevisionItem>))]
[JsonSerializable(typeof(MediaPage))]
[JsonSerializable(typeof(MediaItem))]
[JsonSerializable(typeof(List<NewsHistoryItem>))]
[JsonSerializable(typeof(List<DuplicateCandidate>))]
[JsonSerializable(typeof(NewsTransitionRequest))]
[JsonSerializable(typeof(NewsTransitionResponse))]
[JsonSerializable(typeof(BulkNewsWorkflowRequest))]
[JsonSerializable(typeof(BulkNewsWorkflowResult))]
[JsonSerializable(typeof(BulkNewsWorkflowItemResult))]
[JsonSerializable(typeof(List<IntegrationKeyItem>))]
[JsonSerializable(typeof(CreateIntegrationKeyRequest))]
[JsonSerializable(typeof(CreatedIntegrationKey))]
[JsonSerializable(typeof(List<McpAccessKeyItem>))]
[JsonSerializable(typeof(McpAccessKeyItem))]
[JsonSerializable(typeof(CreateMcpKeyRequest))]
[JsonSerializable(typeof(CreatedMcpKey))]
[JsonSerializable(typeof(UpdateMcpKeyAccessRequest))]
[JsonSerializable(typeof(McpKeyAccessMode))]
[JsonSerializable(typeof(McpKeyPermissions))]
[JsonSerializable(typeof(IngestionLogPage))]
[JsonSerializable(typeof(IntegrationOverview))]
[JsonSerializable(typeof(PublicHome))]
[JsonSerializable(typeof(PublicArticle))]
[JsonSerializable(typeof(PublicNewsPage))]
[JsonSerializable(typeof(MediaCropRequest))]
[JsonSerializable(typeof(List<SocialAccountItem>))]
[JsonSerializable(typeof(SocialAccountItem))]
[JsonSerializable(typeof(SocialAccountRequest))]
[JsonSerializable(typeof(SocialTokenRequest))]
[JsonSerializable(typeof(SocialPostRequest))]
[JsonSerializable(typeof(SocialPostItem))]
[JsonSerializable(typeof(SocialPostPage))]
[JsonSerializable(typeof(BulkPrepareSocialRequest))]
[JsonSerializable(typeof(BulkDeliverSocialRequest))]
[JsonSerializable(typeof(BulkSocialResult))]
[JsonSerializable(typeof(BulkSocialItemResult))]
[JsonSerializable(typeof(QueueSocialResult))]
[JsonSerializable(typeof(List<PublicAdvertisement>))]
[JsonSerializable(typeof(List<AdvertisementPlacementItem>))]
[JsonSerializable(typeof(AdvertisementPlacementItem))]
[JsonSerializable(typeof(AdvertisementSettings))]
[JsonSerializable(typeof(SaveAdvertisementRequest))]
[JsonSerializable(typeof(AnalyticsReport))]
[JsonSerializable(typeof(SiteProfile))]
[JsonSerializable(typeof(PublicSiteSettings))]
[JsonSerializable(typeof(PolicyItem))]
[JsonSerializable(typeof(List<PolicyItem>))]
[JsonSerializable(typeof(SavePolicyRequest))]
[JsonSerializable(typeof(TranslationEditor))]
[JsonSerializable(typeof(SaveTranslationRequest))]
internal sealed partial class ApiJsonContext : JsonSerializerContext;
