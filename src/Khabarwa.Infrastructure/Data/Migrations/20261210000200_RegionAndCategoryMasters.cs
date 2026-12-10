using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Khabarwa.Infrastructure.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261210000200_RegionAndCategoryMasters")]
public sealed class RegionAndCategoryMasters : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("States", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            NameHindi = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            IsActive = table.Column<bool>(type: "boolean", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_States", x => x.Id);
        });
        migrationBuilder.CreateIndex("IX_States_Slug", "States", "Slug", unique: true);
        migrationBuilder.CreateTable("Divisions", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            StateId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            NameHindi = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            IsActive = table.Column<bool>(type: "boolean", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_Divisions", x => x.Id);
            table.ForeignKey("FK_Divisions_States_StateId", x => x.StateId, "States", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_Divisions_StateId_Slug", "Divisions", new[] { "StateId", "Slug" }, unique: true);
        migrationBuilder.CreateTable("Districts", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            DivisionId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            NameHindi = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            IsActive = table.Column<bool>(type: "boolean", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_Districts", x => x.Id);
            table.ForeignKey("FK_Districts_Divisions_DivisionId", x => x.DivisionId, "Divisions", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_Districts_DivisionId_Slug", "Districts", new[] { "DivisionId", "Slug" }, unique: true);
        migrationBuilder.CreateTable("Subdivisions", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            DistrictId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            NameHindi = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            IsActive = table.Column<bool>(type: "boolean", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_Subdivisions", x => x.Id);
            table.ForeignKey("FK_Subdivisions_Districts_DistrictId", x => x.DistrictId, "Districts", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_Subdivisions_DistrictId_Slug", "Subdivisions", new[] { "DistrictId", "Slug" }, unique: true);
        migrationBuilder.CreateTable("Blocks", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            SubdivisionId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            NameHindi = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            IsActive = table.Column<bool>(type: "boolean", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_Blocks", x => x.Id);
            table.ForeignKey("FK_Blocks_Subdivisions_SubdivisionId", x => x.SubdivisionId, "Subdivisions", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_Blocks_SubdivisionId_Slug", "Blocks", new[] { "SubdivisionId", "Slug" }, unique: true);
        migrationBuilder.CreateTable("Localities", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            BlockId = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            NameHindi = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            IsActive = table.Column<bool>(type: "boolean", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_Localities", x => x.Id);
            table.ForeignKey("FK_Localities_Blocks_BlockId", x => x.BlockId, "Blocks", "Id", onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_Localities_BlockId_Slug", "Localities", new[] { "BlockId", "Slug" }, unique: true);
        migrationBuilder.CreateTable("NewsCategories", table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            NameHindi = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            Slug = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
            IsActive = table.Column<bool>(type: "boolean", nullable: false),
            SortOrder = table.Column<int>(type: "integer", nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_NewsCategories", x => x.Id);
        });
        migrationBuilder.CreateIndex("IX_NewsCategories_Slug", "NewsCategories", "Slug", unique: true);

        // Bihar district grouping: https://bvm.bihar.gov.in/district/
        migrationBuilder.InsertData("States", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive" }, new object[] { new Guid("00000000-0000-4000-1000-000000000001"), "Bihar", "बिहार", "bihar", true });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000001"), "Patna", "पटना", "patna", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000001"), "Patna", "पटना", "patna", true, new Guid("00000000-0000-4000-2000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000002"), "Nalanda", "नालंदा", "nalanda", true, new Guid("00000000-0000-4000-2000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000003"), "Bhojpur", "भोजपुर", "bhojpur", true, new Guid("00000000-0000-4000-2000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000004"), "Rohtas", "रोहतास", "rohtas", true, new Guid("00000000-0000-4000-2000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000005"), "Buxar", "बक्सर", "buxar", true, new Guid("00000000-0000-4000-2000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000006"), "Kaimur", "कैमूर", "kaimur", true, new Guid("00000000-0000-4000-2000-000000000001") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000002"), "Saran", "सारण", "saran", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000007"), "Saran", "सारण", "saran", true, new Guid("00000000-0000-4000-2000-000000000002") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000008"), "Siwan", "सीवान", "siwan", true, new Guid("00000000-0000-4000-2000-000000000002") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000009"), "Gopalganj", "गोपालगंज", "gopalganj", true, new Guid("00000000-0000-4000-2000-000000000002") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000003"), "Tirhut", "तिरहुत", "tirhut", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000010"), "Muzaffarpur", "मुजफ्फरपुर", "muzaffarpur", true, new Guid("00000000-0000-4000-2000-000000000003") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000011"), "West Champaran", "पश्चिम चंपारण", "west-champaran", true, new Guid("00000000-0000-4000-2000-000000000003") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000012"), "East Champaran", "पूर्वी चंपारण", "east-champaran", true, new Guid("00000000-0000-4000-2000-000000000003") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000013"), "Sitamarhi", "सीतामढ़ी", "sitamarhi", true, new Guid("00000000-0000-4000-2000-000000000003") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000014"), "Sheohar", "शिवहर", "sheohar", true, new Guid("00000000-0000-4000-2000-000000000003") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000015"), "Vaishali", "वैशाली", "vaishali", true, new Guid("00000000-0000-4000-2000-000000000003") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000004"), "Purnia", "पूर्णिया", "purnia", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000016"), "Purnia", "पूर्णिया", "purnia", true, new Guid("00000000-0000-4000-2000-000000000004") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000017"), "Katihar", "कटिहार", "katihar", true, new Guid("00000000-0000-4000-2000-000000000004") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000018"), "Kishanganj", "किशनगंज", "kishanganj", true, new Guid("00000000-0000-4000-2000-000000000004") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000019"), "Araria", "अररिया", "araria", true, new Guid("00000000-0000-4000-2000-000000000004") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000005"), "Bhagalpur", "भागलपुर", "bhagalpur", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000020"), "Bhagalpur", "भागलपुर", "bhagalpur", true, new Guid("00000000-0000-4000-2000-000000000005") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000021"), "Banka", "बांका", "banka", true, new Guid("00000000-0000-4000-2000-000000000005") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000006"), "Darbhanga", "दरभंगा", "darbhanga", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000022"), "Darbhanga", "दरभंगा", "darbhanga", true, new Guid("00000000-0000-4000-2000-000000000006") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000023"), "Madhubani", "मधुबनी", "madhubani", true, new Guid("00000000-0000-4000-2000-000000000006") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000024"), "Samastipur", "समस्तीपुर", "samastipur", true, new Guid("00000000-0000-4000-2000-000000000006") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000007"), "Kosi", "कोसी", "kosi", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000025"), "Saharsa", "सहरसा", "saharsa", true, new Guid("00000000-0000-4000-2000-000000000007") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000026"), "Madhepura", "मधेपुरा", "madhepura", true, new Guid("00000000-0000-4000-2000-000000000007") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000027"), "Supaul", "सुपौल", "supaul", true, new Guid("00000000-0000-4000-2000-000000000007") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000008"), "Magadh", "मगध", "magadh", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000028"), "Gaya", "गया", "gaya", true, new Guid("00000000-0000-4000-2000-000000000008") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000029"), "Nawada", "नवादा", "nawada", true, new Guid("00000000-0000-4000-2000-000000000008") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000030"), "Jehanabad", "जहानाबाद", "jehanabad", true, new Guid("00000000-0000-4000-2000-000000000008") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000031"), "Aurangabad", "औरंगाबाद", "aurangabad", true, new Guid("00000000-0000-4000-2000-000000000008") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000032"), "Arwal", "अरवल", "arwal", true, new Guid("00000000-0000-4000-2000-000000000008") });
        migrationBuilder.InsertData("Divisions", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "StateId" }, new object[] { new Guid("00000000-0000-4000-2000-000000000009"), "Munger", "मुंगेर", "munger", true, new Guid("00000000-0000-4000-1000-000000000001") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000033"), "Munger", "मुंगेर", "munger", true, new Guid("00000000-0000-4000-2000-000000000009") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000034"), "Jamui", "जमुई", "jamui", true, new Guid("00000000-0000-4000-2000-000000000009") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000035"), "Khagaria", "खगड़िया", "khagaria", true, new Guid("00000000-0000-4000-2000-000000000009") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000036"), "Lakhisarai", "लखीसराय", "lakhisarai", true, new Guid("00000000-0000-4000-2000-000000000009") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000037"), "Begusarai", "बेगूसराय", "begusarai", true, new Guid("00000000-0000-4000-2000-000000000009") });
        migrationBuilder.InsertData("Districts", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId" }, new object[] { new Guid("00000000-0000-4000-3000-000000000038"), "Sheikhpura", "शेखपुरा", "sheikhpura", true, new Guid("00000000-0000-4000-2000-000000000009") });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000001"), "Politics", "राजनीति", "politics", true, 1 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000002"), "Crime", "अपराध", "crime", true, 2 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000003"), "Education", "शिक्षा", "education", true, 3 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000004"), "Jobs", "रोजगार", "jobs", true, 4 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000005"), "Health", "स्वास्थ्य", "health", true, 5 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000006"), "Agriculture", "कृषि", "agriculture", true, 6 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000007"), "Business", "व्यापार", "business", true, 7 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000008"), "Sports", "खेल", "sports", true, 8 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000009"), "Entertainment", "मनोरंजन", "entertainment", true, 9 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000010"), "Technology", "टेक्नोलॉजी", "technology", true, 10 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000011"), "Weather", "मौसम", "weather", true, 11 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000012"), "Civic Affairs", "जनसमस्याएं", "civic-affairs", true, 12 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000013"), "Culture", "संस्कृति", "culture", true, 13 });
        migrationBuilder.InsertData("NewsCategories", new[] { "Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder" }, new object[] { new Guid("00000000-0000-4000-7000-000000000014"), "General", "सामान्य", "general", true, 14 });
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("NewsCategories");
        migrationBuilder.DropTable("Localities");
        migrationBuilder.DropTable("Blocks");
        migrationBuilder.DropTable("Subdivisions");
        migrationBuilder.DropTable("Districts");
        migrationBuilder.DropTable("Divisions");
        migrationBuilder.DropTable("States");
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
    }
}
