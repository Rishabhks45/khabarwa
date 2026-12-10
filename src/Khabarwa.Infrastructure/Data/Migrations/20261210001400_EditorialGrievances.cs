using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Khabarwa.Infrastructure.Data.Migrations;
[DbContext(typeof(AppDbContext))]
[Migration("20261210001400_EditorialGrievances")]
public sealed class EditorialGrievances : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("Grievances",table=>new
        {
            Id=table.Column<Guid>(type:"uuid",nullable:false),
            ArticleId=table.Column<Guid>(type:"uuid",nullable:true),
            ReferenceHash=table.Column<string>(type:"character varying(64)",maxLength:64,nullable:false),
            Email=table.Column<string>(type:"character varying(254)",maxLength:254,nullable:false),
            Kind=table.Column<string>(type:"character varying(20)",maxLength:20,nullable:false),
            Message=table.Column<string>(type:"character varying(4000)",maxLength:4000,nullable:false),
            Status=table.Column<string>(type:"character varying(20)",maxLength:20,nullable:false),
            Resolution=table.Column<string>(type:"character varying(2000)",maxLength:2000,nullable:false),
            CreatedAt=table.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false),
            UpdatedAt=table.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false),
            Version=table.Column<int>(type:"integer",nullable:false)
        },constraints:table=>
        {
            table.PrimaryKey("PK_Grievances",x=>x.Id);
            table.ForeignKey("FK_Grievances_NewsArticles_ArticleId",x=>x.ArticleId,"NewsArticles","Id",onDelete:ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_Grievances_ReferenceHash","Grievances","ReferenceHash",unique:true);
        migrationBuilder.CreateIndex("IX_Grievances_ArticleId","Grievances","ArticleId");
        migrationBuilder.CreateIndex("IX_Grievances_Status_CreatedAt","Grievances",new[]{"Status","CreatedAt"});
        migrationBuilder.CreateTable("GrievanceEvents",table=>new
        {
            Id=table.Column<Guid>(type:"uuid",nullable:false),
            GrievanceId=table.Column<Guid>(type:"uuid",nullable:false),
            ActorId=table.Column<Guid>(type:"uuid",nullable:false),
            Status=table.Column<string>(type:"character varying(20)",maxLength:20,nullable:false),
            Note=table.Column<string>(type:"character varying(2000)",maxLength:2000,nullable:false),
            CreatedAt=table.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false)
        },constraints:table=>
        {
            table.PrimaryKey("PK_GrievanceEvents",x=>x.Id);
            table.ForeignKey("FK_GrievanceEvents_Grievances_GrievanceId",x=>x.GrievanceId,"Grievances","Id",onDelete:ReferentialAction.Restrict);
            table.ForeignKey("FK_GrievanceEvents_Users_ActorId",x=>x.ActorId,"Users","Id",onDelete:ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_GrievanceEvents_GrievanceId_CreatedAt","GrievanceEvents",new[]{"GrievanceId","CreatedAt"});
        migrationBuilder.CreateIndex("IX_GrievanceEvents_ActorId","GrievanceEvents","ActorId");
        migrationBuilder.CreateTable("ArticleCorrections",table=>new
        {
            Id=table.Column<Guid>(type:"uuid",nullable:false),
            ArticleId=table.Column<Guid>(type:"uuid",nullable:false),
            ActorId=table.Column<Guid>(type:"uuid",nullable:false),
            Notice=table.Column<string>(type:"character varying(2000)",maxLength:2000,nullable:false),
            CreatedAt=table.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false)
        },constraints:table=>
        {
            table.PrimaryKey("PK_ArticleCorrections",x=>x.Id);
            table.ForeignKey("FK_ArticleCorrections_NewsArticles_ArticleId",x=>x.ArticleId,"NewsArticles","Id",onDelete:ReferentialAction.Restrict);
            table.ForeignKey("FK_ArticleCorrections_Users_ActorId",x=>x.ActorId,"Users","Id",onDelete:ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_ArticleCorrections_ArticleId_CreatedAt","ArticleCorrections",new[]{"ArticleId","CreatedAt"});
        migrationBuilder.CreateIndex("IX_ArticleCorrections_ActorId","ArticleCorrections","ActorId");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ArticleCorrections");
        migrationBuilder.DropTable("GrievanceEvents");
        migrationBuilder.DropTable("Grievances");
    }
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.16").HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);
        modelBuilder.Entity("Khabarwa.Domain.Entities.User", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.Property<string>("DisplayName").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Email").IsRequired().HasMaxLength(254).HasColumnType("character varying(254)");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("NormalizedEmail").IsRequired().HasMaxLength(254).HasColumnType("character varying(254)");
            b.Property<string>("PasswordHash").IsRequired().HasColumnType("text");
            b.Property<string>("Role").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            b.HasKey("Id");
            b.HasIndex("NormalizedEmail").IsUnique();
            b.ToTable("Users");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.RefreshToken", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<DateTimeOffset>("ExpiresAt").HasColumnType("timestamp with time zone");
            b.Property<Guid>("FamilyId").HasColumnType("uuid");
            b.Property<DateTimeOffset?>("RevokedAt").IsConcurrencyToken().HasColumnType("timestamp with time zone");
            b.Property<string>("TokenHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<Guid>("UserId").HasColumnType("uuid");
            b.HasKey("Id");
            b.HasIndex("FamilyId");
            b.HasIndex("TokenHash").IsUnique();
            b.HasIndex("UserId");
            b.ToTable("RefreshTokens");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.RefreshToken", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.User", "User").WithMany().HasForeignKey("UserId").OnDelete(DeleteBehavior.Cascade).IsRequired();
            b.Navigation("User");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.State", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("NameHindi").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.HasKey("Id");
            b.HasIndex("Slug").IsUnique();
            b.ToTable("States");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Division", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("StateId").HasColumnType("uuid");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("NameHindi").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.HasKey("Id");
            b.HasIndex("StateId", "Slug").IsUnique();
            b.ToTable("Divisions");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.District", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("DivisionId").HasColumnType("uuid");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("NameHindi").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.HasKey("Id");
            b.HasIndex("DivisionId", "Slug").IsUnique();
            b.ToTable("Districts");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Subdivision", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("DistrictId").HasColumnType("uuid");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("NameHindi").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.HasKey("Id");
            b.HasIndex("DistrictId", "Slug").IsUnique();
            b.ToTable("Subdivisions");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Block", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("SubdivisionId").HasColumnType("uuid");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("NameHindi").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.HasKey("Id");
            b.HasIndex("SubdivisionId", "Slug").IsUnique();
            b.ToTable("Blocks");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Locality", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("BlockId").HasColumnType("uuid");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("NameHindi").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.HasKey("Id");
            b.HasIndex("BlockId", "Slug").IsUnique();
            b.ToTable("Localities");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsCategory", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("NameHindi").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<int>("SortOrder").HasColumnType("integer");
            b.HasKey("Id");
            b.HasIndex("Slug").IsUnique();
            b.ToTable("NewsCategories");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Division", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.State", null).WithMany().HasForeignKey("StateId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.District", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.Division", null).WithMany().HasForeignKey("DivisionId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Subdivision", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.District", null).WithMany().HasForeignKey("DistrictId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Block", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.Subdivision", null).WithMany().HasForeignKey("SubdivisionId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Locality", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.Block", null).WithMany().HasForeignKey("BlockId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsArticle", b =>
        {
            b.Property<Guid?>("SubdivisionId").HasColumnType("uuid");
            b.Property<Guid?>("BlockId").HasColumnType("uuid");
            b.Property<Guid?>("FeaturedMediaId").HasColumnType("uuid");
            b.Property<string[]>("Tags").IsRequired().HasColumnType("text[]");
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("AuthorId").HasColumnType("uuid");
            b.Property<Guid>("CategoryId").HasColumnType("uuid");
            b.Property<Guid?>("DistrictId").HasColumnType("uuid");
            b.Property<string>("Title").IsRequired().HasMaxLength(300).HasColumnType("character varying(300)");
            b.Property<string>("Slug").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("Summary").IsRequired().HasMaxLength(1200).HasColumnType("character varying(1200)");
            b.Property<string>("Content").IsRequired().HasColumnType("text");
            b.Property<string>("SeoTitle").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            b.Property<string>("SeoDescription").IsRequired().HasMaxLength(320).HasColumnType("character varying(320)");
            b.Property<string>("SocialCaption").IsRequired().HasMaxLength(2200).HasColumnType("character varying(2200)");
            b.Property<string>("Status").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<string>("Origin").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<string>("Fingerprint").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<bool>("IsBreakingNews").HasColumnType("boolean");
            b.Property<bool>("IsFeatured").HasColumnType("boolean");
            b.Property<DateTimeOffset?>("EventAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset?>("PublishedAt").HasColumnType("timestamp with time zone");
            b.Property<int>("Version").IsConcurrencyToken().HasColumnType("integer");
            b.HasKey("Id");
            b.HasIndex("AuthorId");
            b.HasIndex("CategoryId");
            b.HasIndex("DistrictId");
            b.HasIndex("Slug").IsUnique();
            b.HasIndex("Fingerprint").IsUnique();
            b.HasIndex("Status", "UpdatedAt");
            b.HasIndex("SubdivisionId");
            b.HasIndex("BlockId");
            b.HasIndex("FeaturedMediaId");
            b.ToTable("NewsArticles");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsArticleSource", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<string>("Name").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("Url").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.HasKey("Id");
            b.HasIndex("ArticleId", "Url").IsUnique();
            b.ToTable("NewsArticleSources");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsRevision", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<Guid>("EditorId").HasColumnType("uuid");
            b.Property<int>("Version").HasColumnType("integer");
            b.Property<string>("SnapshotJson").IsRequired().HasColumnType("text");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("ArticleId", "Version").IsUnique();
            b.HasIndex("EditorId");
            b.ToTable("NewsRevisions");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsArticle", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.Subdivision", null).WithMany().HasForeignKey("SubdivisionId").OnDelete(DeleteBehavior.Restrict);
            b.HasOne("Khabarwa.Domain.Entities.Block", null).WithMany().HasForeignKey("BlockId").OnDelete(DeleteBehavior.Restrict);
            b.HasOne("Khabarwa.Domain.Entities.MediaFile", null).WithMany().HasForeignKey("FeaturedMediaId").OnDelete(DeleteBehavior.Restrict);
            b.HasOne("Khabarwa.Domain.Entities.User", null).WithMany().HasForeignKey("AuthorId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.NewsCategory", null).WithMany().HasForeignKey("CategoryId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.District", null).WithMany().HasForeignKey("DistrictId").OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsArticleSource", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle", null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsRevision", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle", null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.User", null).WithMany().HasForeignKey("EditorId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsArticleDistrict", b =>
        {
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<Guid>("DistrictId").HasColumnType("uuid");
            b.HasKey("ArticleId", "DistrictId");
            b.HasIndex("DistrictId");
            b.ToTable("NewsArticleDistricts");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsArticleDistrict", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle", null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.District", null).WithMany().HasForeignKey("DistrictId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.MediaFile", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("OwnerId").HasColumnType("uuid");
            b.Property<string>("OriginalName").IsRequired().HasMaxLength(240).HasColumnType("character varying(240)");
            b.Property<string>("AltText").IsRequired().HasMaxLength(300).HasColumnType("character varying(300)");
            b.Property<string>("Credit").IsRequired().HasMaxLength(300).HasColumnType("character varying(300)");
            b.Property<string>("RightsNote").IsRequired().HasMaxLength(500).HasColumnType("character varying(500)");
            b.Property<string>("ContentType").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<int>("Width").HasColumnType("integer");
            b.Property<int>("Height").HasColumnType("integer");
            b.Property<long>("SizeBytes").HasColumnType("bigint");
            b.Property<byte[]>("Content").IsRequired().HasColumnType("bytea");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("OwnerId", "CreatedAt");
            b.ToTable("MediaFiles");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.MediaFile", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.User", null).WithMany().HasForeignKey("OwnerId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsApprovalHistory", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<Guid>("ActorId").HasColumnType("uuid");
            b.Property<string>("FromStatus").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<string>("ToStatus").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<int>("Version").HasColumnType("integer");
            b.Property<string>("Note").IsRequired().HasMaxLength(2000).HasColumnType("character varying(2000)");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("ArticleId", "Version").IsUnique();
            b.HasIndex("ActorId");
            b.ToTable("NewsApprovalHistory");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsApprovalHistory", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle", null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.User", null).WithMany().HasForeignKey("ActorId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.IntegrationApiKey", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("OwnerId").HasColumnType("uuid");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("KeyHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("Prefix").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset>("ExpiresAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset?>("RevokedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("KeyHash").IsUnique();
            b.HasIndex("OwnerId");
            b.ToTable("IntegrationApiKeys");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.IngestionReceipt", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("ApiKeyId").HasColumnType("uuid");
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<string>("IdempotencyKey").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            b.Property<string>("RequestHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("ApiKeyId", "IdempotencyKey").IsUnique();
            b.HasIndex("ArticleId").IsUnique();
            b.ToTable("IngestionReceipts");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.IntegrationApiKey", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.User", null).WithMany().HasForeignKey("OwnerId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.IngestionReceipt", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.IntegrationApiKey", null).WithMany().HasForeignKey("ApiKeyId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle", null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.IngestionLog", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("ApiKeyId").HasColumnType("uuid");
            b.Property<int>("StatusCode").HasColumnType("integer");
            b.Property<long>("DurationMs").HasColumnType("bigint");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("CreatedAt");
            b.HasIndex("ApiKeyId");
            b.ToTable("IngestionLogs");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.IngestionLog", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.IntegrationApiKey", null).WithMany().HasForeignKey("ApiKeyId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsDailyView", b =>
        {
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<DateOnly>("Day").HasColumnType("date");
            b.Property<long>("Views").HasColumnType("bigint");
            b.HasKey("ArticleId","Day");
            b.HasIndex("Day");
            b.ToTable("NewsDailyViews");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.NewsDailyView", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle",null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.SocialAccount", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<string>("Platform").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            b.Property<string>("ExternalId").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("EncryptedToken").IsRequired().HasMaxLength(8192).HasColumnType("character varying(8192)");
            b.Property<bool>("IsActive").HasColumnType("boolean");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("Platform","ExternalId").IsUnique();
            b.ToTable("SocialAccounts");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.SocialPost", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<Guid>("AccountId").HasColumnType("uuid");
            b.Property<Guid>("CreatedBy").HasColumnType("uuid");
            b.Property<string>("Status").IsRequired().HasMaxLength(24).HasColumnType("character varying(24)");
            b.Property<string>("Caption").IsRequired().HasMaxLength(2200).HasColumnType("character varying(2200)");
            b.Property<string>("ArticleUrl").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<string>("ImageUrl").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<string>("ContainerId").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            b.Property<string>("ExternalPostId").IsRequired().HasMaxLength(128).HasColumnType("character varying(128)");
            b.Property<string>("ErrorCode").IsRequired().HasMaxLength(100).HasColumnType("character varying(100)");
            b.Property<int>("Attempts").HasColumnType("integer");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset?>("PublishedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("ArticleId","AccountId").IsUnique();
            b.HasIndex("AccountId");
            b.HasIndex("CreatedBy");
            b.HasIndex("Status","UpdatedAt");
            b.ToTable("SocialPosts");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.SocialPost", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle",null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.SocialAccount",null).WithMany().HasForeignKey("AccountId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.User",null).WithMany().HasForeignKey("CreatedBy").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.AdvertisementPlacement", b =>
        {
            b.Property<string>("Key").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("Mode").IsRequired().HasMaxLength(16).HasColumnType("character varying(16)");
            b.Property<bool>("Enabled").HasColumnType("boolean");
            b.Property<string>("Title").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            b.Property<string>("Description").IsRequired().HasMaxLength(300).HasColumnType("character varying(300)");
            b.Property<string>("DestinationUrl").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<string>("AdUnitId").IsRequired().HasMaxLength(32).HasColumnType("character varying(32)");
            b.Property<DateTimeOffset?>("StartsAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset?>("EndsAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.Property<int>("Version").IsConcurrencyToken().HasColumnType("integer");
            b.HasKey("Key");
            b.ToTable("AdvertisementPlacements");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.SiteSettings", b =>
        {
            b.Property<int>("Id").HasColumnType("integer");
            b.Property<string>("BrandName").IsRequired().HasMaxLength(120).HasColumnType("character varying(120)");
            b.Property<string>("Tagline").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("PublisherName").IsRequired().HasMaxLength(200).HasColumnType("character varying(200)");
            b.Property<string>("ContactEmail").IsRequired().HasMaxLength(254).HasColumnType("character varying(254)");
            b.Property<string>("GrievanceEmail").IsRequired().HasMaxLength(254).HasColumnType("character varying(254)");
            b.Property<string>("GrievanceOfficer").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            b.Property<string>("OfficeAddress").IsRequired().HasMaxLength(1000).HasColumnType("character varying(1000)");
            b.Property<string>("FacebookUrl").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<string>("InstagramUrl").IsRequired().HasMaxLength(2048).HasColumnType("character varying(2048)");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.Property<int>("Version").IsConcurrencyToken().HasColumnType("integer");
            b.HasKey("Id");
            b.ToTable("SiteSettings");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.SitePolicy", b =>
        {
            b.Property<string>("Key").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("Title").IsRequired().HasMaxLength(160).HasColumnType("character varying(160)");
            b.Property<string>("Body").IsRequired().HasMaxLength(30000).HasColumnType("character varying(30000)");
            b.Property<bool>("IsPublished").HasColumnType("boolean");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.Property<int>("Version").IsConcurrencyToken().HasColumnType("integer");
            b.HasKey("Key");
            b.ToTable("SitePolicies");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Grievance", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid?>("ArticleId").HasColumnType("uuid");
            b.Property<string>("ReferenceHash").IsRequired().HasMaxLength(64).HasColumnType("character varying(64)");
            b.Property<string>("Email").IsRequired().HasMaxLength(254).HasColumnType("character varying(254)");
            b.Property<string>("Kind").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
            b.Property<string>("Message").IsRequired().HasMaxLength(4000).HasColumnType("character varying(4000)");
            b.Property<string>("Status").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
            b.Property<string>("Resolution").IsRequired().HasMaxLength(2000).HasColumnType("character varying(2000)");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("timestamp with time zone");
            b.Property<int>("Version").IsConcurrencyToken().HasColumnType("integer");
            b.HasKey("Id");
            b.HasIndex("ReferenceHash").IsUnique();
            b.HasIndex("ArticleId");
            b.HasIndex("Status","CreatedAt");
            b.ToTable("Grievances");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.GrievanceEvent", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("GrievanceId").HasColumnType("uuid");
            b.Property<Guid>("ActorId").HasColumnType("uuid");
            b.Property<string>("Status").IsRequired().HasMaxLength(20).HasColumnType("character varying(20)");
            b.Property<string>("Note").IsRequired().HasMaxLength(2000).HasColumnType("character varying(2000)");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("GrievanceId","CreatedAt");
            b.HasIndex("ActorId");
            b.ToTable("GrievanceEvents");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.ArticleCorrection", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            b.Property<Guid>("ArticleId").HasColumnType("uuid");
            b.Property<Guid>("ActorId").HasColumnType("uuid");
            b.Property<string>("Notice").IsRequired().HasMaxLength(2000).HasColumnType("character varying(2000)");
            b.Property<DateTimeOffset>("CreatedAt").HasColumnType("timestamp with time zone");
            b.HasKey("Id");
            b.HasIndex("ArticleId","CreatedAt");
            b.HasIndex("ActorId");
            b.ToTable("ArticleCorrections");
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.Grievance", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle",null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.GrievanceEvent", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.Grievance",null).WithMany().HasForeignKey("GrievanceId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.User",null).WithMany().HasForeignKey("ActorId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
        modelBuilder.Entity("Khabarwa.Domain.Entities.ArticleCorrection", b =>
        {
            b.HasOne("Khabarwa.Domain.Entities.NewsArticle",null).WithMany().HasForeignKey("ArticleId").OnDelete(DeleteBehavior.Restrict).IsRequired();
            b.HasOne("Khabarwa.Domain.Entities.User",null).WithMany().HasForeignKey("ActorId").OnDelete(DeleteBehavior.Restrict).IsRequired();
        });
    }
}
