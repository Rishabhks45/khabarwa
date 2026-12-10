using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Khabarwa.Infrastructure.Data.Migrations;

[DbContext(typeof(AppDbContext))]
public sealed class AppDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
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
    }
}
