CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000100_InitialAuthentication') THEN
    CREATE TABLE "Users" (
        "Id" uuid NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "DisplayName" character varying(120) NOT NULL,
        "Email" character varying(254) NOT NULL,
        "IsActive" boolean NOT NULL,
        "NormalizedEmail" character varying(254) NOT NULL,
        "PasswordHash" text NOT NULL,
        "Role" character varying(32) NOT NULL,
        CONSTRAINT "PK_Users" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000100_InitialAuthentication') THEN
    CREATE TABLE "RefreshTokens" (
        "Id" uuid NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "FamilyId" uuid NOT NULL,
        "RevokedAt" timestamp with time zone,
        "TokenHash" character varying(64) NOT NULL,
        "UserId" uuid NOT NULL,
        CONSTRAINT "PK_RefreshTokens" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_RefreshTokens_Users_UserId" FOREIGN KEY ("UserId") REFERENCES "Users" ("Id") ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000100_InitialAuthentication') THEN
    CREATE UNIQUE INDEX "IX_Users_NormalizedEmail" ON "Users" ("NormalizedEmail");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000100_InitialAuthentication') THEN
    CREATE INDEX "IX_RefreshTokens_FamilyId" ON "RefreshTokens" ("FamilyId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000100_InitialAuthentication') THEN
    CREATE UNIQUE INDEX "IX_RefreshTokens_TokenHash" ON "RefreshTokens" ("TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000100_InitialAuthentication') THEN
    CREATE INDEX "IX_RefreshTokens_UserId" ON "RefreshTokens" ("UserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000100_InitialAuthentication') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000100_InitialAuthentication', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE TABLE "States" (
        "Id" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "NameHindi" character varying(120) NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "IsActive" boolean NOT NULL,
        CONSTRAINT "PK_States" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE UNIQUE INDEX "IX_States_Slug" ON "States" ("Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE TABLE "Divisions" (
        "Id" uuid NOT NULL,
        "StateId" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "NameHindi" character varying(120) NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "IsActive" boolean NOT NULL,
        CONSTRAINT "PK_Divisions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Divisions_States_StateId" FOREIGN KEY ("StateId") REFERENCES "States" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE UNIQUE INDEX "IX_Divisions_StateId_Slug" ON "Divisions" ("StateId", "Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE TABLE "Districts" (
        "Id" uuid NOT NULL,
        "DivisionId" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "NameHindi" character varying(120) NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "IsActive" boolean NOT NULL,
        CONSTRAINT "PK_Districts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Districts_Divisions_DivisionId" FOREIGN KEY ("DivisionId") REFERENCES "Divisions" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE UNIQUE INDEX "IX_Districts_DivisionId_Slug" ON "Districts" ("DivisionId", "Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE TABLE "Subdivisions" (
        "Id" uuid NOT NULL,
        "DistrictId" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "NameHindi" character varying(120) NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "IsActive" boolean NOT NULL,
        CONSTRAINT "PK_Subdivisions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Subdivisions_Districts_DistrictId" FOREIGN KEY ("DistrictId") REFERENCES "Districts" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE UNIQUE INDEX "IX_Subdivisions_DistrictId_Slug" ON "Subdivisions" ("DistrictId", "Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE TABLE "Blocks" (
        "Id" uuid NOT NULL,
        "SubdivisionId" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "NameHindi" character varying(120) NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "IsActive" boolean NOT NULL,
        CONSTRAINT "PK_Blocks" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Blocks_Subdivisions_SubdivisionId" FOREIGN KEY ("SubdivisionId") REFERENCES "Subdivisions" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE UNIQUE INDEX "IX_Blocks_SubdivisionId_Slug" ON "Blocks" ("SubdivisionId", "Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE TABLE "Localities" (
        "Id" uuid NOT NULL,
        "BlockId" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "NameHindi" character varying(120) NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "IsActive" boolean NOT NULL,
        CONSTRAINT "PK_Localities" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Localities_Blocks_BlockId" FOREIGN KEY ("BlockId") REFERENCES "Blocks" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE UNIQUE INDEX "IX_Localities_BlockId_Slug" ON "Localities" ("BlockId", "Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE TABLE "NewsCategories" (
        "Id" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "NameHindi" character varying(120) NOT NULL,
        "Slug" character varying(120) NOT NULL,
        "IsActive" boolean NOT NULL,
        "SortOrder" integer NOT NULL,
        CONSTRAINT "PK_NewsCategories" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    CREATE UNIQUE INDEX "IX_NewsCategories_Slug" ON "NewsCategories" ("Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "States" ("Id", "Name", "NameHindi", "Slug", "IsActive")
    VALUES ('00000000-0000-4000-1000-000000000001', 'Bihar', 'बिहार', 'bihar', TRUE);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000001', 'Patna', 'पटना', 'patna', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000001', 'Patna', 'पटना', 'patna', TRUE, '00000000-0000-4000-2000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000002', 'Nalanda', 'नालंदा', 'nalanda', TRUE, '00000000-0000-4000-2000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000003', 'Bhojpur', 'भोजपुर', 'bhojpur', TRUE, '00000000-0000-4000-2000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000004', 'Rohtas', 'रोहतास', 'rohtas', TRUE, '00000000-0000-4000-2000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000005', 'Buxar', 'बक्सर', 'buxar', TRUE, '00000000-0000-4000-2000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000006', 'Kaimur', 'कैमूर', 'kaimur', TRUE, '00000000-0000-4000-2000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000002', 'Saran', 'सारण', 'saran', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000007', 'Saran', 'सारण', 'saran', TRUE, '00000000-0000-4000-2000-000000000002');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000008', 'Siwan', 'सीवान', 'siwan', TRUE, '00000000-0000-4000-2000-000000000002');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000009', 'Gopalganj', 'गोपालगंज', 'gopalganj', TRUE, '00000000-0000-4000-2000-000000000002');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000003', 'Tirhut', 'तिरहुत', 'tirhut', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000010', 'Muzaffarpur', 'मुजफ्फरपुर', 'muzaffarpur', TRUE, '00000000-0000-4000-2000-000000000003');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000011', 'West Champaran', 'पश्चिम चंपारण', 'west-champaran', TRUE, '00000000-0000-4000-2000-000000000003');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000012', 'East Champaran', 'पूर्वी चंपारण', 'east-champaran', TRUE, '00000000-0000-4000-2000-000000000003');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000013', 'Sitamarhi', 'सीतामढ़ी', 'sitamarhi', TRUE, '00000000-0000-4000-2000-000000000003');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000014', 'Sheohar', 'शिवहर', 'sheohar', TRUE, '00000000-0000-4000-2000-000000000003');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000015', 'Vaishali', 'वैशाली', 'vaishali', TRUE, '00000000-0000-4000-2000-000000000003');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000004', 'Purnia', 'पूर्णिया', 'purnia', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000016', 'Purnia', 'पूर्णिया', 'purnia', TRUE, '00000000-0000-4000-2000-000000000004');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000017', 'Katihar', 'कटिहार', 'katihar', TRUE, '00000000-0000-4000-2000-000000000004');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000018', 'Kishanganj', 'किशनगंज', 'kishanganj', TRUE, '00000000-0000-4000-2000-000000000004');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000019', 'Araria', 'अररिया', 'araria', TRUE, '00000000-0000-4000-2000-000000000004');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000005', 'Bhagalpur', 'भागलपुर', 'bhagalpur', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000020', 'Bhagalpur', 'भागलपुर', 'bhagalpur', TRUE, '00000000-0000-4000-2000-000000000005');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000021', 'Banka', 'बांका', 'banka', TRUE, '00000000-0000-4000-2000-000000000005');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000006', 'Darbhanga', 'दरभंगा', 'darbhanga', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000022', 'Darbhanga', 'दरभंगा', 'darbhanga', TRUE, '00000000-0000-4000-2000-000000000006');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000023', 'Madhubani', 'मधुबनी', 'madhubani', TRUE, '00000000-0000-4000-2000-000000000006');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000024', 'Samastipur', 'समस्तीपुर', 'samastipur', TRUE, '00000000-0000-4000-2000-000000000006');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000007', 'Kosi', 'कोसी', 'kosi', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000025', 'Saharsa', 'सहरसा', 'saharsa', TRUE, '00000000-0000-4000-2000-000000000007');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000026', 'Madhepura', 'मधेपुरा', 'madhepura', TRUE, '00000000-0000-4000-2000-000000000007');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000027', 'Supaul', 'सुपौल', 'supaul', TRUE, '00000000-0000-4000-2000-000000000007');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000008', 'Magadh', 'मगध', 'magadh', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000028', 'Gaya', 'गया', 'gaya', TRUE, '00000000-0000-4000-2000-000000000008');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000029', 'Nawada', 'नवादा', 'nawada', TRUE, '00000000-0000-4000-2000-000000000008');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000030', 'Jehanabad', 'जहानाबाद', 'jehanabad', TRUE, '00000000-0000-4000-2000-000000000008');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000031', 'Aurangabad', 'औरंगाबाद', 'aurangabad', TRUE, '00000000-0000-4000-2000-000000000008');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000032', 'Arwal', 'अरवल', 'arwal', TRUE, '00000000-0000-4000-2000-000000000008');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Divisions" ("Id", "Name", "NameHindi", "Slug", "IsActive", "StateId")
    VALUES ('00000000-0000-4000-2000-000000000009', 'Munger', 'मुंगेर', 'munger', TRUE, '00000000-0000-4000-1000-000000000001');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000033', 'Munger', 'मुंगेर', 'munger', TRUE, '00000000-0000-4000-2000-000000000009');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000034', 'Jamui', 'जमुई', 'jamui', TRUE, '00000000-0000-4000-2000-000000000009');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000035', 'Khagaria', 'खगड़िया', 'khagaria', TRUE, '00000000-0000-4000-2000-000000000009');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000036', 'Lakhisarai', 'लखीसराय', 'lakhisarai', TRUE, '00000000-0000-4000-2000-000000000009');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000037', 'Begusarai', 'बेगूसराय', 'begusarai', TRUE, '00000000-0000-4000-2000-000000000009');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "Districts" ("Id", "Name", "NameHindi", "Slug", "IsActive", "DivisionId")
    VALUES ('00000000-0000-4000-3000-000000000038', 'Sheikhpura', 'शेखपुरा', 'sheikhpura', TRUE, '00000000-0000-4000-2000-000000000009');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000001', 'Politics', 'राजनीति', 'politics', TRUE, 1);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000002', 'Crime', 'अपराध', 'crime', TRUE, 2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000003', 'Education', 'शिक्षा', 'education', TRUE, 3);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000004', 'Jobs', 'रोजगार', 'jobs', TRUE, 4);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000005', 'Health', 'स्वास्थ्य', 'health', TRUE, 5);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000006', 'Agriculture', 'कृषि', 'agriculture', TRUE, 6);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000007', 'Business', 'व्यापार', 'business', TRUE, 7);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000008', 'Sports', 'खेल', 'sports', TRUE, 8);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000009', 'Entertainment', 'मनोरंजन', 'entertainment', TRUE, 9);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000010', 'Technology', 'टेक्नोलॉजी', 'technology', TRUE, 10);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000011', 'Weather', 'मौसम', 'weather', TRUE, 11);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000012', 'Civic Affairs', 'जनसमस्याएं', 'civic-affairs', TRUE, 12);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000013', 'Culture', 'संस्कृति', 'culture', TRUE, 13);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "NewsCategories" ("Id", "Name", "NameHindi", "Slug", "IsActive", "SortOrder")
    VALUES ('00000000-0000-4000-7000-000000000014', 'General', 'सामान्य', 'general', TRUE, 14);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000200_RegionAndCategoryMasters') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000200_RegionAndCategoryMasters', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE TABLE "NewsArticles" (
        "Id" uuid NOT NULL,
        "AuthorId" uuid NOT NULL,
        "CategoryId" uuid NOT NULL,
        "DistrictId" uuid,
        "Title" character varying(300) NOT NULL,
        "Slug" character varying(200) NOT NULL,
        "Summary" character varying(1200) NOT NULL,
        "Content" text NOT NULL,
        "SeoTitle" character varying(160) NOT NULL,
        "SeoDescription" character varying(320) NOT NULL,
        "SocialCaption" character varying(2200) NOT NULL,
        "Status" character varying(32) NOT NULL,
        "Origin" character varying(32) NOT NULL,
        "Fingerprint" character varying(64) NOT NULL,
        "IsBreakingNews" boolean NOT NULL,
        "IsFeatured" boolean NOT NULL,
        "EventAt" timestamp with time zone,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "PublishedAt" timestamp with time zone,
        "Version" integer NOT NULL,
        CONSTRAINT "PK_NewsArticles" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_NewsArticles_Users_AuthorId" FOREIGN KEY ("AuthorId") REFERENCES "Users" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_NewsArticles_NewsCategories_CategoryId" FOREIGN KEY ("CategoryId") REFERENCES "NewsCategories" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_NewsArticles_Districts_DistrictId" FOREIGN KEY ("DistrictId") REFERENCES "Districts" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE INDEX "IX_NewsArticles_AuthorId" ON "NewsArticles" ("AuthorId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE INDEX "IX_NewsArticles_CategoryId" ON "NewsArticles" ("CategoryId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE INDEX "IX_NewsArticles_DistrictId" ON "NewsArticles" ("DistrictId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE UNIQUE INDEX "IX_NewsArticles_Slug" ON "NewsArticles" ("Slug");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE UNIQUE INDEX "IX_NewsArticles_Fingerprint" ON "NewsArticles" ("Fingerprint");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE INDEX "IX_NewsArticles_Status_UpdatedAt" ON "NewsArticles" ("Status", "UpdatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE TABLE "NewsArticleSources" (
        "Id" uuid NOT NULL,
        "ArticleId" uuid NOT NULL,
        "Name" character varying(200) NOT NULL,
        "Url" character varying(2048) NOT NULL,
        CONSTRAINT "PK_NewsArticleSources" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_NewsArticleSources_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE UNIQUE INDEX "IX_NewsArticleSources_ArticleId_Url" ON "NewsArticleSources" ("ArticleId", "Url");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE TABLE "NewsRevisions" (
        "Id" uuid NOT NULL,
        "ArticleId" uuid NOT NULL,
        "EditorId" uuid NOT NULL,
        "Version" integer NOT NULL,
        "SnapshotJson" text NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_NewsRevisions" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_NewsRevisions_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_NewsRevisions_Users_EditorId" FOREIGN KEY ("EditorId") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE UNIQUE INDEX "IX_NewsRevisions_ArticleId_Version" ON "NewsRevisions" ("ArticleId", "Version");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    CREATE INDEX "IX_NewsRevisions_EditorId" ON "NewsRevisions" ("EditorId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000300_NewsCmsFoundation') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000300_NewsCmsFoundation', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000400_ArticleTagsAndDistricts') THEN
    ALTER TABLE "NewsArticles" ADD "Tags" text[] NOT NULL DEFAULT ARRAY[]::text[];
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000400_ArticleTagsAndDistricts') THEN
    CREATE TABLE "NewsArticleDistricts" (
        "ArticleId" uuid NOT NULL,
        "DistrictId" uuid NOT NULL,
        CONSTRAINT "PK_NewsArticleDistricts" PRIMARY KEY ("ArticleId", "DistrictId"),
        CONSTRAINT "FK_NewsArticleDistricts_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_NewsArticleDistricts_Districts_DistrictId" FOREIGN KEY ("DistrictId") REFERENCES "Districts" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000400_ArticleTagsAndDistricts') THEN
    CREATE INDEX "IX_NewsArticleDistricts_DistrictId" ON "NewsArticleDistricts" ("DistrictId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000400_ArticleTagsAndDistricts') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000400_ArticleTagsAndDistricts', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000500_MediaLibrary') THEN
    CREATE TABLE "MediaFiles" (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "OriginalName" character varying(240) NOT NULL,
        "AltText" character varying(300) NOT NULL,
        "Credit" character varying(300) NOT NULL,
        "RightsNote" character varying(500) NOT NULL,
        "ContentType" character varying(64) NOT NULL,
        "Width" integer NOT NULL,
        "Height" integer NOT NULL,
        "SizeBytes" bigint NOT NULL,
        "Content" bytea NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_MediaFiles" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_MediaFiles_Users_OwnerId" FOREIGN KEY ("OwnerId") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000500_MediaLibrary') THEN
    CREATE INDEX "IX_MediaFiles_OwnerId_CreatedAt" ON "MediaFiles" ("OwnerId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000500_MediaLibrary') THEN
    ALTER TABLE "NewsArticles" ADD "FeaturedMediaId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000500_MediaLibrary') THEN
    CREATE INDEX "IX_NewsArticles_FeaturedMediaId" ON "NewsArticles" ("FeaturedMediaId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000500_MediaLibrary') THEN
    ALTER TABLE "NewsArticles" ADD CONSTRAINT "FK_NewsArticles_MediaFiles_FeaturedMediaId" FOREIGN KEY ("FeaturedMediaId") REFERENCES "MediaFiles" ("Id") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000500_MediaLibrary') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000500_MediaLibrary', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000600_NewsApprovalWorkflow') THEN
    CREATE TABLE "NewsApprovalHistory" (
        "Id" uuid NOT NULL,
        "ArticleId" uuid NOT NULL,
        "ActorId" uuid NOT NULL,
        "FromStatus" character varying(32) NOT NULL,
        "ToStatus" character varying(32) NOT NULL,
        "Version" integer NOT NULL,
        "Note" character varying(2000) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_NewsApprovalHistory" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_NewsApprovalHistory_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_NewsApprovalHistory_Users_ActorId" FOREIGN KEY ("ActorId") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000600_NewsApprovalWorkflow') THEN
    CREATE UNIQUE INDEX "IX_NewsApprovalHistory_ArticleId_Version" ON "NewsApprovalHistory" ("ArticleId", "Version");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000600_NewsApprovalWorkflow') THEN
    CREATE INDEX "IX_NewsApprovalHistory_ActorId" ON "NewsApprovalHistory" ("ActorId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000600_NewsApprovalWorkflow') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000600_NewsApprovalWorkflow', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000700_NewsIntegration') THEN
    CREATE TABLE "IntegrationApiKeys" (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "Name" character varying(120) NOT NULL,
        "KeyHash" character varying(64) NOT NULL,
        "Prefix" character varying(16) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "RevokedAt" timestamp with time zone,
        CONSTRAINT "PK_IntegrationApiKeys" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_IntegrationApiKeys_Users_OwnerId" FOREIGN KEY ("OwnerId") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000700_NewsIntegration') THEN
    CREATE UNIQUE INDEX "IX_IntegrationApiKeys_KeyHash" ON "IntegrationApiKeys" ("KeyHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000700_NewsIntegration') THEN
    CREATE INDEX "IX_IntegrationApiKeys_OwnerId" ON "IntegrationApiKeys" ("OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000700_NewsIntegration') THEN
    CREATE TABLE "IngestionReceipts" (
        "Id" uuid NOT NULL,
        "ApiKeyId" uuid NOT NULL,
        "ArticleId" uuid NOT NULL,
        "IdempotencyKey" character varying(128) NOT NULL,
        "RequestHash" character varying(64) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_IngestionReceipts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_IngestionReceipts_IntegrationApiKeys_ApiKeyId" FOREIGN KEY ("ApiKeyId") REFERENCES "IntegrationApiKeys" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_IngestionReceipts_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000700_NewsIntegration') THEN
    CREATE UNIQUE INDEX "IX_IngestionReceipts_ApiKeyId_IdempotencyKey" ON "IngestionReceipts" ("ApiKeyId", "IdempotencyKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000700_NewsIntegration') THEN
    CREATE UNIQUE INDEX "IX_IngestionReceipts_ArticleId" ON "IngestionReceipts" ("ArticleId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000700_NewsIntegration') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000700_NewsIntegration', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000800_IngestionAudit') THEN
    CREATE TABLE "IngestionLogs" (
        "Id" uuid NOT NULL,
        "ApiKeyId" uuid NOT NULL,
        "StatusCode" integer NOT NULL,
        "DurationMs" bigint NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_IngestionLogs" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_IngestionLogs_IntegrationApiKeys_ApiKeyId" FOREIGN KEY ("ApiKeyId") REFERENCES "IntegrationApiKeys" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000800_IngestionAudit') THEN
    CREATE INDEX "IX_IngestionLogs_CreatedAt" ON "IngestionLogs" ("CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000800_IngestionAudit') THEN
    CREATE INDEX "IX_IngestionLogs_ApiKeyId" ON "IngestionLogs" ("ApiKeyId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000800_IngestionAudit') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000800_IngestionAudit', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000900_NewsDailyViews') THEN
    CREATE TABLE "NewsDailyViews" (
        "ArticleId" uuid NOT NULL,
        "Day" date NOT NULL,
        "Views" bigint NOT NULL,
        CONSTRAINT "PK_NewsDailyViews" PRIMARY KEY ("ArticleId", "Day"),
        CONSTRAINT "FK_NewsDailyViews_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000900_NewsDailyViews') THEN
    CREATE INDEX "IX_NewsDailyViews_Day" ON "NewsDailyViews" ("Day");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210000900_NewsDailyViews') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210000900_NewsDailyViews', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001000_LocalArticleRegions') THEN
    ALTER TABLE "NewsArticles" ADD "SubdivisionId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001000_LocalArticleRegions') THEN
    CREATE INDEX "IX_NewsArticles_SubdivisionId" ON "NewsArticles" ("SubdivisionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001000_LocalArticleRegions') THEN
    ALTER TABLE "NewsArticles" ADD CONSTRAINT "FK_NewsArticles_Subdivisions_SubdivisionId" FOREIGN KEY ("SubdivisionId") REFERENCES "Subdivisions" ("Id") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001000_LocalArticleRegions') THEN
    ALTER TABLE "NewsArticles" ADD "BlockId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001000_LocalArticleRegions') THEN
    CREATE INDEX "IX_NewsArticles_BlockId" ON "NewsArticles" ("BlockId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001000_LocalArticleRegions') THEN
    ALTER TABLE "NewsArticles" ADD CONSTRAINT "FK_NewsArticles_Blocks_BlockId" FOREIGN KEY ("BlockId") REFERENCES "Blocks" ("Id") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001000_LocalArticleRegions') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210001000_LocalArticleRegions', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    CREATE TABLE "SocialAccounts" (
        "Id" uuid NOT NULL,
        "Platform" character varying(16) NOT NULL,
        "ExternalId" character varying(64) NOT NULL,
        "Name" character varying(120) NOT NULL,
        "EncryptedToken" character varying(8192) NOT NULL,
        "IsActive" boolean NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_SocialAccounts" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    CREATE UNIQUE INDEX "IX_SocialAccounts_Platform_ExternalId" ON "SocialAccounts" ("Platform", "ExternalId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    CREATE TABLE "SocialPosts" (
        "Id" uuid NOT NULL,
        "ArticleId" uuid NOT NULL,
        "AccountId" uuid NOT NULL,
        "CreatedBy" uuid NOT NULL,
        "Status" character varying(24) NOT NULL,
        "Caption" character varying(2200) NOT NULL,
        "ArticleUrl" character varying(2048) NOT NULL,
        "ImageUrl" character varying(2048) NOT NULL,
        "ContainerId" character varying(128) NOT NULL,
        "ExternalPostId" character varying(128) NOT NULL,
        "ErrorCode" character varying(100) NOT NULL,
        "Attempts" integer NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "PublishedAt" timestamp with time zone,
        CONSTRAINT "PK_SocialPosts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_SocialPosts_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_SocialPosts_SocialAccounts_AccountId" FOREIGN KEY ("AccountId") REFERENCES "SocialAccounts" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_SocialPosts_Users_CreatedBy" FOREIGN KEY ("CreatedBy") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    CREATE UNIQUE INDEX "IX_SocialPosts_ArticleId_AccountId" ON "SocialPosts" ("ArticleId", "AccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    CREATE INDEX "IX_SocialPosts_AccountId" ON "SocialPosts" ("AccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    CREATE INDEX "IX_SocialPosts_CreatedBy" ON "SocialPosts" ("CreatedBy");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    CREATE INDEX "IX_SocialPosts_Status_UpdatedAt" ON "SocialPosts" ("Status", "UpdatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001100_SocialPublishing') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210001100_SocialPublishing', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001200_AdvertisementPlacements') THEN
    CREATE TABLE "AdvertisementPlacements" (
        "Key" character varying(64) NOT NULL,
        "Mode" character varying(16) NOT NULL,
        "Enabled" boolean NOT NULL,
        "Title" character varying(160) NOT NULL,
        "Description" character varying(300) NOT NULL,
        "DestinationUrl" character varying(2048) NOT NULL,
        "AdUnitId" character varying(32) NOT NULL,
        "StartsAt" timestamp with time zone,
        "EndsAt" timestamp with time zone,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "Version" integer NOT NULL,
        CONSTRAINT "PK_AdvertisementPlacements" PRIMARY KEY ("Key")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001200_AdvertisementPlacements') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210001200_AdvertisementPlacements', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001300_SiteSettings') THEN
    CREATE TABLE "SiteSettings" (
        "Id" integer NOT NULL,
        "BrandName" character varying(120) NOT NULL,
        "Tagline" character varying(200) NOT NULL,
        "PublisherName" character varying(200) NOT NULL,
        "ContactEmail" character varying(254) NOT NULL,
        "GrievanceEmail" character varying(254) NOT NULL,
        "GrievanceOfficer" character varying(160) NOT NULL,
        "OfficeAddress" character varying(1000) NOT NULL,
        "FacebookUrl" character varying(2048) NOT NULL,
        "InstagramUrl" character varying(2048) NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "Version" integer NOT NULL,
        CONSTRAINT "PK_SiteSettings" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001300_SiteSettings') THEN
    CREATE TABLE "SitePolicies" (
        "Key" character varying(64) NOT NULL,
        "Title" character varying(160) NOT NULL,
        "Body" character varying(30000) NOT NULL,
        "IsPublished" boolean NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "Version" integer NOT NULL,
        CONSTRAINT "PK_SitePolicies" PRIMARY KEY ("Key")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001300_SiteSettings') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210001300_SiteSettings', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE TABLE "Grievances" (
        "Id" uuid NOT NULL,
        "ArticleId" uuid,
        "ReferenceHash" character varying(64) NOT NULL,
        "Email" character varying(254) NOT NULL,
        "Kind" character varying(20) NOT NULL,
        "Message" character varying(4000) NOT NULL,
        "Status" character varying(20) NOT NULL,
        "Resolution" character varying(2000) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "Version" integer NOT NULL,
        CONSTRAINT "PK_Grievances" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_Grievances_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE UNIQUE INDEX "IX_Grievances_ReferenceHash" ON "Grievances" ("ReferenceHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE INDEX "IX_Grievances_ArticleId" ON "Grievances" ("ArticleId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE INDEX "IX_Grievances_Status_CreatedAt" ON "Grievances" ("Status", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE TABLE "GrievanceEvents" (
        "Id" uuid NOT NULL,
        "GrievanceId" uuid NOT NULL,
        "ActorId" uuid NOT NULL,
        "Status" character varying(20) NOT NULL,
        "Note" character varying(2000) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_GrievanceEvents" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_GrievanceEvents_Grievances_GrievanceId" FOREIGN KEY ("GrievanceId") REFERENCES "Grievances" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_GrievanceEvents_Users_ActorId" FOREIGN KEY ("ActorId") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE INDEX "IX_GrievanceEvents_GrievanceId_CreatedAt" ON "GrievanceEvents" ("GrievanceId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE INDEX "IX_GrievanceEvents_ActorId" ON "GrievanceEvents" ("ActorId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE TABLE "ArticleCorrections" (
        "Id" uuid NOT NULL,
        "ArticleId" uuid NOT NULL,
        "ActorId" uuid NOT NULL,
        "Notice" character varying(2000) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_ArticleCorrections" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_ArticleCorrections_NewsArticles_ArticleId" FOREIGN KEY ("ArticleId") REFERENCES "NewsArticles" ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_ArticleCorrections_Users_ActorId" FOREIGN KEY ("ActorId") REFERENCES "Users" ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE INDEX "IX_ArticleCorrections_ArticleId_CreatedAt" ON "ArticleCorrections" ("ArticleId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    CREATE INDEX "IX_ArticleCorrections_ActorId" ON "ArticleCorrections" ("ActorId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261210001400_EditorialGrievances') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261210001400_EditorialGrievances', '10.0.16');
    END IF;
END $EF$;
COMMIT;

