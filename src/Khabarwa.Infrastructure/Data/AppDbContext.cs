using Khabarwa.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<State> States => Set<State>();
    public DbSet<Division> Divisions => Set<Division>();
    public DbSet<District> Districts => Set<District>();
    public DbSet<Subdivision> Subdivisions => Set<Subdivision>();
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<Locality> Localities => Set<Locality>();
    public DbSet<NewsCategory> NewsCategories => Set<NewsCategory>();

    public DbSet<NewsArticle> NewsArticles => Set<NewsArticle>();
    public DbSet<NewsArticleSource> NewsArticleSources => Set<NewsArticleSource>();
    public DbSet<NewsRevision> NewsRevisions => Set<NewsRevision>();

    public DbSet<NewsArticleDistrict> NewsArticleDistricts => Set<NewsArticleDistrict>();

    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();

    public DbSet<NewsApprovalHistory> NewsApprovalHistory => Set<NewsApprovalHistory>();

    public DbSet<IntegrationApiKey> IntegrationApiKeys => Set<IntegrationApiKey>();
    public DbSet<McpAccessKey> McpAccessKeys => Set<McpAccessKey>();
    public DbSet<IngestionReceipt> IngestionReceipts => Set<IngestionReceipt>();

    public DbSet<IngestionLog> IngestionLogs => Set<IngestionLog>();

    public DbSet<NewsDailyView> NewsDailyViews => Set<NewsDailyView>();

    public DbSet<SocialAccount> SocialAccounts => Set<SocialAccount>();
    public DbSet<SocialPost> SocialPosts => Set<SocialPost>();

    public DbSet<AdvertisementPlacement> AdvertisementPlacements => Set<AdvertisementPlacement>();

    public DbSet<SiteSettings> SiteSettings => Set<SiteSettings>();
    public DbSet<SitePolicy> SitePolicies => Set<SitePolicy>();

    public DbSet<Grievance> Grievances => Set<Grievance>();
    public DbSet<GrievanceEvent> GrievanceEvents => Set<GrievanceEvent>();
    public DbSet<ArticleCorrection> ArticleCorrections => Set<ArticleCorrection>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>(entity =>
        {
            entity.HasIndex(x => x.NormalizedEmail).IsUnique();
            entity.Property(x => x.Email).HasMaxLength(254).IsRequired();
            entity.Property(x => x.NormalizedEmail).HasMaxLength(254).IsRequired();
            entity.Property(x => x.DisplayName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.PasswordHash).IsRequired();
            entity.Property(x => x.Role).HasConversion<string>().HasMaxLength(32);
        });
        model.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => x.FamilyId);
            entity.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.RevokedAt).IsConcurrencyToken();
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<State>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.NameHindi).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => x.Slug).IsUnique();
        });
        model.Entity<Division>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.NameHindi).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => new { x.StateId, x.Slug }).IsUnique();
            entity.HasOne<State>().WithMany().HasForeignKey(x => x.StateId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<District>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.NameHindi).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => new { x.DivisionId, x.Slug }).IsUnique();
            entity.HasOne<Division>().WithMany().HasForeignKey(x => x.DivisionId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Subdivision>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.NameHindi).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => new { x.DistrictId, x.Slug }).IsUnique();
            entity.HasOne<District>().WithMany().HasForeignKey(x => x.DistrictId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Block>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.NameHindi).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => new { x.SubdivisionId, x.Slug }).IsUnique();
            entity.HasOne<Subdivision>().WithMany().HasForeignKey(x => x.SubdivisionId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Locality>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.NameHindi).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => new { x.BlockId, x.Slug }).IsUnique();
            entity.HasOne<Block>().WithMany().HasForeignKey(x => x.BlockId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<NewsCategory>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.NameHindi).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => x.Slug).IsUnique();
        });
        model.Entity<NewsArticle>(entity =>
        {
            entity.HasIndex(x => x.SubdivisionId);
            entity.HasIndex(x => x.BlockId);
            entity.HasOne<Subdivision>().WithMany().HasForeignKey(x => x.SubdivisionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Block>().WithMany().HasForeignKey(x => x.BlockId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.FeaturedMediaId);
            entity.HasOne<MediaFile>().WithMany().HasForeignKey(x => x.FeaturedMediaId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(x => x.Tags).HasColumnType("text[]").IsRequired();
            entity.Property(x => x.Title).HasMaxLength(300).IsRequired();
            entity.Property(x => x.Slug).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Summary).HasMaxLength(1200).IsRequired();
            entity.Property(x => x.Content).IsRequired();
            entity.Property(x => x.EnglishTitle).HasMaxLength(300);
            entity.Property(x => x.EnglishSummary).HasMaxLength(1200);
            entity.Property(x => x.SeoTitle).HasMaxLength(160).IsRequired();
            entity.Property(x => x.SeoDescription).HasMaxLength(320).IsRequired();
            entity.Property(x => x.SocialCaption).HasMaxLength(2200).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Origin).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => x.AuthorId);
            entity.HasIndex(x => x.CategoryId);
            entity.HasIndex(x => x.DistrictId);
            entity.HasIndex(x => x.Slug).IsUnique();
            entity.HasIndex(x => x.Fingerprint).IsUnique();
            entity.HasIndex(x => new { x.Status, x.UpdatedAt });
            entity.HasIndex(x => new { x.Status, x.PublishedAt, x.Id }).IsDescending(false,true,false);
            entity.HasIndex(x => new { x.CategoryId, x.Status, x.PublishedAt, x.Id }).IsDescending(false,false,true,false);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<NewsCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<District>().WithMany().HasForeignKey(x => x.DistrictId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<NewsArticleSource>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Url).HasMaxLength(2048).IsRequired();
            entity.HasIndex(x => new { x.ArticleId, x.Url }).IsUnique();
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<NewsRevision>(entity =>
        {
            entity.Property(x => x.SnapshotJson).IsRequired();
            entity.HasIndex(x => new { x.ArticleId, x.Version }).IsUnique();
            entity.HasIndex(x => x.EditorId);
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.EditorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<NewsArticleDistrict>(entity =>
        {
            entity.HasKey(x => new { x.ArticleId, x.DistrictId });
            entity.HasIndex(x => x.DistrictId);
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<District>().WithMany().HasForeignKey(x => x.DistrictId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<MediaFile>(entity =>
        {
            entity.Property(x => x.OriginalName).HasMaxLength(240).IsRequired();
            entity.Property(x => x.AltText).HasMaxLength(300).IsRequired();
            entity.Property(x => x.Credit).HasMaxLength(300).IsRequired();
            entity.Property(x => x.RightsNote).HasMaxLength(500).IsRequired();
            entity.Property(x => x.ContentType).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Content).IsRequired();
            entity.HasIndex(x => new { x.OwnerId, x.CreatedAt });
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<NewsApprovalHistory>(entity =>
        {
            entity.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Note).HasMaxLength(2000).IsRequired();
            entity.HasIndex(x => new { x.ArticleId, x.Version }).IsUnique();
            entity.HasIndex(x => x.ActorId);
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IntegrationApiKey>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.KeyHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Prefix).HasMaxLength(16).IsRequired();
            entity.HasIndex(x => x.KeyHash).IsUnique();
            entity.HasIndex(x => x.OwnerId);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<McpAccessKey>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.KeyHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Prefix).HasMaxLength(16).IsRequired();
            entity.Property(x => x.AccessMode).HasConversion<string>().HasMaxLength(16);
            entity.HasIndex(x => x.KeyHash).IsUnique();
        });
        model.Entity<IngestionReceipt>(entity =>
        {
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => new { x.ApiKeyId, x.IdempotencyKey }).IsUnique();
            entity.HasIndex(x => x.ArticleId).IsUnique();
            entity.HasOne<IntegrationApiKey>().WithMany().HasForeignKey(x => x.ApiKeyId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IngestionLog>(entity =>
        {
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => x.ApiKeyId);
            entity.HasOne<IntegrationApiKey>().WithMany().HasForeignKey(x => x.ApiKeyId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<NewsDailyView>(entity =>
        {
            entity.HasKey(x=>new {x.ArticleId,x.Day});
            entity.HasIndex(x=>x.Day);
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x=>x.ArticleId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SocialAccount>(entity =>
        {
            entity.Property(x=>x.Platform).HasMaxLength(16).IsRequired();
            entity.Property(x=>x.ExternalId).HasMaxLength(64).IsRequired();
            entity.Property(x=>x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x=>x.EncryptedToken).HasMaxLength(8192).IsRequired();
            entity.HasIndex(x=>new {x.Platform,x.ExternalId}).IsUnique();

        });
        model.Entity<SocialPost>(entity =>
        {
            entity.Property(x=>x.Status).HasMaxLength(24).IsRequired();
            entity.Property(x=>x.Caption).HasMaxLength(2200).IsRequired();
            entity.Property(x=>x.ArticleUrl).HasMaxLength(2048).IsRequired();
            entity.Property(x=>x.ImageUrl).HasMaxLength(2048).IsRequired();
            entity.Property(x=>x.ContainerId).HasMaxLength(128).IsRequired();
            entity.Property(x=>x.ExternalPostId).HasMaxLength(128).IsRequired();
            entity.Property(x=>x.CommentId).HasMaxLength(128).IsRequired();
            entity.Property(x=>x.ErrorCode).HasMaxLength(100).IsRequired();
            entity.HasIndex(x=>new {x.ArticleId,x.AccountId}).IsUnique();
            entity.HasIndex(x=>x.AccountId);
            entity.HasIndex(x=>x.CreatedBy);
            entity.HasIndex(x=>new {x.Status,x.UpdatedAt});
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x=>x.ArticleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SocialAccount>().WithMany().HasForeignKey(x=>x.AccountId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x=>x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AdvertisementPlacement>(entity =>
        {
            entity.HasKey(x=>x.Key);
            entity.Property(x=>x.Key).ValueGeneratedNever();
            entity.Property(x=>x.Key).HasMaxLength(64).IsRequired();
            entity.Property(x=>x.Mode).HasMaxLength(16).IsRequired();
            entity.Property(x=>x.Title).HasMaxLength(160).IsRequired();
            entity.Property(x=>x.Description).HasMaxLength(300).IsRequired();
            entity.Property(x=>x.DestinationUrl).HasMaxLength(2048).IsRequired();
            entity.Property(x=>x.AdUnitId).HasMaxLength(32).IsRequired();
            entity.Property(x=>x.Version).IsConcurrencyToken();
        });
        model.Entity<SiteSettings>(entity =>
        {
            entity.HasKey(x=>x.Id);
            entity.Property(x=>x.Id).ValueGeneratedNever();
            entity.Property(x=>x.BrandName).HasMaxLength(120).IsRequired();
            entity.Property(x=>x.Tagline).HasMaxLength(200).IsRequired();
            entity.Property(x=>x.PublisherName).HasMaxLength(200).IsRequired();
            entity.Property(x=>x.ContactEmail).HasMaxLength(254).IsRequired();
            entity.Property(x=>x.GrievanceEmail).HasMaxLength(254).IsRequired();
            entity.Property(x=>x.GrievanceOfficer).HasMaxLength(160).IsRequired();
            entity.Property(x=>x.OfficeAddress).HasMaxLength(1000).IsRequired();
            entity.Property(x=>x.FacebookUrl).HasMaxLength(2048).IsRequired();
            entity.Property(x=>x.InstagramUrl).HasMaxLength(2048).IsRequired();
            entity.Property(x=>x.Version).IsConcurrencyToken();
        });
        model.Entity<SitePolicy>(entity =>
        {
            entity.HasKey(x=>x.Key);
            entity.Property(x=>x.Key).ValueGeneratedNever();
            entity.Property(x=>x.Key).HasMaxLength(64).IsRequired();
            entity.Property(x=>x.Title).HasMaxLength(160).IsRequired();
            entity.Property(x=>x.Body).HasMaxLength(30000).IsRequired();
            entity.Property(x=>x.Version).IsConcurrencyToken();
        });
        model.Entity<Grievance>(entity =>
        {
            entity.Property(x=>x.ReferenceHash).HasMaxLength(64).IsRequired();
            entity.Property(x=>x.Email).HasMaxLength(254).IsRequired();
            entity.Property(x=>x.Kind).HasMaxLength(20).IsRequired();
            entity.Property(x=>x.Message).HasMaxLength(4000).IsRequired();
            entity.Property(x=>x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x=>x.Resolution).HasMaxLength(2000).IsRequired();
            entity.Property(x=>x.Version).IsConcurrencyToken();
            entity.HasIndex(x=>x.ReferenceHash).IsUnique();
            entity.HasIndex(x=>x.ArticleId);
            entity.HasIndex(x=>new {x.Status,x.CreatedAt});
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x=>x.ArticleId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<GrievanceEvent>(entity =>
        {
            entity.Property(x=>x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x=>x.Note).HasMaxLength(2000).IsRequired();

            entity.HasIndex(x=>new {x.GrievanceId,x.CreatedAt});
            entity.HasIndex(x=>x.ActorId);
            entity.HasOne<Grievance>().WithMany().HasForeignKey(x=>x.GrievanceId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x=>x.ActorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ArticleCorrection>(entity =>
        {
            entity.Property(x=>x.Notice).HasMaxLength(2000).IsRequired();

            entity.HasIndex(x=>new {x.ArticleId,x.CreatedAt});
            entity.HasIndex(x=>x.ActorId);
            entity.HasOne<NewsArticle>().WithMany().HasForeignKey(x=>x.ArticleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x=>x.ActorId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
