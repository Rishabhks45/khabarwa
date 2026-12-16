using System.Net.Http.Headers;
using System.Text.Json.Serialization.Metadata;
using System.Net.Http.Json;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Contracts.Advertising;
using Khabarwa.Application.Contracts.Analytics;
using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Contracts.Dashboard;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.UI.Auth;

namespace Khabarwa.UI.Services;

public sealed class EditorialApiClient(HttpClient http, SessionAuthenticationStateProvider auth)
{
    public async Task<AuthUser?> GetMeAsync(CancellationToken ct = default)
    {
        var accessToken = await auth.GetAccessTokenAsync(ct);
        if (accessToken is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.AuthUser, ct);
    }
    public async Task<StaffPage> ListStaffAsync(string search, int page, CancellationToken ct = default)
    {
        using var request = await RequestAsync(HttpMethod.Get,
            $"api/v1/admin/users?search={Uri.EscapeDataString(search)}&page={page}&pageSize=20", ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.StaffPage, ct)
            ?? throw new InvalidOperationException("Missing staff page.");
    }

    public Task CreateStaffAsync(CreateStaffRequest value, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "api/v1/admin/users", value, ApiJsonContext.Default.CreateStaffRequest, ct);
    public Task UpdateStaffAsync(Guid id, UpdateStaffRequest value, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, $"api/v1/admin/users/{id}", value, ApiJsonContext.Default.UpdateStaffRequest, ct);
    public Task ResetStaffPasswordAsync(Guid id, ResetStaffPasswordRequest value, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, $"api/v1/admin/users/{id}/reset-password", value, ApiJsonContext.Default.ResetStaffPasswordRequest, ct);
    public Task ChangePasswordAsync(ChangePasswordRequest value, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, "api/v1/account/change-password", value, ApiJsonContext.Default.ChangePasswordRequest, ct);

    public async Task<List<RegionItem>> ListRegionsAsync(RegionLevel level, Guid? parentId = null, CancellationToken ct = default)
    {
        var path = $"api/v1/admin/masters/regions/{level}" + (parentId.HasValue ? $"?parentId={parentId}" : "");
        using var request = await RequestAsync(HttpMethod.Get, path, ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.ListRegionItem, ct) ?? [];
    }
    public async Task<List<CategoryItem>> ListCategoriesAsync(CancellationToken ct = default)
    {
        using var request = await RequestAsync(HttpMethod.Get, "api/v1/admin/masters/categories", ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.ListCategoryItem, ct) ?? [];
    }
    public Task SaveRegionAsync(RegionLevel level, Guid? id, RegionRequest value, CancellationToken ct = default) =>
        SendAsync(id.HasValue ? HttpMethod.Put : HttpMethod.Post,
            $"api/v1/admin/masters/regions/{level}" + (id.HasValue ? $"/{id}" : ""),
            value, ApiJsonContext.Default.RegionRequest, ct);
    public Task SaveCategoryAsync(Guid? id, CategoryRequest value, CancellationToken ct = default) =>
        SendAsync(id.HasValue ? HttpMethod.Put : HttpMethod.Post,
            "api/v1/admin/masters/categories" + (id.HasValue ? $"/{id}" : ""),
            value, ApiJsonContext.Default.CategoryRequest, ct);

