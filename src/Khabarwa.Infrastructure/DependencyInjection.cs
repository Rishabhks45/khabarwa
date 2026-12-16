using Khabarwa.Application.Interfaces;
using Khabarwa.Application.Mcp;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Auth;
using Microsoft.AspNetCore.Identity;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Khabarwa.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddDbContext<AppDbContext>((provider, options) =>
        {
            var connectionString = provider.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection");
            if (!string.IsNullOrWhiteSpace(connectionString))
                options.UseNpgsql(connectionString);
        });
        services.AddScoped<IDatabaseReadiness, DatabaseReadiness>();
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<TokenService>();
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserManagementService, UserManagementService>();
        services.AddScoped<IPasswordRecoveryService, PasswordRecoveryService>();
        services.AddScoped<IRecoveryEmailSender, SmtpRecoveryEmailSender>();
        services.AddScoped<IMasterDataService, MasterDataService>();
        services.AddScoped<IEditorialOverviewService, EditorialOverviewService>();
        services.AddScoped<INewsArticleService, NewsArticleService>();
        services.AddScoped<IMediaService, MediaService>();
        services.AddScoped<INewsWorkflowService, NewsWorkflowService>();
        services.AddScoped<IIntegrationKeyService, IntegrationKeyService>();
        services.AddScoped<IMcpKeyService, McpKeyService>();
        services.AddSingleton<McpOAuthStateStore>();
        services.AddScoped<IMcpOAuthService, McpOAuthService>();
        services.AddScoped<INewsIntegrationService, NewsIntegrationService>();
        services.AddScoped<IMcpGateway, InProcessMcpGateway>();
        services.AddScoped<McpToolService>();
        services.AddScoped<McpJsonRpcProcessor>();
        services.AddScoped<NewsArticleService>();
        services.AddScoped<IIngestionAuditService, IngestionAuditService>();
        services.AddSingleton<MediaVariantCache>();
        services.AddScoped<IPublicNewsService, PublicNewsService>();
        services.AddSingleton<SocialTokenProtector>();
        services.AddSingleton<SocialDeliveryQueueSignal>();
        services.AddHostedService<SocialDeliveryQueueWorker>();
        services.AddHttpClient<MetaPublishingClient>(client=>{client.BaseAddress=new Uri("https://graph.facebook.com/");client.Timeout=TimeSpan.FromSeconds(25);})
            .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler{AllowAutoRedirect=false});
        services.AddScoped<ISocialPublishingService,SocialPublishingService>();
        services.AddScoped<IAdvertisementService,AdvertisementService>();
        services.AddScoped<IAnalyticsService,AnalyticsService>();
        services.AddScoped<ISiteSettingsService,SiteSettingsService>();
        services.AddScoped<IGrievanceService,GrievanceService>();
        services.AddScoped<IArticleTranslationService,ArticleTranslationService>();
        return services;
    }
}
