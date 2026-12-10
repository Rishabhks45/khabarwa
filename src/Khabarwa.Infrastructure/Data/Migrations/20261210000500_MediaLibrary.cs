using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Khabarwa.Infrastructure.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261210000500_MediaLibrary")]
public sealed class MediaLibrary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("MediaFiles", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
            OriginalName = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
            AltText = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
            Credit = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
            RightsNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
            ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
            Width = table.Column<int>(type: "integer", nullable: false),
            Height = table.Column<int>(type: "integer", nullable: false),
            SizeBytes = table.Column<long>(type: "bigint", nullable: false),
            Content = table.Column<byte[]>(type: "bytea", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_MediaFiles", x => x.Id);
            table.ForeignKey("FK_MediaFiles_Users_OwnerId", x => x.OwnerId, "Users", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_MediaFiles_OwnerId_CreatedAt", "MediaFiles", new[] { "OwnerId", "CreatedAt" });
        migrationBuilder.AddColumn<Guid>("FeaturedMediaId", "NewsArticles", type: "uuid", nullable: true);
        migrationBuilder.CreateIndex("IX_NewsArticles_FeaturedMediaId", "NewsArticles", "FeaturedMediaId");
        migrationBuilder.AddForeignKey("FK_NewsArticles_MediaFiles_FeaturedMediaId", "NewsArticles", "FeaturedMediaId", "MediaFiles", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey("FK_NewsArticles_MediaFiles_FeaturedMediaId", "NewsArticles");
        migrationBuilder.DropIndex("IX_NewsArticles_FeaturedMediaId", "NewsArticles");
        migrationBuilder.DropColumn("FeaturedMediaId", "NewsArticles");
        migrationBuilder.DropTable("MediaFiles");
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
    }
}