    public async Task<EditorialOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        using var request = await RequestAsync(HttpMethod.Get, "api/v1/editorial/overview", ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.EditorialOverview, ct)
            ?? throw new InvalidOperationException("Missing dashboard response.");
    }

    public async Task<AuthUser> UpdateProfileAsync(UpdateProfileRequest value, CancellationToken ct = default)
    {
        using var request = await RequestAsync(HttpMethod.Put, "api/v1/account/profile", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.UpdateProfileRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.AuthUser, ct)
            ?? throw new InvalidOperationException("Missing profile response.");
    }

    public Task<ArticlePage> ListNewsAsync(string search, string status, int page, CancellationToken ct) =>
        ReadAsync($"api/v1/admin/news?search={Uri.EscapeDataString(search)}&status={Uri.EscapeDataString(status)}&page={page}&pageSize=20", ApiJsonContext.Default.ArticlePage, ct);
    public Task<ArticleDetail> GetNewsAsync(Guid id, CancellationToken ct) =>
        ReadAsync($"api/v1/admin/news/{id}", ApiJsonContext.Default.ArticleDetail, ct);
    public Task<List<RevisionItem>> GetRevisionsAsync(Guid id, CancellationToken ct) =>
        ReadAsync($"api/v1/admin/news/{id}/revisions", ApiJsonContext.Default.ListRevisionItem, ct);
    public async Task<ArticleDetail> SaveNewsAsync(Guid? id, SaveArticleRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(id.HasValue ? HttpMethod.Put : HttpMethod.Post,
            "api/v1/admin/news" + (id.HasValue ? $"/{id}" : ""), ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.SaveArticleRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.ArticleDetail, ct)
            ?? throw new InvalidOperationException("Missing saved article.");
    }
    private async Task<T> ReadAsync<T>(string path, JsonTypeInfo<T> json, CancellationToken ct) where T : class
    {
        using var request = await RequestAsync(HttpMethod.Get, path, ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(json, ct) ?? throw new InvalidOperationException("Missing response.");
    }

    public Task<MediaPage> ListMediaAsync(string search, int page, CancellationToken ct, bool unusedOnly=false) =>
        ReadAsync($"api/v1/editorial/media?search={Uri.EscapeDataString(search)}&page={page}&pageSize=20&unusedOnly={unusedOnly.ToString().ToLowerInvariant()}", ApiJsonContext.Default.MediaPage, ct);

    public async Task<MediaItem> CropMediaAsync(Guid id,MediaCropRequest crop,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Post,$"api/v1/editorial/media/{id}/crop",ct);
        request.Content=JsonContent.Create(crop,ApiJsonContext.Default.MediaCropRequest);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.MediaItem,ct) ?? throw new InvalidOperationException("Missing cropped media.");
    }
    public async Task DeleteMediaAsync(Guid id,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Delete,$"api/v1/editorial/media/{id}",ct);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
    }
    public Task<string> GetMediaThumbnailAsync(Guid id,CancellationToken ct)=>ReadMediaImageAsync(id,"thumbnail",ct);
    public Task<string> GetMediaPreviewAsync(Guid id,CancellationToken ct)=>ReadMediaImageAsync(id,"content",ct);
    private async Task<string> ReadMediaImageAsync(Guid id,string variant,CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Get, $"api/v1/editorial/media/{id}/{variant}", ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentType?.MediaType != "image/webp") throw new InvalidOperationException("Invalid media response.");
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        return "data:image/webp;base64," + Convert.ToBase64String(bytes);
    }

    public async Task<MediaItem> UploadMediaAsync(Stream stream, string filename, string altText, string credit, string rightsNote, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/editorial/media", ct);
        using var form = new MultipartFormDataContent();
        form.Add(new StreamContent(stream), "file", filename);
        form.Add(new StringContent(altText), "altText");
        form.Add(new StringContent(credit), "credit");
        form.Add(new StringContent(rightsNote), "rightsNote");
        request.Content = form;
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.MediaItem, ct) ?? throw new InvalidOperationException("Missing uploaded media.");
    }

    public Task<List<NewsHistoryItem>> GetNewsHistoryAsync(Guid id, CancellationToken ct) =>
        ReadAsync($"api/v1/admin/news/{id}/history", ApiJsonContext.Default.ListNewsHistoryItem, ct);
    public Task<List<DuplicateCandidate>> GetDuplicatesAsync(Guid id, CancellationToken ct) =>
        ReadAsync($"api/v1/admin/news/{id}/duplicates", ApiJsonContext.Default.ListDuplicateCandidate, ct);

    public async Task<NewsTransitionResponse> TransitionNewsAsync(Guid id, NewsAction action, NewsTransitionRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, $"api/v1/admin/news/{id}/{action.ToString().ToLowerInvariant()}", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.NewsTransitionRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.NewsTransitionResponse, ct)
            ?? throw new InvalidOperationException("Missing transition response.");
    }

    public Task<List<IntegrationKeyItem>> ListIntegrationKeysAsync(CancellationToken ct) =>
        ReadAsync("api/v1/admin/integration/keys", ApiJsonContext.Default.ListIntegrationKeyItem, ct);
    public Task<IntegrationOverview> GetIntegrationOverviewAsync(CancellationToken ct) =>
        ReadAsync("api/v1/admin/integration/overview", ApiJsonContext.Default.IntegrationOverview, ct);
    public Task<IngestionLogPage> ListIngestionLogsAsync(int page, int? status, CancellationToken ct) =>
        ReadAsync($"api/v1/admin/integration/logs?page={page}" + (status.HasValue ? $"&status={status}" : ""), ApiJsonContext.Default.IngestionLogPage, ct);
    public async Task<CreatedIntegrationKey> CreateIntegrationKeyAsync(CreateIntegrationKeyRequest value, CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Post,"api/v1/admin/integration/keys",ct);
        request.Content=JsonContent.Create(value,ApiJsonContext.Default.CreateIntegrationKeyRequest);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.CreatedIntegrationKey,ct) ?? throw new InvalidOperationException("Missing key response.");
    }
    public async Task RevokeIntegrationKeyAsync(Guid id,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Post,$"api/v1/admin/integration/keys/{id}/revoke",ct);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
    }

    public Task<List<McpAccessKeyItem>> ListMcpKeysAsync(CancellationToken ct) =>
        ReadAsync("api/v1/admin/integration/mcp-keys", ApiJsonContext.Default.ListMcpAccessKeyItem, ct);
    public async Task<CreatedMcpKey> CreateMcpKeyAsync(CreateMcpKeyRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/admin/integration/mcp-keys", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.CreateMcpKeyRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.CreatedMcpKey, ct) ?? throw new InvalidOperationException("Missing MCP key response.");
    }
    public async Task<McpAccessKeyItem> UpdateMcpKeyAccessAsync(Guid id, UpdateMcpKeyAccessRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Put, $"api/v1/admin/integration/mcp-keys/{id}/access", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.UpdateMcpKeyAccessRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.McpAccessKeyItem, ct) ?? throw new InvalidOperationException("Missing updated MCP key.");
    }
    public async Task RevokeMcpKeyAsync(Guid id, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, $"api/v1/admin/integration/mcp-keys/{id}/revoke", ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    public Task<List<SocialAccountItem>> ListSocialAccountsAsync(CancellationToken ct) =>
        ReadAsync("api/v1/admin/social/accounts",ApiJsonContext.Default.ListSocialAccountItem,ct);
    public Task<SocialPostPage> ListSocialPostsAsync(int page,CancellationToken ct) =>
        ListSocialPostsAsync(page,null,null,null,null,ct);
    public Task<SocialPostPage> ListSocialPostsAsync(int page,string? search,string? status,Guid? accountId,string? sort,CancellationToken ct)
    {
        var qs=$"api/v1/admin/social/posts?page={page}";
        if(!string.IsNullOrWhiteSpace(search))qs+="&search="+Uri.EscapeDataString(search.Trim());
        if(!string.IsNullOrWhiteSpace(status))qs+="&status="+Uri.EscapeDataString(status.Trim());
        if(accountId is Guid acc && acc!=Guid.Empty)qs+=$"&accountId={acc:D}";
        if(!string.IsNullOrWhiteSpace(sort))qs+="&sort="+Uri.EscapeDataString(sort.Trim());
        return ReadAsync(qs,ApiJsonContext.Default.SocialPostPage,ct);
    }
    public async Task<SocialAccountItem> AddSocialAccountAsync(SocialAccountRequest value,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Post,"api/v1/admin/social/accounts",ct);
        request.Content=JsonContent.Create(value,ApiJsonContext.Default.SocialAccountRequest);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.SocialAccountItem,ct) ?? throw new InvalidOperationException("Missing social account.");
    }
    public Task RotateSocialTokenAsync(Guid id,SocialTokenRequest value,CancellationToken ct) =>
        SendAsync(HttpMethod.Put,$"api/v1/admin/social/accounts/{id}/token",value,ApiJsonContext.Default.SocialTokenRequest,ct);
    public async Task DisableSocialAccountAsync(Guid id,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Post,$"api/v1/admin/social/accounts/{id}/disable",ct);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
    }
    public async Task<SocialPostItem> CreateSocialPostAsync(SocialPostRequest value,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Post,"api/v1/admin/social/posts",ct);
        request.Content=JsonContent.Create(value,ApiJsonContext.Default.SocialPostRequest);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.SocialPostItem,ct) ?? throw new InvalidOperationException("Missing social post.");
    }
    public async Task<SocialPostItem> DeliverSocialPostAsync(Guid id,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Post,$"api/v1/admin/social/posts/{id}/deliver",ct);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.SocialPostItem,ct) ?? throw new InvalidOperationException("Missing delivery outcome.");
    }

    public async Task<BulkNewsWorkflowResult> BulkApproveNewsAsync(BulkNewsWorkflowRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/admin/news/bulk/approve", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.BulkNewsWorkflowRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.BulkNewsWorkflowResult, ct) ?? throw new InvalidOperationException("Missing bulk approve result.");
    }

    public async Task<BulkNewsWorkflowResult> BulkPublishNewsAsync(BulkNewsWorkflowRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/admin/news/bulk/publish", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.BulkNewsWorkflowRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.BulkNewsWorkflowResult, ct) ?? throw new InvalidOperationException("Missing bulk publish result.");
    }

    public async Task<BulkSocialResult> PrepareAllSocialPostsAsync(BulkPrepareSocialRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/admin/social/posts/prepare-all", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.BulkPrepareSocialRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.BulkSocialResult, ct) ?? throw new InvalidOperationException("Missing bulk prepare result.");
    }

    public async Task<BulkSocialResult> DeliverAllSocialPostsAsync(BulkDeliverSocialRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/admin/social/posts/deliver-all", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.BulkDeliverSocialRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.BulkSocialResult, ct) ?? throw new InvalidOperationException("Missing bulk deliver result.");
    }
    public async Task<QueueSocialResult> EnqueueSocialPostsAsync(BulkDeliverSocialRequest value, CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/admin/social/posts/queue", ct);
        request.Content = JsonContent.Create(value, ApiJsonContext.Default.BulkDeliverSocialRequest);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.QueueSocialResult, ct) ?? throw new InvalidOperationException("Missing queue result.");
    }
    public async Task<QueueSocialResult> StopSocialQueueAsync(CancellationToken ct)
    {
        using var request = await RequestAsync(HttpMethod.Post, "api/v1/admin/social/posts/queue/stop", ct);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.QueueSocialResult, ct) ?? throw new InvalidOperationException("Missing stop queue result.");
    }

    public Task<List<AdvertisementPlacementItem>> ListAdvertisementsAsync(CancellationToken ct) =>
        ReadAsync("api/v1/admin/advertisements/placements",ApiJsonContext.Default.ListAdvertisementPlacementItem,ct);
    public Task<AdvertisementSettings> GetAdvertisementSettingsAsync(CancellationToken ct) =>
        ReadAsync("api/v1/admin/advertisements/settings",ApiJsonContext.Default.AdvertisementSettings,ct);
    public async Task<AdvertisementPlacementItem> SaveAdvertisementAsync(string key,SaveAdvertisementRequest value,CancellationToken ct)
    {
        using var request=await RequestAsync(HttpMethod.Put,$"api/v1/admin/advertisements/placements/{Uri.EscapeDataString(key)}",ct);
        request.Content=JsonContent.Create(value,ApiJsonContext.Default.SaveAdvertisementRequest);
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.AdvertisementPlacementItem,ct) ?? throw new InvalidOperationException("Missing placement response.");
    }

    public Task<AnalyticsReport> GetAnalyticsAsync(int days,CancellationToken ct) =>
        ReadAsync($"api/v1/admin/analytics?days={days}",ApiJsonContext.Default.AnalyticsReport,ct);

    public Task<SiteProfile> GetSiteProfileAsync(CancellationToken ct)=>ReadAsync("api/v1/admin/settings/profile",ApiJsonContext.Default.SiteProfile,ct);
    public Task<List<PolicyItem>> ListSitePoliciesAsync(CancellationToken ct)=>ReadAsync("api/v1/admin/settings/policies",ApiJsonContext.Default.ListPolicyItem,ct);
    public Task SaveSiteProfileAsync(SiteProfile value,CancellationToken ct)=>SendAsync(HttpMethod.Put,"api/v1/admin/settings/profile",value,ApiJsonContext.Default.SiteProfile,ct);
    public Task SaveSitePolicyAsync(string key,SavePolicyRequest value,CancellationToken ct)=>SendAsync(HttpMethod.Put,"api/v1/admin/settings/policies/"+Uri.EscapeDataString(key),value,ApiJsonContext.Default.SavePolicyRequest,ct);

    public Task<TranslationEditor> GetTranslationAsync(Guid id,CancellationToken ct)=>ReadAsync($"api/v1/admin/news/{id}/translation",ApiJsonContext.Default.TranslationEditor,ct);
    public Task SaveTranslationAsync(Guid id,SaveTranslationRequest value,CancellationToken ct)=>SendAsync(HttpMethod.Put,$"api/v1/admin/news/{id}/translation",value,ApiJsonContext.Default.SaveTranslationRequest,ct);

    public Task<GrievancePage> ListGrievancesAsync(int page,string status,CancellationToken ct)=>
        ReadAsync($"api/v1/admin/grievances?page={page}"+(string.IsNullOrEmpty(status)?"":"&status="+Uri.EscapeDataString(status)),ApiJsonContext.Default.GrievancePage,ct);
    public Task<List<GrievanceEventItem>> GetGrievanceHistoryAsync(Guid id,CancellationToken ct)=>
        ReadAsync($"api/v1/admin/grievances/{id}/history",ApiJsonContext.Default.ListGrievanceEventItem,ct);
    public Task ResolveGrievanceAsync(Guid id,ResolveGrievanceRequest value,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,$"api/v1/admin/grievances/{id}/resolve",value,ApiJsonContext.Default.ResolveGrievanceRequest,ct);
    public Task AddCorrectionAsync(Guid id,AddCorrectionRequest value,CancellationToken ct)=>
        SendAsync(HttpMethod.Post,$"api/v1/admin/grievances/articles/{id}/corrections",value,ApiJsonContext.Default.AddCorrectionRequest,ct);

    private async Task<HttpRequestMessage> RequestAsync(HttpMethod method, string path, CancellationToken ct)
    {
        var token = await auth.GetAccessTokenAsync(ct) ?? throw new InvalidOperationException("Sign in is required.");
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
    private async Task SendAsync<T>(HttpMethod method, string path, T value, JsonTypeInfo<T> json, CancellationToken ct)
    {
        using var request = await RequestAsync(method, path, ct);
        request.Content = JsonContent.Create(value, json);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }
}
