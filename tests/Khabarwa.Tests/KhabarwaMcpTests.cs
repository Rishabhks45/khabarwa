extern alias KhabarwaMcp;

using System.Buffers.Text;
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Khabarwa.Api.Controllers;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Mcp;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Auth;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using SkiaSharp;
using Xunit;
using McpCli = KhabarwaMcp::Khabarwa.Mcp.Cli.KeyManagementCli;
using McpCallerKeyStore = KhabarwaMcp::Khabarwa.Mcp.Security.CallerKeyStore;
using McpOptions = KhabarwaMcp::Khabarwa.Mcp.Options.McpOptions;
using McpProgram = KhabarwaMcp::Program;

namespace Khabarwa.Tests;

public sealed class KhabarwaMcpTests
{
    private const string TestIntegrationApiKey = "khb_test_integration_secret_001";
    private const string TestCallerSecret = "khm_test_caller_secret_draft_001";
    private const string DisabledCallerSecret = "khm_test_caller_secret_disabled_002";
    private const string PublishCallerSecret = "khm_test_caller_secret_publish_003";

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    [Fact]
    public async Task Health_live_succeeds_unauthenticated_and_mcp_rejects_unauthenticated_callers()
    {
        var handler = new FakeKhabarwaApiHandler(TestIntegrationApiKey);
        await using var app = CreateMcpFactory(handler);
        using var client = app.CreateClient();

        using var liveResponse = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);
        Assert.True(liveResponse.Headers.CacheControl?.NoStore);
        using var liveDoc = JsonDocument.Parse(await liveResponse.Content.ReadAsStringAsync());
        Assert.Equal("live", liveDoc.RootElement.GetProperty("status").GetString());

        using var unauthMcp = await PostJsonRpcAsync(client, bearerToken: null, "tools/list", new { });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthMcp.StatusCode);

        using var wrongScheme = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "ping" })
        };
        wrongScheme.Headers.Authorization = new AuthenticationHeaderValue("Basic", "dXNlcjpwYXNz");
        using var wrongSchemeResponse = await client.SendAsync(wrongScheme);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongSchemeResponse.StatusCode);
        Assert.Empty(handler.ObservedRequests);

        using var badToken = await PostJsonRpcAsync(client, "khm_unknown_token_xyz", "ping", new { });
        Assert.Equal(HttpStatusCode.Unauthorized, badToken.StatusCode);
        Assert.All(handler.ObservedRequests, r => Assert.Equal("/api/v1/integration/mcp/verify-caller", r.Path));
    }

    [Fact]
    public async Task Dynamic_db_verify_caller_enforces_enabled_draft_mode_revocation_and_no_local_fallback_on_403()
    {
        const string dbDraftSecret = "khm_db_draft_active_001";
        const string dbDisabledSecret = "khm_db_disabled_002";
        const string dbPublishSecret = "khm_db_publish_003";
        const string dbRevokedSecret = "khm_db_revoked_004";
        const string dbExpiredSecret = "khm_db_expired_005";

        var handler = new FakeKhabarwaApiHandler(TestIntegrationApiKey);
        handler.SeedDbCallerKey("db-draft", "DB Draft Key", dbDraftSecret, isEnabled: true, McpKeyAccessMode.Draft);
        handler.SeedDbCallerKey("db-disabled", "DB Disabled Key", dbDisabledSecret, isEnabled: false, McpKeyAccessMode.Draft);
        handler.SeedDbCallerKey("db-publish", "DB Publish Key", dbPublishSecret, isEnabled: true, McpKeyAccessMode.Publish);
        handler.SeedDbCallerKey("db-revoked", "DB Revoked Key", dbRevokedSecret, isEnabled: true, McpKeyAccessMode.Draft, revoked: true);
        handler.SeedDbCallerKey("db-expired", "DB Expired Key", dbExpiredSecret, isEnabled: true, McpKeyAccessMode.Draft, expired: true);

        // Also seed dbPublishSecret & dbDisabledSecret in local CallerKeys as enabled+draft to verify DB 403 NEVER falls back to local keys.
        await using var app = CreateMcpFactory(handler, extraLocalCallerSecrets:
        [
            ("shadow-disabled", dbDisabledSecret, true, McpKeyAccessMode.Draft),
            ("shadow-publish", dbPublishSecret, true, McpKeyAccessMode.Draft)
        ]);
        using var client = app.CreateClient();

        using (var okResp = await PostJsonRpcAsync(client, dbDraftSecret, "ping", new { }))
            Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        using (var disabledResp = await PostJsonRpcAsync(client, dbDisabledSecret, "ping", new { }))
            Assert.Equal(HttpStatusCode.Forbidden, disabledResp.StatusCode);

        using (var publishResp = await PostJsonRpcAsync(client, dbPublishSecret, "ping", new { }))
            Assert.Equal(HttpStatusCode.Forbidden, publishResp.StatusCode);

        using (var revokedResp = await PostJsonRpcAsync(client, dbRevokedSecret, "ping", new { }))
            Assert.Equal(HttpStatusCode.Unauthorized, revokedResp.StatusCode);

        using (var expiredResp = await PostJsonRpcAsync(client, dbExpiredSecret, "ping", new { }))
            Assert.Equal(HttpStatusCode.Unauthorized, expiredResp.StatusCode);

        // Secret scrubbing when verify-caller fails with an exception or upstream error mentioning both secrets
        const string callerLeakSecret = "khm_caller_leak_secret_777";
        const string integrationLeakSecret = "khb_integration_leak_secret_888";
        var scrubHandler = new FakeKhabarwaApiHandler(integrationLeakSecret)
        {
            NextVerifyCallerException = new HttpRequestException(
                $"Verify failure IntegrationApiKey={integrationLeakSecret} Bearer {callerLeakSecret} secret={callerLeakSecret}")
        };
        await using var scrubApp = CreateMcpFactory(scrubHandler, integrationApiKey: integrationLeakSecret);
        using var scrubClient = scrubApp.CreateClient();

        using var scrubExResp = await PostJsonRpcAsync(scrubClient, callerLeakSecret, "ping", new { });
        Assert.Equal(HttpStatusCode.BadGateway, scrubExResp.StatusCode);
        var exBody = await scrubExResp.Content.ReadAsStringAsync();
        Assert.Contains("[REDACTED]", exBody, StringComparison.Ordinal);
        Assert.DoesNotContain(integrationLeakSecret, exBody, StringComparison.Ordinal);
        Assert.DoesNotContain(callerLeakSecret, exBody, StringComparison.Ordinal);

        scrubHandler.NextVerifyCallerException = null;
        scrubHandler.NextVerifyCallerErrorResponse = (
            HttpStatusCode.InternalServerError,
            JsonSerializer.Serialize(new
            {
                title = "Verify error",
                detail = $"Leaked {integrationLeakSecret} and {callerLeakSecret}"
            }));

        using var scrubHttpResp = await PostJsonRpcAsync(scrubClient, callerLeakSecret, "ping", new { });
        Assert.Equal(HttpStatusCode.InternalServerError, scrubHttpResp.StatusCode);
        var httpBody = await scrubHttpResp.Content.ReadAsStringAsync();
        Assert.Contains("[REDACTED]", httpBody, StringComparison.Ordinal);
        Assert.DoesNotContain(integrationLeakSecret, httpBody, StringComparison.Ordinal);
        Assert.DoesNotContain(callerLeakSecret, httpBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disabled_and_publish_mode_keys_return_403_and_key_cli_lifecycle_works()
    {
        var tempDir = Directory.CreateTempSubdirectory("khabarwa-mcp-keys-");
        var keysFile = Path.Combine(tempDir.FullName, "mcp-keys.json");
        try
        {
            var handler = new FakeKhabarwaApiHandler(TestIntegrationApiKey);
            await using var app = CreateMcpFactory(handler, keysFilePath: keysFile);
            using var client = app.CreateClient();

            // Inline disabled key -> 403
            using var disabledResp = await PostJsonRpcAsync(client, DisabledCallerSecret, "ping", new { });
            Assert.Equal(HttpStatusCode.Forbidden, disabledResp.StatusCode);

            // Inline publish-mode key (bound from string "publish" via IConfiguration) -> 403
            using var publishResp = await PostJsonRpcAsync(client, PublishCallerSecret, "ping", new { });
            Assert.Equal(HttpStatusCode.Forbidden, publishResp.StatusCode);

            // Create key via CLI
            var createOut = new StringWriter();
            var createErr = new StringWriter();
            var cliOptions = new McpOptions { KeysFilePath = keysFile };
            var createExit = McpCli.Run(["--create-key", "--name", "scheduler-bot", "--keys-file", keysFile], cliOptions, createOut, createErr);
            Assert.Equal(0, createExit);
            Assert.Equal(string.Empty, createErr.ToString());

            using var createdDoc = JsonDocument.Parse(createOut.ToString());
            var keyId = createdDoc.RootElement.GetProperty("id").GetString()!;
            var rawKey = createdDoc.RootElement.GetProperty("key").GetString()!;
            Assert.StartsWith("khm_", rawKey, StringComparison.Ordinal);
            Assert.True(createdDoc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.Equal("draft", createdDoc.RootElement.GetProperty("accessMode").GetString());

            // List keys via CLI (must expose prefix only, never raw secret)
            var listOut = new StringWriter();
            var listErr = new StringWriter();
            Assert.Equal(0, McpCli.Run(["--list-keys"], cliOptions, listOut, listErr));
            Assert.DoesNotContain(rawKey, listOut.ToString(), StringComparison.Ordinal);
            using var listDoc = JsonDocument.Parse(listOut.ToString());
            var listed = Assert.Single(listDoc.RootElement.EnumerateArray());
            Assert.Equal(keyId, listed.GetProperty("id").GetString());
            Assert.Equal("draft", listed.GetProperty("accessMode").GetString());

            // Created draft key works against /mcp (via local fallback when verify-caller returns 401)
            using (var okResp = await PostJsonRpcAsync(client, rawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

            // Disable via CLI -> immediately rejected 403
            var toggleOut = new StringWriter();
            var toggleErr = new StringWriter();
            Assert.Equal(0, McpCli.Run(["--disable-key", keyId], cliOptions, toggleOut, toggleErr));
            using (var disabledCliResp = await PostJsonRpcAsync(client, rawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.Forbidden, disabledCliResp.StatusCode);

            // Re-enable via CLI -> works 200 again
            toggleOut = new StringWriter();
            Assert.Equal(0, McpCli.Run(["--enable-key", "--name", "scheduler-bot"], cliOptions, toggleOut, toggleErr));
            using (var enabledCliResp = await PostJsonRpcAsync(client, rawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.OK, enabledCliResp.StatusCode);

            // Set mode to publish via CLI -> rejected 403
            toggleOut = new StringWriter();
            Assert.Equal(0, McpCli.Run(["--set-mode", "scheduler-bot", "publish"], cliOptions, toggleOut, toggleErr));
            using var modePublishDoc = JsonDocument.Parse(toggleOut.ToString());
            Assert.Equal("publish", modePublishDoc.RootElement.GetProperty("accessMode").GetString());
            Assert.Equal(McpKeyAccessMode.Publish, Assert.Single(McpCallerKeyStore.LoadFromFile(keysFile)).AccessMode);
            using (var publishCliResp = await PostJsonRpcAsync(client, rawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.Forbidden, publishCliResp.StatusCode);

            // Set mode back to draft via CLI -> works 200 again
            toggleOut = new StringWriter();
            Assert.Equal(0, McpCli.Run(["--set-mode", keyId, "draft"], cliOptions, toggleOut, toggleErr));
            Assert.Equal(McpKeyAccessMode.Draft, Assert.Single(McpCallerKeyStore.LoadFromFile(keysFile)).AccessMode);
            using (var draftCliResp = await PostJsonRpcAsync(client, rawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.OK, draftCliResp.StatusCode);
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Tools_list_exposes_only_five_draft_tools_and_disallowed_tools_are_rejected()
    {
        var handler = new FakeKhabarwaApiHandler(TestIntegrationApiKey);
        await using var app = CreateMcpFactory(handler);
        using var client = app.CreateClient();

        using var initResp = await PostJsonRpcAsync(client, TestCallerSecret, "initialize", new
        {
            protocolVersion = "2025-03-26",
            clientInfo = new { name = "test-client", version = "1.0" }
        });
        Assert.Equal(HttpStatusCode.OK, initResp.StatusCode);
        using var initDoc = await ReadJsonAsync(initResp);
        Assert.Equal("khabarwa-mcp", initDoc.RootElement.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString());

        using var listResp = await PostJsonRpcAsync(client, TestCallerSecret, "tools/list", new { });
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        using var listDoc = await ReadJsonAsync(listResp);
        var toolNames = listDoc.RootElement
            .GetProperty("result")
            .GetProperty("tools")
            .EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()!)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            [
                "check_duplicate",
                "get_draft_status",
                "get_english_translation",
                "list_categories",
                "list_my_drafts",
                "list_regions",
                "list_social_accounts",
                "resolve_region",
                "save_english_translation",
                "save_facebook_post_draft",
                "search_media",
                "search_recent_articles",
                "submit_news_draft",
                "update_news_draft",
                "upload_media"
            ],
            toolNames);

        foreach (var forbiddenTool in new[] { "publish", "approve", "publish_news", "approve_news", "delete_news", "unknown_tool" })
        {
            using var callResp = await PostJsonRpcAsync(client, TestCallerSecret, "tools/call", new
            {
                name = forbiddenTool,
                arguments = new { }
            });
            Assert.Equal(HttpStatusCode.OK, callResp.StatusCode);
            using var callDoc = await ReadJsonAsync(callResp);
            var error = callDoc.RootElement.GetProperty("error");
            Assert.Equal(-32602, error.GetProperty("code").GetInt32());
            Assert.Contains("Unknown tool", error.GetProperty("message").GetString(), StringComparison.Ordinal);
        }

        Assert.All(handler.ObservedRequests, r => Assert.Equal("/api/v1/integration/mcp/verify-caller", r.Path));
    }

    [Fact]
    public async Task Read_and_status_tools_inject_server_side_api_key_and_never_forward_bearer_secret()
    {
        var handler = new FakeKhabarwaApiHandler(TestIntegrationApiKey);
        await using var app = CreateMcpFactory(handler);
        using var client = app.CreateClient();

        // list_regions (default districts)
        using (var resp = await CallToolAsync(client, TestCallerSecret, "list_regions", new { }))
        {
            var structured = AssertToolSuccess(resp);
            var regions = structured.GetProperty("regions").EnumerateArray().ToList();
            Assert.Single(regions);
            Assert.Equal(handler.PatnaDistrict.Id, regions[0].GetProperty("id").GetGuid());
        }

        // list_regions (State -> Division -> District -> Subdivision -> Block)
        using (var stateResp = await CallToolAsync(client, TestCallerSecret, "list_regions", new { level = "State" }))
        {
            var structured = AssertToolSuccess(stateResp);
            var state = Assert.Single(structured.GetProperty("regions").EnumerateArray());
            Assert.Equal("bihar", state.GetProperty("slug").GetString());
        }

        using (var divResp = await CallToolAsync(client, TestCallerSecret, "list_regions", new { level = "Division", parentId = handler.BiharState.Id }))
        {
            var structured = AssertToolSuccess(divResp);
            var division = Assert.Single(structured.GetProperty("regions").EnumerateArray());
            Assert.Equal(handler.PatnaDivision.Id, division.GetProperty("id").GetGuid());
        }

        using (var subResp = await CallToolAsync(client, TestCallerSecret, "list_regions", new { level = "Subdivision", parentId = handler.PatnaDistrict.Id }))
        {
            var structured = AssertToolSuccess(subResp);
            var sub = Assert.Single(structured.GetProperty("regions").EnumerateArray());
            Assert.Equal(handler.PatnaSadarSubdivision.Id, sub.GetProperty("id").GetGuid());
        }

        using (var blockResp = await CallToolAsync(client, TestCallerSecret, "list_regions", new { level = "Block", parentId = handler.PatnaSadarSubdivision.Id }))
        {
            var structured = AssertToolSuccess(blockResp);
            var block = Assert.Single(structured.GetProperty("regions").EnumerateArray());
            Assert.Equal(handler.PhulwariBlock.Id, block.GetProperty("id").GetGuid());
        }

        // list_categories
        using (var catResp = await CallToolAsync(client, TestCallerSecret, "list_categories", new { }))
        {
            var structured = AssertToolSuccess(catResp);
            var category = Assert.Single(structured.GetProperty("categories").EnumerateArray());
            Assert.Equal(handler.ActiveCategory.Id, category.GetProperty("id").GetGuid());
        }

        // check_duplicate (clean story)
        using (var dupResp = await CallToolAsync(client, TestCallerSecret, "check_duplicate", new
        {
            title = "पटना में नई सड़क परियोजना को मंजूरी",
            slug = "patna-new-road-project-approval",
            categoryId = handler.ActiveCategory.Id,
            districtId = handler.PatnaDistrict.Id,
            sources = new[] { new { name = "Official Portal", url = "https://example.test/road-project" } }
        }))
        {
            var structured = AssertToolSuccess(dupResp);
            Assert.False(structured.GetProperty("exactHeadline").GetBoolean());
            Assert.False(structured.GetProperty("existingSlug").GetBoolean());
            Assert.False(structured.GetProperty("sharedSource").GetBoolean());
        }

        // get_draft_status
        var seededDraftId = handler.SeedExistingDraft("seeded-draft-1", "PendingApproval");
        using (var statusResp = await CallToolAsync(client, TestCallerSecret, "get_draft_status", new { id = seededDraftId }))
        {
            var structured = AssertToolSuccess(statusResp);
            Assert.Equal(seededDraftId, structured.GetProperty("articleId").GetGuid());
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
        }

        Assert.NotEmpty(handler.ObservedRequests);
        Assert.All(handler.ObservedRequests, req =>
        {
            Assert.Equal(TestIntegrationApiKey, req.ApiKey);
            Assert.Null(req.AuthorizationHeader);
        });
    }

    [Fact]
    public async Task Submit_news_draft_creates_pending_draft_replays_idempotently_and_rejects_conflicts_and_duplicates()
    {
        var handler = new FakeKhabarwaApiHandler(TestIntegrationApiKey);
        await using var app = CreateMcpFactory(handler);
        using var client = app.CreateClient();

        var draftArgs = CreateValidDraftArguments(
            handler,
            idempotencyKey: "bihar-20261214-patna-metro",
            slug: "patna-metro-launch-test",
            title: "पटना में नई मेट्रो लाइन का शुभारंभ",
            content: "बिहार की राजधानी पटना में आज नई मेट्रो लाइन का औपचारिक शुभारंभ किया गया।",
            sourceUrl: "https://example.test/patna-metro-launch");

        // Initial submission -> PendingApproval, replayed == false
        Guid articleId;
        using (var submitResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", draftArgs))
        {
            var structured = AssertToolSuccess(submitResp);
            articleId = structured.GetProperty("articleId").GetGuid();
            Assert.NotEqual(Guid.Empty, articleId);
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            Assert.False(structured.GetProperty("replayed").GetBoolean());
            Assert.Equal(JsonValueKind.Null, structured.GetProperty("publicUrl").ValueKind);
        }

        var ingestHeaders = Assert.Single(handler.ObservedRequests, r => r.Path == "/api/v1/integration/news/ingest");
        Assert.Equal(TestIntegrationApiKey, ingestHeaders.ApiKey);
        Assert.Equal("bihar-20261214-patna-metro", ingestHeaders.IdempotencyKey);
        Assert.NotNull(handler.LastIngestedPayload);
        Assert.Equal(0, handler.LastIngestedPayload!.Article.Version);
        Assert.Null(handler.LastIngestedPayload.Article.FeaturedMediaId);

        // Verify draft is absent from public feed
        Assert.Empty(handler.PublicFeed);
        using (var publicApi = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://khabarwa.test") })
        {
            var latestPage = await publicApi.GetFromJsonAsync<PublicNewsPage>("/api/v1/news/latest");
            Assert.NotNull(latestPage);
            Assert.Empty(latestPage.Items);
            Assert.Equal(HttpStatusCode.NotFound, (await publicApi.GetAsync("/api/v1/news/patna-metro-launch-test")).StatusCode);
        }

        // Identical retry with same idempotencyKey -> exact same articleId, replayed == true
        using (var replayResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", draftArgs))
        {
            var structured = AssertToolSuccess(replayResp);
            Assert.Equal(articleId, structured.GetProperty("articleId").GetGuid());
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            Assert.True(structured.GetProperty("replayed").GetBoolean());
        }

        // Changed payload with same idempotencyKey -> 409 Conflict
        var changedArgs = CreateValidDraftArguments(
            handler,
            idempotencyKey: "bihar-20261214-patna-metro",
            slug: "patna-metro-launch-test",
            title: "पटना में नई मेट्रो लाइन का शुभारंभ",
            content: "पटना मेट्रो परियोजना के दूसरे चरण की बदली हुई खबर।",
            sourceUrl: "https://example.test/patna-metro-launch");

        using (var conflictResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", changedArgs))
        {
            var errText = AssertToolError(conflictResp);
            Assert.Contains("409", errText, StringComparison.Ordinal);
        }

        // Duplicate detection via check_duplicate and upstream 409 on new idempotencyKey with duplicate slug/title
        using (var dupCheckResp = await CallToolAsync(client, TestCallerSecret, "check_duplicate", new
        {
            title = "पटना में नई मेट्रो लाइन का शुभारंभ",
            slug = "patna-metro-launch-test",
            categoryId = handler.ActiveCategory.Id,
            districtId = handler.PatnaDistrict.Id,
            sources = new[] { new { name = "Official Portal", url = "https://example.test/patna-metro-launch" } }
        }))
        {
            var structured = AssertToolSuccess(dupCheckResp);
            Assert.True(structured.GetProperty("exactHeadline").GetBoolean());
            Assert.True(structured.GetProperty("existingSlug").GetBoolean());
            Assert.True(structured.GetProperty("sharedSource").GetBoolean());
        }

        var duplicateNewKeyArgs = CreateValidDraftArguments(
            handler,
            idempotencyKey: "bihar-20261214-patna-metro-dup-2",
            slug: "patna-metro-launch-test",
            title: "पटना में नई मेट्रो लाइन का शुभारंभ",
            content: "बिहार की राजधानी पटना में आज नई मेट्रो लाइन का औपचारिक शुभारंभ किया गया।",
            sourceUrl: "https://example.test/patna-metro-launch");

        using (var dupSubmitResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", duplicateNewKeyArgs))
        {
            var errText = AssertToolError(dupSubmitResp);
            Assert.Contains("409", errText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Submit_news_draft_rejects_invalid_regions_mismatched_hierarchy_missing_sources_and_non_hindi_text()
    {
        var handler = new FakeKhabarwaApiHandler(TestIntegrationApiKey);
        await using var app = CreateMcpFactory(handler);
        using var client = app.CreateClient();

        // 1. Unknown districtId
        var unknownDistrictArgs = CreateValidDraftArguments(handler, "key-invalid-dist", "invalid-dist-slug",
            districtId: Guid.NewGuid());
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", unknownDistrictArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("Invalid or inactive districtId", err, StringComparison.Ordinal);
        }

        // 2. Inactive districtId
        var inactiveDistrictArgs = CreateValidDraftArguments(handler, "key-inactive-dist", "inactive-dist-slug",
            districtId: handler.InactiveDistrict.Id);
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", inactiveDistrictArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("Invalid or inactive districtId", err, StringComparison.Ordinal);
        }

        // 3. Mismatched subdivisionId (belongs to Gaya, not Patna)
        var mismatchedSubArgs = CreateValidDraftArguments(handler, "key-mismatch-sub", "mismatch-sub-slug",
            districtId: handler.PatnaDistrict.Id,
            subdivisionId: handler.OtherDistrictSubdivision.Id);
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", mismatchedSubArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("subdivisionId", err, StringComparison.Ordinal);
        }

        // 4. Mismatched blockId (belongs to another subdivision)
        var mismatchedBlockArgs = CreateValidDraftArguments(handler, "key-mismatch-blk", "mismatch-blk-slug",
            districtId: handler.PatnaDistrict.Id,
            subdivisionId: handler.PatnaSadarSubdivision.Id,
            blockId: handler.OtherSubdivisionBlock.Id);
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", mismatchedBlockArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("blockId", err, StringComparison.Ordinal);
        }

        // 5. blockId without subdivisionId
        var blockWithoutSubArgs = CreateValidDraftArguments(handler, "key-blk-nosub", "blk-nosub-slug",
            districtId: handler.PatnaDistrict.Id,
            subdivisionId: null,
            blockId: handler.PhulwariBlock.Id);
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", blockWithoutSubArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("subdivisionId is required", err, StringComparison.Ordinal);
        }

        // 6. Missing source URLs (empty sources array)
        var emptySourcesArgs = CreateValidDraftArguments(handler, "key-no-sources", "no-sources-slug",
            sources: []);
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", emptySourcesArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("at least 1 verified source", err, StringComparison.Ordinal);
        }

        // 7. Invalid non-http/https source URL
        var badUrlArgs = CreateValidDraftArguments(handler, "key-bad-url", "bad-url-slug",
            sources: [new { name = "FTP", url = "ftp://example.test/file.txt" }]);
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", badUrlArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("http or https URL", err, StringComparison.Ordinal);
        }

        // 8. Non-Hindi headline
        var englishTitleArgs = CreateValidDraftArguments(handler, "key-en-title", "en-title-slug",
            title: "Patna launches new metro corridor today");
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", englishTitleArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("Devanagari Hindi script", err, StringComparison.Ordinal);
        }

        // 9. Non-Hindi body
        var englishBodyArgs = CreateValidDraftArguments(handler, "key-en-body", "en-body-slug",
            content: "This article body is written only in English without Hindi script.");
        using (var resp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", englishBodyArgs))
        {
            var err = AssertToolError(resp);
            Assert.Contains("Devanagari Hindi script", err, StringComparison.Ordinal);
        }

        // None of the invalid submissions should ever reach /api/v1/integration/news/ingest
        Assert.DoesNotContain(handler.ObservedRequests, r => r.Path == "/api/v1/integration/news/ingest");
    }

    [Fact]
    public async Task Upstream_error_responses_and_exceptions_redact_integration_and_bearer_secrets()
    {
        const string integrationSecret = "custom_integration_secret_98765";
        const string leakedBearerToken = "caller_bearer_secret_45678";
        const string leakedKhbToken = "khb_leaked_upstream_token_111";
        const string leakedKhmToken = "khm_leaked_caller_token_222";

        var handler = new FakeKhabarwaApiHandler(integrationSecret)
        {
            NextIngestException = new HttpRequestException(
                $"Upstream transport error using IntegrationApiKey={integrationSecret} X-API-Key: {integrationSecret} Authorization: Bearer {leakedBearerToken}")
        };

        await using var app = CreateMcpFactory(handler, integrationApiKey: integrationSecret);
        using var client = app.CreateClient();

        // 1. Exception containing IntegrationApiKey and Bearer secret is redacted
        var validArgs = CreateValidDraftArguments(handler, "key-redact-ex", "redact-ex-slug");
        using (var exResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", validArgs))
        {
            var errText = AssertToolError(exResp);
            Assert.Contains("[REDACTED]", errText, StringComparison.Ordinal);
            Assert.DoesNotContain(integrationSecret, errText, StringComparison.Ordinal);
            Assert.DoesNotContain(leakedBearerToken, errText, StringComparison.Ordinal);
        }

        // 2. Upstream HTTP 500 error body echoing secrets is redacted
        handler.NextIngestException = null;
        handler.NextIngestErrorResponse = (
            HttpStatusCode.InternalServerError,
            JsonSerializer.Serialize(new
            {
                title = "Upstream failure",
                detail = $"Rejected {integrationSecret} {leakedKhbToken} {leakedKhmToken} Bearer {leakedBearerToken}"
            }));

        using (var httpErrResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", validArgs))
        {
            var errText = AssertToolError(httpErrResp);
            Assert.Contains("[REDACTED]", errText, StringComparison.Ordinal);
            Assert.DoesNotContain(integrationSecret, errText, StringComparison.Ordinal);
            Assert.DoesNotContain(leakedKhbToken, errText, StringComparison.Ordinal);
            Assert.DoesNotContain(leakedKhmToken, errText, StringComparison.Ordinal);
            Assert.DoesNotContain(leakedBearerToken, errText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Api_inprocess_mcp_enforces_auth_draft_only_tools_and_idempotent_submission()
    {
        var fakeBackend = new InMemoryInProcessMcpServices(TestIntegrationApiKey);
        fakeBackend.AddCallerKey(TestCallerSecret, isEnabled: true, McpKeyAccessMode.Draft);
        fakeBackend.AddCallerKey(DisabledCallerSecret, isEnabled: false, McpKeyAccessMode.Draft);
        fakeBackend.AddCallerKey(PublishCallerSecret, isEnabled: true, McpKeyAccessMode.Publish);

        await using var apiApp = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KhabarwaMcp:IntegrationApiKey"] = TestIntegrationApiKey
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMcpKeyService>();
                services.RemoveAll<IIntegrationKeyService>();
                services.RemoveAll<IMasterDataService>();
                services.RemoveAll<INewsIntegrationService>();
                services.RemoveAll<IMediaService>();
                services.RemoveAll<IMcpGateway>();
                services.AddSingleton<IMcpKeyService>(fakeBackend);
                services.AddSingleton<IIntegrationKeyService>(fakeBackend);
                services.AddSingleton<IMasterDataService>(fakeBackend);
                services.AddSingleton<INewsIntegrationService>(fakeBackend);
                services.AddSingleton<IMediaService>(fakeBackend);
                services.AddSingleton<IMcpGateway>(fakeBackend);
            });
        });

        using var client = apiApp.CreateClient();

        // 1. Unauthenticated POST /mcp -> 401 with WWW-Authenticate: Bearer
        using (var unauth = await PostJsonRpcAsync(client, bearerToken: null, "tools/list", new { }))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
            Assert.Contains("Bearer", unauth.Headers.WwwAuthenticate.Select(h => h.Scheme));
        }

        // 2. Disabled MCP key -> 403; Publish key -> 200 (all 17 tools)
        using (var disabledResp = await PostJsonRpcAsync(client, DisabledCallerSecret, "ping", new { }))
            Assert.Equal(HttpStatusCode.Forbidden, disabledResp.StatusCode);

        using (var publishListResp = await PostJsonRpcAsync(client, PublishCallerSecret, "tools/list", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, publishListResp.StatusCode);
            using var publishListDoc = await ReadJsonAsync(publishListResp);
            var publishTools = publishListDoc.RootElement
                .GetProperty("result")
                .GetProperty("tools")
                .EnumerateArray()
                .Select(t => t.GetProperty("name").GetString()!)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(25, publishTools.Length);
            Assert.Contains("get_english_translation", publishTools);
            Assert.Contains("save_english_translation", publishTools);
            Assert.Contains("list_social_accounts", publishTools);
            Assert.Contains("save_facebook_post_draft", publishTools);
            Assert.Contains("list_pending_drafts", publishTools);
            Assert.Contains("get_draft_detail", publishTools);
            Assert.Contains("publish_verified_draft", publishTools);
            Assert.Contains("reject_draft", publishTools);
            Assert.Contains("list_social_posts", publishTools);
            Assert.Contains("publish_social_post", publishTools);
            Assert.Contains("approve_all_drafts", publishTools);
            Assert.Contains("publish_all_drafts", publishTools);
            Assert.Contains("prepare_all_facebook_posts", publishTools);
            Assert.Contains("publish_all_social_posts", publishTools);
        }

        // 3. Valid Draft key -> tools/list exposes ONLY the 15 draft/lookup/media/translation/social-draft tools (no publish/reject tools)
        using (var listResp = await PostJsonRpcAsync(client, TestCallerSecret, "tools/list", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
            using var listDoc = await ReadJsonAsync(listResp);
            var toolNames = listDoc.RootElement
                .GetProperty("result")
                .GetProperty("tools")
                .EnumerateArray()
                .Select(t => t.GetProperty("name").GetString()!)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(
                [
                    "check_duplicate",
                    "get_draft_status",
                    "get_english_translation",
                    "list_categories",
                    "list_my_drafts",
                    "list_regions",
                    "list_social_accounts",
                    "resolve_region",
                    "save_english_translation",
                    "save_facebook_post_draft",
                    "search_media",
                    "search_recent_articles",
                    "submit_news_draft",
                    "update_news_draft",
                    "upload_media"
                ],
                toolNames);
        }

        // 4. Draft key calling any of the 10 Publish-only tools is blocked with 403 Forbidden; unknown tool is rejected -32602
        foreach (var publishOnlyTool in new[] { "list_pending_drafts", "get_draft_detail", "publish_verified_draft", "reject_draft", "list_social_posts", "publish_social_post", "approve_all_drafts", "publish_all_drafts", "prepare_all_facebook_posts", "publish_all_social_posts" })
        {
            using var forbiddenResp = await CallToolAsync(client, TestCallerSecret, publishOnlyTool, new { });
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);
        }

        using (var publishToolResp = await CallToolAsync(client, TestCallerSecret, "publish", new { id = Guid.NewGuid() }))
        {
            Assert.Equal(HttpStatusCode.OK, publishToolResp.StatusCode);
            using var errDoc = await ReadJsonAsync(publishToolResp);
            var err = errDoc.RootElement.GetProperty("error");
            Assert.Equal(-32602, err.GetProperty("code").GetInt32());
            Assert.Contains("Unknown tool", err.GetProperty("message").GetString(), StringComparison.Ordinal);
        }

        // 5. submit_news_draft returns PendingApproval + replayed: false, and retry returns replayed: true
        var args = new
        {
            idempotencyKey = "api-inprocess-bihar-01",
            article = new
            {
                title = "पटना में इन-प्रोसेस एमसीपी ड्राफ्ट परीक्षण",
                slug = "patna-inprocess-mcp-draft-test",
                summary = "पटना में इन-प्रोसेस एमसीपी एकीकरण का संक्षिप्त सारांश।",
                content = "बिहार की राजधानी पटना में सीधे एपीआई होस्ट से ड्राफ्ट जमा करने का परीक्षण।",
                categoryId = fakeBackend.Category.Id,
                districtId = fakeBackend.District.Id,
                seoTitle = "पटना एमसीपी परीक्षण",
                seoDescription = "पटना इन-प्रोसेस एमसीपी परीक्षण विवरण।",
                socialCaption = "पटना एमसीपी समाचार।",
                isBreakingNews = false,
                isFeatured = false,
                sources = new[] { new { name = "Official Portal", url = "https://example.test/inprocess-mcp" } }
            }
        };

        Guid articleId;
        using (var submitResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", args))
        {
            var structured = AssertToolSuccess(submitResp);
            articleId = structured.GetProperty("articleId").GetGuid();
            Assert.NotEqual(Guid.Empty, articleId);
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            Assert.False(structured.GetProperty("replayed").GetBoolean());
        }

        using (var replayResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", args))
        {
            var structured = AssertToolSuccess(replayResp);
            Assert.Equal(articleId, structured.GetProperty("articleId").GetGuid());
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            Assert.True(structured.GetProperty("replayed").GetBoolean());
        }

        // 6. Changed payload with same idempotencyKey -> 409 conflict
        var changedArgs = new
        {
            idempotencyKey = "api-inprocess-bihar-01",
            article = new
            {
                title = "पटना में इन-प्रोसेस एमसीपी ड्राफ्ट परीक्षण",
                slug = "patna-inprocess-mcp-draft-test",
                summary = "पटना में इन-प्रोसेस एमसीपी एकीकरण का संक्षिप्त सारांश।",
                content = "बदला हुआ हिंदी समाचार पाठ जो आईडेम्पोटेंसी टकराव दर्शाता है।",
                categoryId = fakeBackend.Category.Id,
                districtId = fakeBackend.District.Id,
                seoTitle = "पटना एमसीपी परीक्षण",
                seoDescription = "पटना इन-प्रोसेस एमसीपी परीक्षण विवरण।",
                socialCaption = "पटना एमसीपी समाचार।",
                isBreakingNews = false,
                isFeatured = false,
                sources = new[] { new { name = "Official Portal", url = "https://example.test/inprocess-mcp" } }
            }
        };

        using (var conflictResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", changedArgs))
        {
            var errText = AssertToolError(conflictResp);
            Assert.Contains("idempotency key reused with different data", errText, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Api_inprocess_mcp_resolves_default_active_db_key_when_integration_key_omitted_and_fails_clearly_when_missing()
    {
        var fakeBackend = new InMemoryInProcessMcpServices(TestIntegrationApiKey)
        {
            HasDefaultActiveKey = true
        };
        fakeBackend.AddCallerKey(TestCallerSecret, isEnabled: true, McpKeyAccessMode.Draft);

        await using var apiApp = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KhabarwaMcp:IntegrationApiKey"] = string.Empty
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMcpKeyService>();
                services.RemoveAll<IIntegrationKeyService>();
                services.RemoveAll<IMasterDataService>();
                services.RemoveAll<INewsIntegrationService>();
                services.RemoveAll<IMediaService>();
                services.RemoveAll<IMcpGateway>();
                services.AddSingleton<IMcpKeyService>(fakeBackend);
                services.AddSingleton<IIntegrationKeyService>(fakeBackend);
                services.AddSingleton<IMasterDataService>(fakeBackend);
                services.AddSingleton<INewsIntegrationService>(fakeBackend);
                services.AddSingleton<IMediaService>(fakeBackend);
                services.AddSingleton<IMcpGateway>(fakeBackend);
            });
        });

        using var client = apiApp.CreateClient();

        var draftArgs = new
        {
            idempotencyKey = "api-default-db-key-01",
            article = new
            {
                title = "पटना में डिफ़ॉल्ट डेटाबेस कुंजी से एमसीपी परीक्षण",
                slug = "patna-default-db-key-mcp-test",
                summary = "डिफ़ॉल्ट सक्रिय एकीकरण कुंजी के साथ ड्राफ्ट जमा करने का परीक्षण।",
                content = "बिहार की राजधानी पटना में बिना स्टैटिक इंटीग्रेशन कुंजी के डेटाबेस से ड्राफ्ट जमा किया गया।",
                categoryId = fakeBackend.Category.Id,
                districtId = fakeBackend.District.Id,
                seoTitle = "पटना एमसीपी परीक्षण",
                seoDescription = "पटना में डिफ़ॉल्ट डेटाबेस कुंजी परीक्षण।",
                socialCaption = "पटना एमसीपी।",
                isBreakingNews = false,
                isFeatured = false,
                sources = new[] { new { name = "Official Portal", url = "https://example.test/default-db-key" } }
            }
        };

        Guid articleId;
        using (var submitResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", draftArgs))
        {
            var structured = AssertToolSuccess(submitResp);
            articleId = structured.GetProperty("articleId").GetGuid();
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            Assert.False(structured.GetProperty("replayed").GetBoolean());
        }

        using (var statusResp = await CallToolAsync(client, TestCallerSecret, "get_draft_status", new { id = articleId }))
        {
            var structured = AssertToolSuccess(statusResp);
            Assert.Equal(articleId, structured.GetProperty("articleId").GetGuid());
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
        }

        // When no active IntegrationApiKey exists in DB, submit_news_draft & get_draft_status fail with 403 Forbidden
        fakeBackend.HasDefaultActiveKey = false;

        using (var missingSubmitResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", draftArgs))
        {
            Assert.Equal(HttpStatusCode.Forbidden, missingSubmitResp.StatusCode);
            var errBody = await missingSubmitResp.Content.ReadAsStringAsync();
            Assert.Contains("No active IntegrationApiKey", errBody, StringComparison.Ordinal);
        }

        using (var missingStatusResp = await CallToolAsync(client, TestCallerSecret, "get_draft_status", new { id = articleId }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, missingStatusResp.StatusCode);
            var errBody = await missingStatusResp.Content.ReadAsStringAsync();
            Assert.Contains("No active IntegrationApiKey", errBody, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Api_oauth_2_1_pkce_flow_issues_tokens_and_enforces_live_draft_key_state()
    {
        var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var fakeBackend = new InMemoryInProcessMcpServices(TestIntegrationApiKey);
        var draftKeyId = fakeBackend.AddCallerKey(TestCallerSecret, isEnabled: true, McpKeyAccessMode.Draft);
        fakeBackend.AddCallerKey(DisabledCallerSecret, isEnabled: false, McpKeyAccessMode.Draft);
        var publishKeyId = fakeBackend.AddCallerKey(PublishCallerSecret, isEnabled: true, McpKeyAccessMode.Publish);

        var jwtOptions = new JwtOptions { SigningKey = signingKey };
        var inMemoryOAuth = new InMemoryTestMcpOAuthService(
            fakeBackend,
            jwtOptions,
            "admin@example.test",
            "Admin-password-123!");

        await using var apiApp = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SigningKey"] = signingKey,
                ["KhabarwaMcp:IntegrationApiKey"] = TestIntegrationApiKey
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMcpKeyService>();
                services.RemoveAll<IIntegrationKeyService>();
                services.RemoveAll<IMasterDataService>();
                services.RemoveAll<INewsIntegrationService>();
                services.RemoveAll<IMediaService>();
                services.RemoveAll<IMcpGateway>();
                services.RemoveAll<IMcpOAuthService>();
                services.AddSingleton<IMcpKeyService>(fakeBackend);
                services.AddSingleton<IIntegrationKeyService>(fakeBackend);
                services.AddSingleton<IMasterDataService>(fakeBackend);
                services.AddSingleton<INewsIntegrationService>(fakeBackend);
                services.AddSingleton<IMediaService>(fakeBackend);
                services.AddSingleton<IMcpGateway>(fakeBackend);
                services.AddSingleton<IMcpOAuthService>(inMemoryOAuth);
            });
        });

        using var client = apiApp.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // 1. Metadata discovery endpoints (RFC 9728 & RFC 8414)
        foreach (var prPath in new[] { "/.well-known/oauth-protected-resource", "/.well-known/oauth-protected-resource/mcp" })
        {
            using var prResp = await client.GetAsync(prPath);
            Assert.Equal(HttpStatusCode.OK, prResp.StatusCode);
            using var prDoc = await ReadJsonAsync(prResp);
            Assert.Equal("http://localhost/mcp", prDoc.RootElement.GetProperty("resource").GetString());
            Assert.Contains("http://localhost", prDoc.RootElement.GetProperty("authorization_servers").EnumerateArray().Select(x => x.GetString()));
            var scopes = prDoc.RootElement.GetProperty("scopes_supported").EnumerateArray().Select(x => x.GetString()).ToArray();
            Assert.Contains("mcp:draft", scopes);
            Assert.Contains("mcp:publish", scopes);
        }

        foreach (var asPath in new[] { "/.well-known/oauth-authorization-server", "/.well-known/openid-configuration" })
        {
            using var asResp = await client.GetAsync(asPath);
            Assert.Equal(HttpStatusCode.OK, asResp.StatusCode);
            using var asDoc = await ReadJsonAsync(asResp);
            Assert.Equal("http://localhost", asDoc.RootElement.GetProperty("issuer").GetString());
            Assert.Equal("http://localhost/oauth/authorize", asDoc.RootElement.GetProperty("authorization_endpoint").GetString());
            Assert.Equal("http://localhost/oauth/token", asDoc.RootElement.GetProperty("token_endpoint").GetString());
            Assert.Contains("S256", asDoc.RootElement.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(x => x.GetString()));
            var asScopes = asDoc.RootElement.GetProperty("scopes_supported").EnumerateArray().Select(x => x.GetString()).ToArray();
            Assert.Contains("mcp:draft", asScopes);
            Assert.Contains("mcp:publish", asScopes);
        }

        // 2. Unauthenticated POST /mcp returns 401 with WWW-Authenticate resource_metadata
        using (var unauth = await PostJsonRpcAsync(client, bearerToken: null, "tools/list", new { }))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
            var wwwAuth = string.Join(" ", unauth.Headers.WwwAuthenticate.Select(h => h.ToString()));
            Assert.Contains("Bearer", wwwAuth, StringComparison.Ordinal);
            Assert.Contains("resource_metadata=\"http://localhost/.well-known/oauth-protected-resource\"", wwwAuth, StringComparison.Ordinal);
        }

        // 3. GET /oauth/authorize rejects disallowed redirect_uri and allows Gemini redirect with S256 PKCE
        var codeVerifier = "verifier_0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var codeChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
        const string googleRedirect = "https://vertexaisearch.cloud.google.com/oauth-redirect";
        var clientIdStr = draftKeyId.ToString("D");

        using (var evilResp = await client.GetAsync(
            $"/oauth/authorize?client_id={Uri.EscapeDataString(clientIdStr)}&redirect_uri={Uri.EscapeDataString("https://evil.example/cb")}&response_type=code&code_challenge={Uri.EscapeDataString(codeChallenge)}&code_challenge_method=S256&state=s1"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, evilResp.StatusCode);
        }

        // Requesting mcp:publish on a Draft key returns 403 Forbidden
        using (var draftPubGet = await client.GetAsync(
            $"/oauth/authorize?client_id={Uri.EscapeDataString(clientIdStr)}&redirect_uri={Uri.EscapeDataString(googleRedirect)}&response_type=code&code_challenge={Uri.EscapeDataString(codeChallenge)}&code_challenge_method=S256&state=s-pub&scope=mcp:publish"))
        {
            Assert.Equal(HttpStatusCode.OK, draftPubGet.StatusCode);
            var draftPubReqToken = ExtractHiddenInputValue(await draftPubGet.Content.ReadAsStringAsync(), "request_token");
            using var draftPubPost = await client.PostAsync("/oauth/authorize", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["request_token"] = draftPubReqToken,
                ["email"] = "admin@example.test",
                ["password"] = "Admin-password-123!"
            }));
            Assert.Equal(HttpStatusCode.Forbidden, draftPubPost.StatusCode);
        }

        async Task<(string Code, string State)> AuthorizeViaConsentAsync(string targetClientId, string scope, string stateValue)
        {
            var authorizeUrl = $"/oauth/authorize?client_id={Uri.EscapeDataString(targetClientId)}&redirect_uri={Uri.EscapeDataString(googleRedirect)}&response_type=code&code_challenge={Uri.EscapeDataString(codeChallenge)}&code_challenge_method=S256&state={Uri.EscapeDataString(stateValue)}&scope={Uri.EscapeDataString(scope)}";
            using var getAuth = await client.GetAsync(authorizeUrl);
            Assert.Equal(HttpStatusCode.OK, getAuth.StatusCode);
            var csp = Assert.Single(getAuth.Headers.GetValues("Content-Security-Policy"));
            Assert.Contains("form-action 'self' https:", csp, StringComparison.Ordinal);

            var html = await getAuth.Content.ReadAsStringAsync();
            var requestToken = ExtractHiddenInputValue(html, "request_token");

            // Wrong SuperAdmin password -> 401 with retry token
            using var badPost = await client.PostAsync("/oauth/authorize", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["request_token"] = requestToken,
                ["email"] = "admin@example.test",
                ["password"] = "Wrong-Password!"
            }));
            Assert.Equal(HttpStatusCode.Unauthorized, badPost.StatusCode);
            var badHtml = await badPost.Content.ReadAsStringAsync();
            var retryToken = ExtractHiddenInputValue(badHtml, "request_token");

            // Valid SuperAdmin password -> 302 redirect to Google with code + state
            using var goodPost = await client.PostAsync("/oauth/authorize", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["request_token"] = retryToken,
                ["email"] = "admin@example.test",
                ["password"] = "Admin-password-123!"
            }));
            Assert.Equal(HttpStatusCode.Redirect, goodPost.StatusCode);
            var postCsp = Assert.Single(goodPost.Headers.GetValues("Content-Security-Policy"));
            Assert.Contains("form-action 'self' https:", postCsp, StringComparison.Ordinal);

            var location = goodPost.Headers.Location!;
            Assert.StartsWith(googleRedirect, location.AbsoluteUri, StringComparison.Ordinal);
            var query = QueryHelpers.ParseQuery(location.Query);
            return (query["code"].ToString(), query["state"].ToString());
        }

        // 4. First code: wrong PKCE verifier fails, and single-use code cannot be reused afterwards
        var (firstCode, firstState) = await AuthorizeViaConsentAsync(clientIdStr, "mcp:draft", "state-one");
        Assert.Equal("state-one", firstState);

        using (var wrongVerifierResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = firstCode,
            ["redirect_uri"] = googleRedirect,
            ["code_verifier"] = "wrong_verifier_0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ",
            ["client_id"] = clientIdStr,
            ["client_secret"] = TestCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.BadRequest, wrongVerifierResp.StatusCode);
        }

        using (var consumedCodeResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = firstCode,
            ["redirect_uri"] = googleRedirect,
            ["code_verifier"] = codeVerifier,
            ["client_id"] = clientIdStr,
            ["client_secret"] = TestCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.BadRequest, consumedCodeResp.StatusCode);
        }

        // 5. Second code: verify disabled/mismatched client checks, then valid exchange + replay rejection
        var (secondCode, secondState) = await AuthorizeViaConsentAsync(clientIdStr, "mcp:draft", "state-two");
        Assert.Equal("state-two", secondState);

        using (var disabledSecretResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = secondCode,
            ["redirect_uri"] = googleRedirect,
            ["code_verifier"] = codeVerifier,
            ["client_id"] = clientIdStr,
            ["client_secret"] = DisabledCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.Forbidden, disabledSecretResp.StatusCode);
        }

        using (var mismatchClientResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = secondCode,
            ["redirect_uri"] = googleRedirect,
            ["code_verifier"] = codeVerifier,
            ["client_id"] = Guid.NewGuid().ToString("D"),
            ["client_secret"] = TestCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, mismatchClientResp.StatusCode);
        }

        string accessToken;
        string refreshToken;
        using (var tokenResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = secondCode,
            ["redirect_uri"] = googleRedirect,
            ["code_verifier"] = codeVerifier,
            ["client_id"] = clientIdStr,
            ["client_secret"] = TestCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.OK, tokenResp.StatusCode);
            using var tokenDoc = await ReadJsonAsync(tokenResp);
            accessToken = tokenDoc.RootElement.GetProperty("access_token").GetString()!;
            refreshToken = tokenDoc.RootElement.GetProperty("refresh_token").GetString()!;
            Assert.Equal("Bearer", tokenDoc.RootElement.GetProperty("token_type").GetString());
            Assert.Equal(3600, tokenDoc.RootElement.GetProperty("expires_in").GetInt32());
            Assert.Equal("mcp:draft", tokenDoc.RootElement.GetProperty("scope").GetString());
            Assert.False(accessToken.StartsWith("khm_", StringComparison.Ordinal));
        }

        // Replaying already-exchanged authorization_code fails
        using (var replayCodeResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = secondCode,
            ["redirect_uri"] = googleRedirect,
            ["code_verifier"] = codeVerifier,
            ["client_id"] = clientIdStr,
            ["client_secret"] = TestCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.BadRequest, replayCodeResp.StatusCode);
        }

        // 6. Use Draft OAuth access_token against POST /mcp for tools/list (15 tools) and submit_news_draft
        using (var toolsResp = await PostJsonRpcAsync(client, accessToken, "tools/list", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, toolsResp.StatusCode);
            using var toolsDoc = await ReadJsonAsync(toolsResp);
            var toolNames = toolsDoc.RootElement
                .GetProperty("result")
                .GetProperty("tools")
                .EnumerateArray()
                .Select(t => t.GetProperty("name").GetString()!)
                .ToArray();
            Assert.Equal(15, toolNames.Length);
        }

        Guid draftArticleId;
        using (var draftResp = await CallToolAsync(client, accessToken, "submit_news_draft", new
        {
            idempotencyKey = "oauth-mcp-draft-01",
            article = new
            {
                title = "पटना में ओऑथ एमसीपी ड्राफ्ट परीक्षण",
                slug = "patna-oauth-mcp-draft-test",
                summary = "ओऑथ 2.1 टोकन से ड्राफ्ट जमा करने का परीक्षण।",
                content = "बिहार की राजधानी पटना में ओऑथ एक्सेस टोकन के माध्यम से समाचार ड्राफ्ट जमा किया गया।",
                categoryId = fakeBackend.Category.Id,
                districtId = fakeBackend.District.Id,
                seoTitle = "पटना ओऑथ एमसीपी",
                seoDescription = "पटना ओऑथ 2.1 एमसीपी परीक्षण विवरण।",
                socialCaption = "पटना समाचार परीक्षण।",
                isBreakingNews = false,
                isFeatured = false,
                sources = new[] { new { name = "Official Portal", url = "https://example.test/oauth-mcp" } }
            }
        }))
        {
            var structured = AssertToolSuccess(draftResp);
            draftArticleId = structured.GetProperty("articleId").GetGuid();
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            Assert.False(structured.GetProperty("replayed").GetBoolean());
        }

        // 7. Dynamically disabling blocks ALREADY-ISSUED OAuth JWT & refresh_token
        fakeBackend.SetCallerKeyState(draftKeyId, isEnabled: false, McpKeyAccessMode.Draft);
        using (var disabledJwtResp = await PostJsonRpcAsync(client, accessToken, "ping", new { }))
            Assert.Equal(HttpStatusCode.Forbidden, disabledJwtResp.StatusCode);

        using (var disabledRefreshResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = clientIdStr,
            ["client_secret"] = TestCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.Forbidden, disabledRefreshResp.StatusCode);
        }

        // 8. Restore Draft+Enabled -> existing JWT works and refresh_token (via Basic Auth) issues fresh working access_token
        fakeBackend.SetCallerKeyState(draftKeyId, isEnabled: true, McpKeyAccessMode.Draft);
        using (var restoredJwtResp = await PostJsonRpcAsync(client, accessToken, "ping", new { }))
            Assert.Equal(HttpStatusCode.OK, restoredJwtResp.StatusCode);

        using var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/oauth/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken
            })
        };
        var basicBytes = Encoding.UTF8.GetBytes($"{Uri.EscapeDataString(clientIdStr)}:{Uri.EscapeDataString(TestCallerSecret)}");
        refreshRequest.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(basicBytes));
        using var refreshedResp = await client.SendAsync(refreshRequest);
        Assert.Equal(HttpStatusCode.OK, refreshedResp.StatusCode);
        using var refreshedDoc = await ReadJsonAsync(refreshedResp);
        var freshAccessToken = refreshedDoc.RootElement.GetProperty("access_token").GetString()!;
        using (var freshMcpResp = await PostJsonRpcAsync(client, freshAccessToken, "ping", new { }))
            Assert.Equal(HttpStatusCode.OK, freshMcpResp.StatusCode);

        // 9. Publish key OAuth flow grants mcp:publish, and switching key to Draft immediately blocks publish_verified_draft (403) on that JWT
        var publishClientIdStr = publishKeyId.ToString("D");
        var (pubCode, _) = await AuthorizeViaConsentAsync(publishClientIdStr, "mcp:publish", "state-pub");
        string publishAccessToken;
        using (var pubTokenResp = await client.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = pubCode,
            ["redirect_uri"] = googleRedirect,
            ["code_verifier"] = codeVerifier,
            ["client_id"] = publishClientIdStr,
            ["client_secret"] = PublishCallerSecret
        })))
        {
            Assert.Equal(HttpStatusCode.OK, pubTokenResp.StatusCode);
            using var pubTokenDoc = await ReadJsonAsync(pubTokenResp);
            Assert.Equal("mcp:publish", pubTokenDoc.RootElement.GetProperty("scope").GetString());
            publishAccessToken = pubTokenDoc.RootElement.GetProperty("access_token").GetString()!;
        }

        using (var pubToolsResp = await PostJsonRpcAsync(client, publishAccessToken, "tools/list", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, pubToolsResp.StatusCode);
            using var pubToolsDoc = await ReadJsonAsync(pubToolsResp);
            Assert.Equal(25, pubToolsDoc.RootElement.GetProperty("result").GetProperty("tools").GetArrayLength());
        }

        // Downgrade Publish key to Draft -> already-issued publishAccessToken is immediately blocked 403 on publish_verified_draft!
        fakeBackend.SetCallerKeyState(publishKeyId, isEnabled: true, McpKeyAccessMode.Draft);
        using (var downgradedPublishCall = await CallToolAsync(client, publishAccessToken, "publish_verified_draft", new
        {
            articleId = draftArticleId,
            version = 1,
            verificationNote = "Verified against official press release."
        }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, downgradedPublishCall.StatusCode);
        }
    }

    [Fact]
    public async Task Real_mcp_oauth_service_validates_redirect_uris_and_refresh_tokens()
    {
        var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var jwtOptions = new JwtOptions { SigningKey = signingKey };
        var fakeBackend = new InMemoryInProcessMcpServices(TestIntegrationApiKey);
        var keyId = fakeBackend.AddCallerKey(TestCallerSecret, isEnabled: true, McpKeyAccessMode.Draft);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KhabarwaMcp:AllowedOAuthRedirectHosts:0"] = "custom-mcp.example.org"
            })
            .Build();

        var service = new McpOAuthService(
            db: null!,
            new PasswordHasher<User>(),
            fakeBackend,
            jwtOptions,
            config,
            new TestHostEnvironment(Environments.Production),
            TimeProvider.System,
            new McpOAuthStateStore());

        var validChallenge = Base64Url.EncodeToString(SHA256.HashData("verifier_0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"u8));

        // Disallowed host and non-HTTPS rejected in Production (with host surfaced safely in error)
        var disallowed = service.PrepareAuthorize(keyId.ToString("D"), "https://evil.example/cb", "code", validChallenge, "S256", "s", "mcp:draft");
        Assert.False(disallowed.IsSuccess);
        Assert.Contains("(host: evil.example)", disallowed.ErrorMessage, StringComparison.Ordinal);
        Assert.False(service.PrepareAuthorize(keyId.ToString("D"), "http://localhost:3000/cb", "code", validChallenge, "S256", "s", "mcp:draft").IsSuccess);
        Assert.False(service.PrepareAuthorize(keyId.ToString("D"), "https://gemini.google.com/cb", "code", validChallenge, "S256", "s", "mcp:unknown").IsSuccess);

        // Allowed Gemini / Googleusercontent / OpenAI / configured redirect URIs accepted, including long state (<= 4096) and mcp:publish scope
        var longState = new string('a', 1024);
        Assert.True(service.PrepareAuthorize(keyId.ToString("D"), "https://oauth-redirect.googleusercontent.com/r/test-app", "code", validChallenge, "S256", longState, "mcp:draft").IsSuccess);
        Assert.True(service.PrepareAuthorize(keyId.ToString("D"), "https://oauth-redirect-sandbox.googleusercontent.com/r/test-app", "code", validChallenge, "S256", longState, "mcp:publish").IsSuccess);
        Assert.False(service.PrepareAuthorize(keyId.ToString("D"), "https://oauth-redirect.googleusercontent.com/r/test-app", "code", validChallenge, "S256", new string('a', 4097), "mcp:draft").IsSuccess);
        Assert.True(service.PrepareAuthorize(keyId.ToString("D"), "https://vertexaisearch.cloud.google.com/oauth-redirect", "code", validChallenge, "S256", "s", "mcp:draft").IsSuccess);
        Assert.True(service.PrepareAuthorize(keyId.ToString("D"), "https://chatgpt.com/aip/callback", "code", validChallenge, "S256", "s", "mcp:draft").IsSuccess);
        Assert.True(service.PrepareAuthorize(keyId.ToString("D"), "https://custom-mcp.example.org/cb", "code", validChallenge, "S256", "s", "mcp:draft").IsSuccess);

        // Real McpOAuthService.ExchangeTokenAsync(grant_type=refresh_token) respects live key state
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var creds = new SigningCredentials(new SymmetricSecurityKey(jwtOptions.GetSigningKey()), SecurityAlgorithms.HmacSha256);
        var now = DateTimeOffset.UtcNow;
        var refreshJwt = handler.WriteToken(new JwtSecurityToken(
            issuer: jwtOptions.Issuer,
            audience: "khabarwa-mcp",
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, keyId.ToString("D")),
                new Claim("typ", "mcp_oauth_refresh"),
                new Claim("mcp_key_id", keyId.ToString("D")),
                new Claim("client_id", keyId.ToString("D"))
            ],
            notBefore: now.UtcDateTime,
            expires: now.AddDays(1).UtcDateTime,
            signingCredentials: creds));

        var okResult = await service.ExchangeTokenAsync("refresh_token", null, null, null, refreshJwt, keyId.ToString("D"), TestCallerSecret, CancellationToken.None);
        Assert.True(okResult.IsSuccess);
        Assert.False(string.IsNullOrEmpty(okResult.AccessToken));

        var verifyOk = await service.VerifyAccessTokenAsync(okResult.AccessToken!, CancellationToken.None);
        Assert.True(verifyOk.IsAuthorized);

        fakeBackend.SetCallerKeyState(keyId, isEnabled: false, McpKeyAccessMode.Draft);
        var disabledResult = await service.ExchangeTokenAsync("refresh_token", null, null, null, refreshJwt, keyId.ToString("D"), TestCallerSecret, CancellationToken.None);
        Assert.False(disabledResult.IsSuccess);
        Assert.Equal(403, disabledResult.StatusCode);
    }

    [Fact]
    public async Task McpKeysController_create_requires_explicit_access_mode_and_supports_draft_and_publish()
    {
        var fakeBackend = new InMemoryInProcessMcpServices(TestIntegrationApiKey);
        var controller = new McpKeysController(fakeBackend);

        var missingMode = await controller.Create(new CreateMcpKeyRequest("No Mode Key", 30, true, AccessMode: null), CancellationToken.None);
        var badReq = Assert.IsType<BadRequestObjectResult>(missingMode);
        Assert.Equal(400, badReq.StatusCode);

        var draftRes = await controller.Create(new CreateMcpKeyRequest("ChatGPT Draft", 30, true, AccessMode: McpKeyAccessMode.Draft), CancellationToken.None);
        var draftCreated = Assert.IsType<ObjectResult>(draftRes);
        Assert.Equal(201, draftCreated.StatusCode);
        var draftDto = Assert.IsType<CreatedMcpKey>(draftCreated.Value);
        Assert.Equal(McpKeyAccessMode.Draft, draftDto.Key.AccessMode);
        Assert.StartsWith("khm_", draftDto.Secret, StringComparison.Ordinal);

        var pubRes = await controller.Create(new CreateMcpKeyRequest("Gemini Publish", 30, true, AccessMode: McpKeyAccessMode.Publish), CancellationToken.None);
        var pubCreated = Assert.IsType<ObjectResult>(pubRes);
        Assert.Equal(201, pubCreated.StatusCode);
        var pubDto = Assert.IsType<CreatedMcpKey>(pubCreated.Value);
        Assert.Equal(McpKeyAccessMode.Publish, pubDto.Key.AccessMode);
    }

    [Fact]
    public async Task Maker_checker_full_lifecycle_resolve_region_media_reject_update_publish_and_recent_search()
    {
        var fakeBackend = new InMemoryInProcessMcpServices(TestIntegrationApiKey);
        fakeBackend.AddCallerKey(TestCallerSecret, isEnabled: true, McpKeyAccessMode.Draft);
        fakeBackend.AddCallerKey(PublishCallerSecret, isEnabled: true, McpKeyAccessMode.Publish);

        await using var apiApp = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KhabarwaMcp:IntegrationApiKey"] = TestIntegrationApiKey
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMcpKeyService>();
                services.RemoveAll<IIntegrationKeyService>();
                services.RemoveAll<IMasterDataService>();
                services.RemoveAll<INewsIntegrationService>();
                services.RemoveAll<IMediaService>();
                services.RemoveAll<IMcpGateway>();
                services.AddSingleton<IMcpKeyService>(fakeBackend);
                services.AddSingleton<IIntegrationKeyService>(fakeBackend);
                services.AddSingleton<IMasterDataService>(fakeBackend);
                services.AddSingleton<INewsIntegrationService>(fakeBackend);
                services.AddSingleton<IMediaService>(fakeBackend);
                services.AddSingleton<IMcpGateway>(fakeBackend);
            });
        });

        using var client = apiApp.CreateClient();

        // 1. Draft key resolves region hierarchy ("Ekma, Chapra")
        using (var resolveResp = await CallToolAsync(client, TestCallerSecret, "resolve_region", new { query = "Ekma, Chapra", limit = 5 }))
        {
            var structured = AssertToolSuccess(resolveResp);
            var match = Assert.Single(structured.GetProperty("matches").EnumerateArray());
            Assert.Equal("Block", match.GetProperty("matchedLevel").GetString());
            Assert.Equal("Ekma", match.GetProperty("blockName").GetString());
            Assert.Equal(fakeBackend.ChapraDistrict.Id, match.GetProperty("districtId").GetGuid());
        }

        // 2. Draft key uploads a valid SkiaSharp PNG via upload_media and finds it via search_media
        var pngBase64 = CreateTestPngBase64();
        Guid uploadedMediaId;
        using (var uploadResp = await CallToolAsync(client, TestCallerSecret, "upload_media", new
        {
            base64Data = $"data:image/png;base64,{pngBase64}",
            fileName = "ekma-station.png",
            altText = "एकमा स्टेशन का दृश्य",
            credit = "Khabarwa Bureau",
            rightsNote = "Editorial use"
        }))
        {
            var structured = AssertToolSuccess(uploadResp);
            uploadedMediaId = structured.GetProperty("mediaId").GetGuid();
            Assert.NotEqual(Guid.Empty, uploadedMediaId);
            Assert.Equal("image/webp", structured.GetProperty("contentType").GetString());
            Assert.Contains($"/api/v1/media/{uploadedMediaId:D}/thumbnail", structured.GetProperty("thumbnailUrl").GetString());
        }

        using (var searchMediaResp = await CallToolAsync(client, TestCallerSecret, "search_media", new { query = "एकमा", limit = 10 }))
        {
            var structured = AssertToolSuccess(searchMediaResp);
            var item = Assert.Single(structured.GetProperty("items").EnumerateArray());
            Assert.Equal(uploadedMediaId, item.GetProperty("mediaId").GetGuid());
        }

        // 3. Draft key submits Hindi draft with featuredMediaId attached -> PendingApproval
        Guid draftId;
        using (var submitResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", new
        {
            idempotencyKey = "ekma-maker-checker-01",
            article = new
            {
                title = "एकमा में नई सड़क परियोजना को मिली मंजूरी",
                slug = "ekma-chapra-road-approval",
                summary = "सारण जिले के एकमा प्रखंड में सड़क निर्माण की स्वीकृति।",
                content = "सारण जिले के एकमा प्रखंड में नई सड़क निर्माण परियोजना को मंजूरी मिली है।",
                categoryId = fakeBackend.Category.Id,
                districtId = fakeBackend.ChapraDistrict.Id,
                featuredMediaId = uploadedMediaId,
                seoTitle = "एकमा सड़क परियोजना",
                seoDescription = "सारण के एकमा में सड़क निर्माण की मंजूरी।",
                socialCaption = "एकमा विकास समाचार।",
                isBreakingNews = false,
                isFeatured = false,
                sources = new[] { new { name = "District Press Note", url = "https://example.test/ekma-road" } },
                english = new
                {
                    title = "New road project approved in Ekma",
                    summary = "Road construction approved in Ekma block of Saran district.",
                    content = "A new road construction project has been approved in Ekma block of Saran district."
                }
            }
        }))
        {
            var structured = AssertToolSuccess(submitResp);
            draftId = structured.GetProperty("articleId").GetGuid();
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
        }

        using (var myDraftsResp = await CallToolAsync(client, TestCallerSecret, "list_my_drafts", new { status = "PendingApproval", limit = 10 }))
        {
            var structured = AssertToolSuccess(myDraftsResp);
            var draft = Assert.Single(structured.GetProperty("drafts").EnumerateArray());
            Assert.Equal(draftId, draft.GetProperty("newsId").GetGuid());
            Assert.Equal(uploadedMediaId, draft.GetProperty("featuredMediaId").GetGuid());
        }

        // 4. Publish key inspects queue (list_pending_drafts, get_draft_detail with UntrustedExternalContent=true) and rejects draft
        using (var pendingResp = await CallToolAsync(client, PublishCallerSecret, "list_pending_drafts", new { districtId = fakeBackend.ChapraDistrict.Id, limit = 10 }))
        {
            var structured = AssertToolSuccess(pendingResp);
            var pending = Assert.Single(structured.GetProperty("drafts").EnumerateArray());
            Assert.Equal(draftId, pending.GetProperty("newsId").GetGuid());
        }

        using (var detailResp = await CallToolAsync(client, PublishCallerSecret, "get_draft_detail", new { articleId = draftId }))
        {
            var structured = AssertToolSuccess(detailResp);
            Assert.True(structured.GetProperty("untrustedExternalContent").GetBoolean());
            Assert.Equal(uploadedMediaId, structured.GetProperty("featuredMediaId").GetGuid());
            Assert.True(structured.GetProperty("hasCurrentEnglishTranslation").GetBoolean());
            Assert.Equal("New road project approved in Ekma", structured.GetProperty("english").GetProperty("title").GetString());
        }

        using (var rejectResp = await CallToolAsync(client, PublishCallerSecret, "reject_draft", new
        {
            articleId = draftId,
            version = 1,
            reason = "सड़क की लंबाई का विवरण जोड़ें।"
        }))
        {
            var structured = AssertToolSuccess(rejectResp);
            Assert.Equal("Rejected", structured.GetProperty("status").GetString());
            Assert.Equal(2, structured.GetProperty("version").GetInt32());
        }

        // 5. Draft key checks get_draft_status (sees rejectionReason + featuredMediaId) and repairs via update_news_draft -> PendingApproval
        using (var statusAfterReject = await CallToolAsync(client, TestCallerSecret, "get_draft_status", new { id = draftId }))
        {
            var structured = AssertToolSuccess(statusAfterReject);
            Assert.Equal("Rejected", structured.GetProperty("status").GetString());
            Assert.Equal(uploadedMediaId, structured.GetProperty("featuredMediaId").GetGuid());
            Assert.Contains("सड़क की लंबाई", structured.GetProperty("rejectionReason").GetString());
        }

        using (var updateResp = await CallToolAsync(client, TestCallerSecret, "update_news_draft", new
        {
            articleId = draftId,
            article = new
            {
                title = "एकमा में 12 किमी सड़क परियोजना को मिली मंजूरी",
                slug = "ekma-chapra-road-approval",
                summary = "सारण जिले के एकमा प्रखंड में 12 किमी सड़क निर्माण की स्वीकृति।",
                content = "सारण जिले के एकमा प्रखंड में 12 किलोमीटर लंबी नई सड़क निर्माण परियोजना को मंजूरी मिली है।",
                categoryId = fakeBackend.Category.Id,
                districtId = fakeBackend.ChapraDistrict.Id,
                featuredMediaId = uploadedMediaId,
                version = 2,
                seoTitle = "एकमा सड़क परियोजना",
                seoDescription = "सारण के एकमा में 12 किमी सड़क निर्माण की मंजूरी।",
                socialCaption = "एकमा विकास समाचार।",
                isBreakingNews = false,
                isFeatured = false,
                sources = new[] { new { name = "District Press Note", url = "https://example.test/ekma-road" } },
                english = new
                {
                    title = "New road project approved in Ekma",
                    summary = "Road construction approved in Ekma block of Saran district.",
                    content = "A new road construction project has been approved in Ekma block of Saran district."
                }
            }
        }))
        {
            var structured = AssertToolSuccess(updateResp);
            Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            Assert.Equal(3, structured.GetProperty("version").GetInt32());
        }

            // Draft key updates English translation via save_english_translation before publishing (version 3 -> 4)
        using (var saveEnDraftResp = await CallToolAsync(client, TestCallerSecret, "save_english_translation", new
        {
            articleId = draftId,
            version = 3,
            title = "12-km road project approved in Ekma",
            summary = "Approval granted for 12-km road construction in Ekma block of Saran.",
            content = "A 12-kilometer new road construction project has been approved in Ekma block of Saran district."
        }))
        {
            var structured = AssertToolSuccess(saveEnDraftResp);
            Assert.Equal(4, structured.GetProperty("version").GetInt32());
            Assert.True(structured.GetProperty("current").GetBoolean());
        }

        // Draft key also saves a Facebook post draft with linkInComment=true (Status='Draft' while article is pending)
        Guid fbDraftPostId;
        using (var fbDraftResp = await CallToolAsync(client, TestCallerSecret, "save_facebook_post_draft", new
        {
            articleId = draftId,
            caption = "एकमा प्रखंड में 12 किमी नई सड़क को मिली बड़ी मंजूरी!",
            linkInComment = true
        }))
        {
            var structured = AssertToolSuccess(fbDraftResp);
            fbDraftPostId = structured.GetProperty("socialPostId").GetGuid();
            Assert.Equal("Draft", structured.GetProperty("status").GetString());
            Assert.True(structured.GetProperty("linkInComment").GetBoolean());
            Assert.Contains("https://www.khabarwa.live/news/ekma-chapra-road-approval", structured.GetProperty("commentMessagePreview").GetString());
        }

        // 6. Publish key publishes the verified draft -> Published, promotes Facebook post Draft -> Ready, and search_recent_articles finds it
        using (var publishResp = await CallToolAsync(client, PublishCallerSecret, "publish_verified_draft", new
        {
            articleId = draftId,
            version = 4,
            verificationNote = "Verified length and district release.",
            featuredMediaId = uploadedMediaId
        }))
        {
            var structured = AssertToolSuccess(publishResp);
            Assert.Equal("Published", structured.GetProperty("status").GetString());
            Assert.Equal("/news/ekma-chapra-road-approval", structured.GetProperty("publicUrl").GetString());
            Assert.NotEqual(JsonValueKind.Null, structured.GetProperty("publishedAt").ValueKind);
        }

        // Publish key lists Ready social post and delivers to Facebook with link in first comment
        using (var listSocialResp = await CallToolAsync(client, PublishCallerSecret, "list_social_posts", new { articleId = draftId, status = "Ready" }))
        {
            var structured = AssertToolSuccess(listSocialResp);
            var post = Assert.Single(structured.GetProperty("posts").EnumerateArray());
            Assert.Equal(fbDraftPostId, post.GetProperty("socialPostId").GetGuid());
            Assert.True(post.GetProperty("linkInComment").GetBoolean());
        }

        using (var pubSocialResp = await CallToolAsync(client, PublishCallerSecret, "publish_social_post", new { socialPostId = fbDraftPostId }))
        {
            var structured = AssertToolSuccess(pubSocialResp);
            Assert.Equal("Published", structured.GetProperty("status").GetString());
            Assert.False(string.IsNullOrWhiteSpace(structured.GetProperty("commentId").GetString()));
        }

        // Draft key cannot edit English translation of a Published article (403); Publish key can inspect and update it (6 -> 7)
        using (var draftEditPublishedEn = await CallToolAsync(client, TestCallerSecret, "save_english_translation", new
        {
            articleId = draftId,
            version = 6,
            title = "Unauthorized edit",
            summary = "Should fail.",
            content = "Draft key cannot overwrite published English translation."
        }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, draftEditPublishedEn.StatusCode);
        }

        using (var getEnResp = await CallToolAsync(client, PublishCallerSecret, "get_english_translation", new { articleId = draftId }))
        {
            var structured = AssertToolSuccess(getEnResp);
            Assert.True(structured.GetProperty("current").GetBoolean());
            Assert.Equal("12-km road project approved in Ekma", structured.GetProperty("english").GetProperty("title").GetString());
        }

        using (var pubEditEnResp = await CallToolAsync(client, PublishCallerSecret, "save_english_translation", new
        {
            articleId = draftId,
            version = 6,
            title = "12-km road project sanctioned in Ekma",
            summary = "Sanction granted for 12-km road construction in Ekma block of Saran.",
            content = "A 12-kilometer new road construction project has been sanctioned in Ekma block of Saran district."
        }))
        {
            var structured = AssertToolSuccess(pubEditEnResp);
            Assert.Equal(7, structured.GetProperty("version").GetInt32());
            Assert.True(structured.GetProperty("current").GetBoolean());
        }

        using (var recentResp = await CallToolAsync(client, TestCallerSecret, "search_recent_articles", new
        {
            query = "एकमा",
            districtId = fakeBackend.ChapraDistrict.Id,
            hours = 24,
            limit = 10
        }))
        {
            var structured = AssertToolSuccess(recentResp);
            var article = Assert.Single(structured.GetProperty("articles").EnumerateArray());
            Assert.Equal(draftId, article.GetProperty("newsId").GetGuid());
            Assert.Equal(uploadedMediaId, article.GetProperty("featuredMediaId").GetGuid());
        }

        // 7. Submit a second draft, approve_all_drafts -> publish_all_drafts -> prepare_all_facebook_posts -> publish_all_social_posts
        Guid secondDraftId;
        using (var submitSecondResp = await CallToolAsync(client, TestCallerSecret, "submit_news_draft", new
        {
            idempotencyKey = "ekma-maker-checker-02",
            article = new
            {
                title = "एकमा बाजार में नया स्वास्थ्य केंद्र खुलेगा",
                slug = "ekma-new-health-center",
                summary = "एकमा प्रखंड में प्राथमिक स्वास्थ्य केंद्र की मंजूरी।",
                content = "सारण जिले के एकमा बाजार में नए स्वास्थ्य केंद्र के निर्माण को मंजूरी मिली है।",
                categoryId = fakeBackend.Category.Id,
                districtId = fakeBackend.ChapraDistrict.Id,
                seoTitle = "एकमा स्वास्थ्य केंद्र",
                seoDescription = "एकमा में नया स्वास्थ्य केंद्र।",
                socialCaption = "एकमा स्वास्थ्य केंद्र समाचार।",
                isBreakingNews = false,
                isFeatured = false,
                sources = new[] { new { name = "Health Dept Note", url = "https://example.test/ekma-health" } }
            }
        }))
        {
            var structured = AssertToolSuccess(submitSecondResp);
            secondDraftId = structured.GetProperty("articleId").GetGuid();
        }

        using (var approveAllResp = await CallToolAsync(client, PublishCallerSecret, "approve_all_drafts", new { note = "Bulk verified" }))
        {
            var structured = AssertToolSuccess(approveAllResp);
            Assert.Equal(1, structured.GetProperty("succeeded").GetInt32());
        }

        using (var publishAllResp = await CallToolAsync(client, PublishCallerSecret, "publish_all_drafts", new { verificationNote = "Bulk publish verified" }))
        {
            var structured = AssertToolSuccess(publishAllResp);
            Assert.Equal(1, structured.GetProperty("succeeded").GetInt32());
        }

        using (var prepareAllFbResp = await CallToolAsync(client, PublishCallerSecret, "prepare_all_facebook_posts", new { linkInComment = true }))
        {
            var structured = AssertToolSuccess(prepareAllFbResp);
            Assert.Equal(1, structured.GetProperty("succeeded").GetInt32());
        }

        using (var publishAllFbResp = await CallToolAsync(client, PublishCallerSecret, "publish_all_social_posts", new { platform = "Facebook" }))
        {
            var structured = AssertToolSuccess(publishAllFbResp);
            Assert.Equal(1, structured.GetProperty("succeeded").GetInt32());
        }
    }

    [Fact]
    public async Task Granular_mcp_key_permissions_filter_tools_list_and_enforce_checkbox_scopes()
    {
        var fakeBackend = new InMemoryInProcessMcpServices(TestIntegrationApiKey);
        const string newsOnlyPublishSecret = "khm_custom_news_publish_only_001";
        fakeBackend.AddCallerKey(
            newsOnlyPublishSecret,
            isEnabled: true,
            McpKeyAccessMode.Publish,
            McpKeyPermissions.ReadLookups | McpKeyPermissions.ReviewAndPublishNews);

        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KhabarwaMcp:IntegrationApiKey"] = TestIntegrationApiKey
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMcpKeyService>();
                services.RemoveAll<IIntegrationKeyService>();
                services.RemoveAll<IMasterDataService>();
                services.RemoveAll<INewsIntegrationService>();
                services.RemoveAll<IMediaService>();
                services.RemoveAll<IMcpGateway>();
                services.AddSingleton<IMcpKeyService>(fakeBackend);
                services.AddSingleton<IIntegrationKeyService>(fakeBackend);
                services.AddSingleton<IMasterDataService>(fakeBackend);
                services.AddSingleton<INewsIntegrationService>(fakeBackend);
                services.AddSingleton<IMediaService>(fakeBackend);
                services.AddSingleton<IMcpGateway>(fakeBackend);
            });
        });
        using var client = app.CreateClient();

        using (var listResp = await PostJsonRpcAsync(client, newsOnlyPublishSecret, "tools/list", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
            using var doc = await ReadJsonAsync(listResp);
            var toolNames = doc.RootElement
                .GetProperty("result")
                .GetProperty("tools")
                .EnumerateArray()
                .Select(t => t.GetProperty("name").GetString()!)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

            // Only Lookups (5) + Review/Publish News (4) + English (2, covered by ReviewAndPublishNews) = 11 tools;
            // Media upload, Submit draft, Bulk publish, Social publishing are all hidden.
            Assert.Contains("publish_verified_draft", toolNames);
            Assert.Contains("list_regions", toolNames);
            Assert.DoesNotContain("publish_social_post", toolNames);
            Assert.DoesNotContain("approve_all_drafts", toolNames);
            Assert.DoesNotContain("submit_news_draft", toolNames);
        }

        // Calling an unchecked permission tool returns 403 Forbidden
        using (var blockedSocialResp = await CallToolAsync(client, newsOnlyPublishSecret, "publish_social_post", new { socialPostId = Guid.NewGuid() }))
            Assert.Equal(HttpStatusCode.Forbidden, blockedSocialResp.StatusCode);

        using (var blockedBulkResp = await CallToolAsync(client, newsOnlyPublishSecret, "approve_all_drafts", new { note = "Blocked" }))
            Assert.Equal(HttpStatusCode.Forbidden, blockedBulkResp.StatusCode);
    }

    [Fact]
    public async Task InProcessMcpGateway_upload_media_enforces_ssrf_and_skia_validation()
    {
        var fakeServices = new InMemoryInProcessMcpServices(TestIntegrationApiKey);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["KhabarwaMcp:IntegrationApiKey"] = TestIntegrationApiKey
            })
            .Build();

        var gateway = new InProcessMcpGateway(
            db: null!,
            fakeServices,
            fakeServices,
            fakeServices,
            fakeServices,
            fakeServices,
            config,
            TimeProvider.System);

        foreach (var unsafeUrl in new[]
        {
            "http://example.com/a.jpg",
            "https://127.0.0.1/a.jpg",
            "https://169.254.169.254/latest",
            "https://10.0.0.1/a.jpg"
        })
        {
            var ex = await Assert.ThrowsAsync<McpUpstreamException>(() => gateway.UploadMediaAsync(
                new UploadMcpMediaRequest(unsafeUrl, null, null, "Alt text", "Photo Credit", null),
                CancellationToken.None));
            Assert.Equal(400, ex.StatusCode);
        }

        var invalidBytesEx = await Assert.ThrowsAsync<McpUpstreamException>(() => gateway.UploadMediaAsync(
            new UploadMcpMediaRequest(null, Convert.ToBase64String([1, 2, 3, 4]), "bad.png", "Alt text", "Photo Credit", null),
            CancellationToken.None));
        Assert.Equal(400, invalidBytesEx.StatusCode);

        var uploaded = await gateway.UploadMediaAsync(
            new UploadMcpMediaRequest(null, $"data:image/png;base64,{CreateTestPngBase64()}", "valid.png", "पटना दृश्य", "Bureau", "Editorial"),
            CancellationToken.None);
        Assert.NotEqual(Guid.Empty, uploaded.MediaId);
        Assert.Equal("image/webp", uploaded.ContentType);
        Assert.Equal(32, uploaded.Width);
        Assert.Equal(32, uploaded.Height);
    }

    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task End_to_end_with_real_postgres_and_khabarwa_api_enforces_dynamic_db_keys_draft_only_idempotency_and_validation()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "mcp_e2e_" + Guid.NewGuid().ToString("N") };
        var apiConfig = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
            ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["BootstrapAdmin:Email"] = "admin@example.test",
            ["BootstrapAdmin:DisplayName"] = "Administrator",
            ["BootstrapAdmin:Password"] = "Admin-password-123!",
            ["KhabarwaMcp:IntegrationApiKey"] = string.Empty
        };

        await using var apiApp = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Testing").ConfigureAppConfiguration(c => c.AddInMemoryCollection(apiConfig)));
        await using var scope = apiApp.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.True(await AdminBootstrap.CreateAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<IConfiguration>()));

            using var adminClient = apiApp.CreateClient();
            using var publicClient = apiApp.CreateClient();

            var login = await adminClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("admin@example.test", "Admin-password-123!"));
            login.EnsureSuccessStatusCode();
            var session = Assert.IsType<AuthResponse>(await login.Content.ReadFromJsonAsync<AuthResponse>());
            adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

            var staffResponse = await adminClient.PostAsJsonAsync("/api/v1/admin/users",
                new CreateStaffRequest("mcp-ingestor@example.test", "MCP Ingestor", "Staff-password-123!"));
            Assert.Equal(HttpStatusCode.Created, staffResponse.StatusCode);
            var staff = Assert.IsType<StaffUserDto>(await staffResponse.Content.ReadFromJsonAsync<StaffUserDto>());

            var keyResponse = await adminClient.PostAsJsonAsync("/api/v1/admin/integration/keys",
                new CreateIntegrationKeyRequest("Khabarwa MCP", staff.Id));
            Assert.Equal(HttpStatusCode.Created, keyResponse.StatusCode);
            var integrationKey = Assert.IsType<CreatedIntegrationKey>(await keyResponse.Content.ReadFromJsonAsync<CreatedIntegrationKey>());

            // Create dynamic DB-backed MCP access key via SuperAdmin endpoint (no local CallerKeys configured)
            var mcpKeyCreateResp = await adminClient.PostAsJsonAsync("/api/v1/admin/integration/mcp-keys",
                new CreateMcpKeyRequest("E2E Dynamic MCP Key", ValidDays: 30, IsEnabled: true, AccessMode: McpKeyAccessMode.Draft));
            Assert.Equal(HttpStatusCode.Created, mcpKeyCreateResp.StatusCode);
            var createdMcpKey = Assert.IsType<CreatedMcpKey>(await mcpKeyCreateResp.Content.ReadFromJsonAsync<CreatedMcpKey>());
            Assert.StartsWith("khm_", createdMcpKey.Secret, StringComparison.Ordinal);

            var mcpCallerRawKey = createdMcpKey.Secret;
            var mcpKeyId = createdMcpKey.Key.Id;
            using var apiHandler = apiApp.Server.CreateHandler();

            await using var mcpApp = new WebApplicationFactory<McpProgram>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["KhabarwaMcp:ApiBaseUrl"] = "http://localhost",
                    ["KhabarwaMcp:IntegrationApiKey"] = integrationKey.Secret
                }));
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IHttpClientFactory>();
                    services.AddSingleton<IHttpClientFactory>(new DelegateHttpClientFactory(apiHandler));
                });
            });

            using var mcpClient = mcpApp.CreateClient();
            using var apiDirectMcpClient = apiApp.CreateClient();

            // 1. Unauthenticated /mcp rejected on both Khabarwa.Mcp and Khabarwa.Api
            using (var unauth = await PostJsonRpcAsync(mcpClient, bearerToken: null, "tools/list", new { }))
                Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
            using (var apiUnauth = await PostJsonRpcAsync(apiDirectMcpClient, bearerToken: null, "tools/list", new { }))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, apiUnauth.StatusCode);
                Assert.Contains("Bearer", apiUnauth.Headers.WwwAuthenticate.Select(h => h.Scheme));
            }

            // 2. Dynamic DB access control toggles without restarting Khabarwa.Mcp or Khabarwa.Api
            using (var initialPing = await PostJsonRpcAsync(mcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.OK, initialPing.StatusCode);
            using (var apiInitialPing = await PostJsonRpcAsync(apiDirectMcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.OK, apiInitialPing.StatusCode);

            // Disable -> 403
            var disableResp = await adminClient.PutAsJsonAsync($"/api/v1/admin/integration/mcp-keys/{mcpKeyId}/access",
                new UpdateMcpKeyAccessRequest(IsEnabled: false, AccessMode: McpKeyAccessMode.Draft));
            disableResp.EnsureSuccessStatusCode();
            using (var disabledPing = await PostJsonRpcAsync(mcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.Forbidden, disabledPing.StatusCode);
            using (var apiDisabledPing = await PostJsonRpcAsync(apiDirectMcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.Forbidden, apiDisabledPing.StatusCode);

            // Switch to Publish -> standalone Khabarwa.Mcp keeps local/bridge 403 or DB mode, while Khabarwa.Api exposes all 25 tools (Publish mode)
            var publishModeResp = await adminClient.PutAsJsonAsync($"/api/v1/admin/integration/mcp-keys/{mcpKeyId}/access",
                new UpdateMcpKeyAccessRequest(IsEnabled: true, AccessMode: McpKeyAccessMode.Publish));
            publishModeResp.EnsureSuccessStatusCode();
            using (var apiPublishTools = await PostJsonRpcAsync(apiDirectMcpClient, mcpCallerRawKey, "tools/list", new { }))
            {
                Assert.Equal(HttpStatusCode.OK, apiPublishTools.StatusCode);
                using var pubDoc = await ReadJsonAsync(apiPublishTools);
                Assert.Equal(25, pubDoc.RootElement.GetProperty("result").GetProperty("tools").GetArrayLength());
            }

            // Restore Enabled + Draft -> 200 (15 draft tools; Publish-only tools blocked with 403)
            var restoreResp = await adminClient.PutAsJsonAsync($"/api/v1/admin/integration/mcp-keys/{mcpKeyId}/access",
                new UpdateMcpKeyAccessRequest(IsEnabled: true, AccessMode: McpKeyAccessMode.Draft));
            restoreResp.EnsureSuccessStatusCode();
            using (var restoredPing = await PostJsonRpcAsync(mcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.OK, restoredPing.StatusCode);
            using (var apiRestoredPing = await PostJsonRpcAsync(apiDirectMcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.OK, apiRestoredPing.StatusCode);
            using (var draftBlockedPublish = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "list_pending_drafts", new { }))
                Assert.Equal(HttpStatusCode.Forbidden, draftBlockedPublish.StatusCode);

            // 3. Bihar lookup (State -> Divisions -> Districts) and categories
            Guid biharId;
            using (var statesResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "list_regions", new { level = "State" }))
            {
                var structured = AssertToolSuccess(statesResp);
                var bihar = Assert.Single(structured.GetProperty("regions").EnumerateArray(),
                    r => r.GetProperty("slug").GetString() == "bihar");
                biharId = bihar.GetProperty("id").GetGuid();
            }

            using (var divResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "list_regions", new { level = "Division", parentId = biharId }))
            {
                var structured = AssertToolSuccess(divResp);
                Assert.Equal(9, structured.GetProperty("regions").GetArrayLength());
            }

            Guid patnaDistrictId;
            using (var distResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "list_regions", new { }))
            {
                var structured = AssertToolSuccess(distResp);
                var districts = structured.GetProperty("regions").EnumerateArray().ToList();
                Assert.Equal(38, districts.Count);
                patnaDistrictId = districts.First(d => d.GetProperty("slug").GetString() == "patna").GetProperty("id").GetGuid();
            }

            Guid categoryId;
            using (var catResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "list_categories", new { }))
            {
                var structured = AssertToolSuccess(catResp);
                var categories = structured.GetProperty("categories").EnumerateArray().ToList();
                Assert.Equal(14, categories.Count);
                categoryId = categories[0].GetProperty("id").GetGuid();
            }

            // 4. Valid Hindi draft -> PendingApproval & absent from public feed
            const string idempotencyKey = "pg-e2e-bihar-20261214-01";
            const string slug = "patna-mcp-e2e-draft-test";
            const string title = "पटना में एमसीपी परीक्षण समाचार ड्राफ्ट";
            const string sourceUrl = "https://example.test/pg-e2e-patna-draft";

            object BuildPayload(string content) => new
            {
                idempotencyKey,
                article = new
                {
                    title,
                    slug,
                    summary = "पटना जिले से संबंधित एक परीक्षण समाचार सारांश।",
                    content,
                    categoryId,
                    districtId = patnaDistrictId,
                    seoTitle = "पटना एमसीपी परीक्षण",
                    seoDescription = "पटना जिले में एमसीपी एकीकरण परीक्षण का विवरण।",
                    socialCaption = "पटना समाचार ड्राफ्ट परीक्षण।",
                    isBreakingNews = false,
                    isFeatured = false,
                    sources = new[] { new { name = "Official Bulletin", url = sourceUrl } }
                }
            };

            Guid articleId;
            using (var submitResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "submit_news_draft",
                BuildPayload("बिहार की राजधानी पटना में एमसीपी ड्राफ्ट एकीकरण का सफलतापूर्वक परीक्षण किया गया।")))
            {
                var structured = AssertToolSuccess(submitResp);
                articleId = structured.GetProperty("articleId").GetGuid();
                Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
                Assert.False(structured.GetProperty("replayed").GetBoolean());
                Assert.Equal(JsonValueKind.Null, structured.GetProperty("publicUrl").ValueKind);
            }

            using (var statusResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "get_draft_status", new { id = articleId }))
            {
                var structured = AssertToolSuccess(statusResp);
                Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
            }

            var publicLatest = await publicClient.GetFromJsonAsync<PublicNewsPage>("/api/v1/news/latest");
            Assert.NotNull(publicLatest);
            Assert.DoesNotContain(publicLatest.Items, item => item.Slug == slug);
            Assert.Equal(HttpStatusCode.NotFound, (await publicClient.GetAsync($"/api/v1/news/{slug}")).StatusCode);

            // 5. Same-key replay -> replayed: true, same articleId
            using (var replayResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "submit_news_draft",
                BuildPayload("बिहार की राजधानी पटना में एमसीपी ड्राफ्ट एकीकरण का सफलतापूर्वक परीक्षण किया गया।")))
            {
                var structured = AssertToolSuccess(replayResp);
                Assert.Equal(articleId, structured.GetProperty("articleId").GetGuid());
                Assert.True(structured.GetProperty("replayed").GetBoolean());
            }

            // 6. Changed-payload with same key -> 409 conflict
            using (var conflictResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "submit_news_draft",
                BuildPayload("पटना समाचार ड्राफ्ट का संशोधित पाठ जो टकराव उत्पन्न करता है।")))
            {
                var errText = AssertToolError(conflictResp);
                Assert.Contains("409", errText, StringComparison.Ordinal);
            }

            // 7. Duplicate check matches existing title, slug, and source
            using (var dupResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "check_duplicate", new
            {
                title,
                slug,
                categoryId,
                districtId = patnaDistrictId,
                sources = new[] { new { name = "Official Bulletin", url = sourceUrl } }
            }))
            {
                var structured = AssertToolSuccess(dupResp);
                Assert.True(structured.GetProperty("exactHeadline").GetBoolean());
                Assert.True(structured.GetProperty("existingSlug").GetBoolean());
                Assert.True(structured.GetProperty("sharedSource").GetBoolean());
            }

            // 8. Invalid region rejected
            using (var invalidRegionResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "submit_news_draft", new
            {
                idempotencyKey = "pg-e2e-invalid-region",
                article = new
                {
                    title = "पटना अमान्य क्षेत्र परीक्षण",
                    slug = "patna-invalid-region-e2e",
                    summary = "सारांश।",
                    content = "बिहार में अमान्य जिला पहचानकर्ता का परीक्षण।",
                    categoryId,
                    districtId = Guid.NewGuid(),
                    seoTitle = "परीक्षण",
                    seoDescription = "विवरण",
                    socialCaption = "कैप्शन",
                    isBreakingNews = false,
                    isFeatured = false,
                    sources = new[] { new { name = "Official", url = "https://example.test/invalid-region" } }
                }
            }))
            {
                var errText = AssertToolError(invalidRegionResp);
                Assert.Contains("Invalid or inactive districtId", errText, StringComparison.Ordinal);
            }

            // 9. Missing source rejected
            using (var missingSourceResp = await CallToolAsync(mcpClient, mcpCallerRawKey, "submit_news_draft", new
            {
                idempotencyKey = "pg-e2e-missing-source",
                article = new
                {
                    title = "पटना बिना स्रोत परीक्षण",
                    slug = "patna-missing-source-e2e",
                    summary = "सारांश।",
                    content = "बिहार में बिना स्रोत लिंक के समाचार जमा करने का परीक्षण।",
                    categoryId,
                    districtId = patnaDistrictId,
                    seoTitle = "परीक्षण",
                    seoDescription = "विवरण",
                    socialCaption = "कैप्शन",
                    isBreakingNews = false,
                    isFeatured = false,
                    sources = Array.Empty<object>()
                }
            }))
            {
                var errText = AssertToolError(missingSourceResp);
                Assert.Contains("at least 1 verified source", errText, StringComparison.Ordinal);
            }

            Assert.Equal(1, await db.NewsArticles.CountAsync());

            // 10. Verify Khabarwa.Api direct POST /mcp: upload_media, search_media, resolve_region, submit_news_draft with featuredMediaId,
            //     Publish key reject_draft -> get_draft_status (rejectionReason), update_news_draft, publish_verified_draft, and search_recent_articles
            Guid pgMediaId;
            using (var pgUploadResp = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "upload_media", new
            {
                base64Data = $"data:image/png;base64,{CreateTestPngBase64()}",
                fileName = "pg-patna.png",
                altText = "पटना परीक्षण चित्र",
                credit = "Khabarwa Test",
                rightsNote = "Editorial test"
            }))
            {
                var structured = AssertToolSuccess(pgUploadResp);
                pgMediaId = structured.GetProperty("mediaId").GetGuid();
                Assert.Equal("image/webp", structured.GetProperty("contentType").GetString());
            }

            using (var pgResolveResp = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "resolve_region", new { query = "Patna", limit = 5 }))
            {
                var structured = AssertToolSuccess(pgResolveResp);
                Assert.NotEmpty(structured.GetProperty("matches").EnumerateArray());
            }

            const string apiDirectIdemKey = "pg-e2e-api-direct-bihar-02";
            const string apiDirectSlug = "patna-api-direct-mcp-e2e";
            object apiDirectArgs = new
            {
                idempotencyKey = apiDirectIdemKey,
                article = new
                {
                    title = "पटना में एपीआई होस्ट से सीधा एमसीपी परीक्षण",
                    slug = apiDirectSlug,
                    summary = "एपीआई होस्ट के इन-प्रोसेस एमसीपी से ड्राफ्ट जमा करने का परीक्षण।",
                    content = "बिहार की राजधानी पटना में सीधे एपीआई होस्ट पर एमसीपी के माध्यम से समाचार ड्राफ्ट जमा किया गया।",
                    categoryId,
                    districtId = patnaDistrictId,
                    featuredMediaId = pgMediaId,
                    seoTitle = "पटना सीधा एमसीपी",
                    seoDescription = "पटना में सीधा इन-प्रोसेस एमसीपी परीक्षण।",
                    socialCaption = "पटना समाचार परीक्षण।",
                    isBreakingNews = false,
                    isFeatured = false,
                    sources = new[] { new { name = "Official Bulletin", url = "https://example.test/pg-e2e-api-direct" } }
                }
            };

            Guid apiDirectArticleId;
            using (var apiSubmitResp = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "submit_news_draft", apiDirectArgs))
            {
                var structured = AssertToolSuccess(apiSubmitResp);
                apiDirectArticleId = structured.GetProperty("articleId").GetGuid();
                Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
                Assert.False(structured.GetProperty("replayed").GetBoolean());
            }

            using (var apiReplayResp = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "submit_news_draft", apiDirectArgs))
            {
                var structured = AssertToolSuccess(apiReplayResp);
                Assert.Equal(apiDirectArticleId, structured.GetProperty("articleId").GetGuid());
                Assert.True(structured.GetProperty("replayed").GetBoolean());
            }

            Assert.Equal(HttpStatusCode.NotFound, (await publicClient.GetAsync($"/api/v1/news/{apiDirectSlug}")).StatusCode);
            Assert.Equal(2, await db.NewsArticles.CountAsync());

            // Create a Publish key for Maker-Checker verification in real PostgreSQL
            var pgPubKeyResp = await adminClient.PostAsJsonAsync("/api/v1/admin/integration/mcp-keys",
                new CreateMcpKeyRequest("E2E Publish MCP Key", ValidDays: 30, IsEnabled: true, AccessMode: McpKeyAccessMode.Publish));
            Assert.Equal(HttpStatusCode.Created, pgPubKeyResp.StatusCode);
            var pgPubKey = Assert.IsType<CreatedMcpKey>(await pgPubKeyResp.Content.ReadFromJsonAsync<CreatedMcpKey>());

            using (var pgRejectResp = await CallToolAsync(apiDirectMcpClient, pgPubKey.Secret, "reject_draft", new
            {
                articleId = apiDirectArticleId,
                version = 1,
                reason = "कृपया अधिक स्पष्ट विवरण जोड़ें।"
            }))
            {
                var structured = AssertToolSuccess(pgRejectResp);
                Assert.Equal("Rejected", structured.GetProperty("status").GetString());
            }

            using (var pgStatusRejected = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "get_draft_status", new { id = apiDirectArticleId }))
            {
                var structured = AssertToolSuccess(pgStatusRejected);
                Assert.Equal("Rejected", structured.GetProperty("status").GetString());
                Assert.Contains("अधिक स्पष्ट विवरण", structured.GetProperty("rejectionReason").GetString());
            }

            using (var pgUpdateResp = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "update_news_draft", new
            {
                articleId = apiDirectArticleId,
                article = new
                {
                    title = "पटना में एपीआई होस्ट से अद्यतन एमसीपी परीक्षण",
                    slug = apiDirectSlug,
                    summary = "अद्यतन सारांश।",
                    content = "बिहार की राजधानी पटना में अद्यतन समाचार ड्राफ्ट सफलतापूर्वक जमा किया गया।",
                    categoryId,
                    districtId = patnaDistrictId,
                    featuredMediaId = pgMediaId,
                    version = 2,
                    seoTitle = "पटना अद्यतन एमसीपी",
                    seoDescription = "पटना अद्यतन परीक्षण।",
                    socialCaption = "पटना अद्यतन।",
                    isBreakingNews = false,
                    isFeatured = false,
                    sources = new[] { new { name = "Official Bulletin", url = "https://example.test/pg-e2e-api-direct" } },
                    english = new
                    {
                        title = "Updated MCP test in Patna from API host",
                        summary = "Updated English summary.",
                        content = "Updated news draft submitted successfully in Patna via API host."
                    }
                }
            }))
            {
                var structured = AssertToolSuccess(pgUpdateResp);
                Assert.Equal("PendingApproval", structured.GetProperty("status").GetString());
                Assert.Equal(3, structured.GetProperty("version").GetInt32());
            }

            using (var pgPublishResp = await CallToolAsync(apiDirectMcpClient, pgPubKey.Secret, "publish_verified_draft", new
            {
                articleId = apiDirectArticleId,
                version = 3,
                verificationNote = "Cross-verified against official bulletin.",
                featuredMediaId = pgMediaId
            }))
            {
                var structured = AssertToolSuccess(pgPublishResp);
                Assert.Equal("Published", structured.GetProperty("status").GetString());
                Assert.Equal($"/news/{apiDirectSlug}", structured.GetProperty("publicUrl").GetString());
            }

            // Verify English translation synced across publish transition and is publicly served immediately
            using (var publicArticleResp = await adminClient.GetAsync($"/api/v1/news/{apiDirectSlug}"))
            {
                publicArticleResp.EnsureSuccessStatusCode();
                using var pubArticleDoc = await ReadJsonAsync(publicArticleResp);
                var enProp = pubArticleDoc.RootElement.GetProperty("english");
                Assert.Equal("Updated MCP test in Patna from API host", enProp.GetProperty("title").GetString());
            }

            // Publish key updates published English translation via save_english_translation (version 5 -> 6)
            using (var pgSaveEnResp = await CallToolAsync(apiDirectMcpClient, pgPubKey.Secret, "save_english_translation", new
            {
                articleId = apiDirectArticleId,
                version = 5,
                title = "Patna API host MCP test verified in English",
                summary = "Verified English summary.",
                content = "Verified English body served on public article."
            }))
            {
                var structured = AssertToolSuccess(pgSaveEnResp);
                Assert.Equal(6, structured.GetProperty("version").GetInt32());
                Assert.True(structured.GetProperty("current").GetBoolean());
            }

            using (var publicUpdatedResp = await adminClient.GetAsync($"/api/v1/news/{apiDirectSlug}"))
            {
                publicUpdatedResp.EnsureSuccessStatusCode();
                using var pubUpdatedDoc = await ReadJsonAsync(publicUpdatedResp);
                Assert.Equal("Patna API host MCP test verified in English", pubUpdatedDoc.RootElement.GetProperty("english").GetProperty("title").GetString());
            }

            using (var pgRecentResp = await CallToolAsync(apiDirectMcpClient, mcpCallerRawKey, "search_recent_articles", new
            {
                query = "अद्यतन",
                districtId = patnaDistrictId,
                hours = 24,
                limit = 10
            }))
            {
                var structured = AssertToolSuccess(pgRecentResp);
                var found = Assert.Single(structured.GetProperty("articles").EnumerateArray());
                Assert.Equal(apiDirectArticleId, found.GetProperty("newsId").GetGuid());
            }

            // 10b. Real PostgreSQL OAuth 2.1 + PKCE flow on Khabarwa.Api
            using var oauthNoRedirectClient = apiApp.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var pgCodeVerifier = "pg_verifier_0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
            var pgChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(pgCodeVerifier)));
            const string pgRedirect = "https://vertexaisearch.cloud.google.com/oauth-redirect";
            var pgClientId = mcpKeyId.ToString("D");

            using (var pgAuthGet = await oauthNoRedirectClient.GetAsync(
                $"/oauth/authorize?client_id={Uri.EscapeDataString(pgClientId)}&redirect_uri={Uri.EscapeDataString(pgRedirect)}&response_type=code&code_challenge={Uri.EscapeDataString(pgChallenge)}&code_challenge_method=S256&state=pg-state"))
            {
                Assert.Equal(HttpStatusCode.OK, pgAuthGet.StatusCode);
                var pgHtml = await pgAuthGet.Content.ReadAsStringAsync();
                var pgReqToken = ExtractHiddenInputValue(pgHtml, "request_token");

                using var pgAuthPost = await oauthNoRedirectClient.PostAsync("/oauth/authorize", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["request_token"] = pgReqToken,
                    ["email"] = "admin@example.test",
                    ["password"] = "Admin-password-123!"
                }));
                Assert.Equal(HttpStatusCode.Redirect, pgAuthPost.StatusCode);
                var pgCode = QueryHelpers.ParseQuery(pgAuthPost.Headers.Location!.Query)["code"].ToString();

                using var pgTokenResp = await oauthNoRedirectClient.PostAsync("/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = pgCode,
                    ["redirect_uri"] = pgRedirect,
                    ["code_verifier"] = pgCodeVerifier,
                    ["client_id"] = pgClientId,
                    ["client_secret"] = mcpCallerRawKey
                }));
                Assert.Equal(HttpStatusCode.OK, pgTokenResp.StatusCode);
                using var pgTokenDoc = await ReadJsonAsync(pgTokenResp);
                var pgOAuthToken = pgTokenDoc.RootElement.GetProperty("access_token").GetString()!;

                using var pgOAuthMcpResp = await PostJsonRpcAsync(apiDirectMcpClient, pgOAuthToken, "tools/list", new { });
                Assert.Equal(HttpStatusCode.OK, pgOAuthMcpResp.StatusCode);
            }

            // 11. Revoke MCP key -> 401 Unauthorized on both Khabarwa.Mcp and Khabarwa.Api
            var revokeResp = await adminClient.PostAsync($"/api/v1/admin/integration/mcp-keys/{mcpKeyId}/revoke", null);
            Assert.Equal(HttpStatusCode.NoContent, revokeResp.StatusCode);
            using (var revokedPing = await PostJsonRpcAsync(mcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.Unauthorized, revokedPing.StatusCode);
            using (var apiRevokedPing = await PostJsonRpcAsync(apiDirectMcpClient, mcpCallerRawKey, "ping", new { }))
                Assert.Equal(HttpStatusCode.Unauthorized, apiRevokedPing.StatusCode);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static WebApplicationFactory<McpProgram> CreateMcpFactory(
        HttpMessageHandler upstreamHandler,
        string integrationApiKey = TestIntegrationApiKey,
        string? keysFilePath = null,
        (string Id, string RawSecret, bool Enabled, McpKeyAccessMode Mode)[]? extraLocalCallerSecrets = null)
    {
        var config = new Dictionary<string, string?>
        {
            ["KhabarwaMcp:ApiBaseUrl"] = "https://khabarwa.test",
            ["KhabarwaMcp:IntegrationApiKey"] = integrationApiKey,
            ["KhabarwaMcp:KeysFilePath"] = keysFilePath ?? string.Empty,
            ["KhabarwaMcp:CallerKeys:0:Id"] = "draft-key",
            ["KhabarwaMcp:CallerKeys:0:Name"] = "Draft Caller",
            ["KhabarwaMcp:CallerKeys:0:KeyHash"] = McpCallerKeyStore.ComputeKeyHashHex(TestCallerSecret),
            ["KhabarwaMcp:CallerKeys:0:Enabled"] = "true",
            ["KhabarwaMcp:CallerKeys:0:AccessMode"] = "draft",
            ["KhabarwaMcp:CallerKeys:1:Id"] = "disabled-key",
            ["KhabarwaMcp:CallerKeys:1:Name"] = "Disabled Caller",
            ["KhabarwaMcp:CallerKeys:1:KeyHash"] = McpCallerKeyStore.ComputeKeyHashHex(DisabledCallerSecret),
            ["KhabarwaMcp:CallerKeys:1:Enabled"] = "false",
            ["KhabarwaMcp:CallerKeys:1:AccessMode"] = "draft",
            ["KhabarwaMcp:CallerKeys:2:Id"] = "publish-key",
            ["KhabarwaMcp:CallerKeys:2:Name"] = "Publish Caller",
            ["KhabarwaMcp:CallerKeys:2:KeyHash"] = McpCallerKeyStore.ComputeKeyHashHex(PublishCallerSecret),
            ["KhabarwaMcp:CallerKeys:2:Enabled"] = "true",
            ["KhabarwaMcp:CallerKeys:2:AccessMode"] = "publish"
        };

        if (extraLocalCallerSecrets is not null)
        {
            var idx = 3;
            foreach (var extra in extraLocalCallerSecrets)
            {
                config[$"KhabarwaMcp:CallerKeys:{idx}:Id"] = extra.Id;
                config[$"KhabarwaMcp:CallerKeys:{idx}:Name"] = extra.Id;
                config[$"KhabarwaMcp:CallerKeys:{idx}:KeyHash"] = McpCallerKeyStore.ComputeKeyHashHex(extra.RawSecret);
                config[$"KhabarwaMcp:CallerKeys:{idx}:Enabled"] = extra.Enabled ? "true" : "false";
                config[$"KhabarwaMcp:CallerKeys:{idx}:AccessMode"] = extra.Mode == McpKeyAccessMode.Publish ? "publish" : "draft";
                idx++;
            }
        }

        return new WebApplicationFactory<McpProgram>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(config));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHttpClientFactory>();
                services.AddSingleton<IHttpClientFactory>(new DelegateHttpClientFactory(upstreamHandler));
            });
        });
    }

    private static async Task<HttpResponseMessage> PostJsonRpcAsync(
        HttpClient client,
        string? bearerToken,
        string method,
        object @params)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = Guid.NewGuid().ToString("N"),
                method,
                @params
            })
        };

        if (!string.IsNullOrEmpty(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> CallToolAsync(
        HttpClient client,
        string bearerToken,
        string toolName,
        object arguments) =>
        PostJsonRpcAsync(client, bearerToken, "tools/call", new
        {
            name = toolName,
            arguments
        });

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body);
    }

    private static JsonElement AssertToolSuccess(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        using var doc = JsonDocument.Parse(json);
        var result = doc.RootElement.GetProperty("result");
        Assert.False(result.GetProperty("isError").GetBoolean(), json);
        return result.GetProperty("structuredContent").Clone();
    }

    private static string AssertToolError(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        using var doc = JsonDocument.Parse(json);
        var result = doc.RootElement.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean(), json);
        return result.GetProperty("content")[0].GetProperty("text").GetString() ?? string.Empty;
    }

    private static object CreateValidDraftArguments(
        FakeKhabarwaApiHandler handler,
        string idempotencyKey,
        string slug,
        string title = "पटना में नई मेट्रो लाइन का शुभारंभ",
        string content = "बिहार की राजधानी पटना में आज नई मेट्रो लाइन का औपचारिक शुभारंभ किया गया।",
        string sourceUrl = "https://example.test/news-source",
        Guid? districtId = null,
        Guid? subdivisionId = null,
        Guid? blockId = null,
        object[]? sources = null)
    {
        return new
        {
            idempotencyKey,
            article = new
            {
                title,
                slug,
                summary = "पटना में विकास परियोजना से जुड़ा संक्षिप्त समाचार सारांश।",
                content,
                categoryId = handler.ActiveCategory.Id,
                districtId = districtId ?? handler.PatnaDistrict.Id,
                subdivisionId,
                blockId,
                seoTitle = "पटना समाचार परीक्षण",
                seoDescription = "पटना शहर की प्रमुख खबर का संक्षिप्त विवरण।",
                socialCaption = "पटना से बड़ी खबर।",
                isBreakingNews = false,
                isFeatured = false,
                sources = sources ?? [new { name = "Official Portal", url = sourceUrl }]
            }
        };
    }

    private static string CreateTestPngBase64()
    {
        using var bitmap = new SKBitmap(32, 32);
        bitmap.Erase(SKColors.DarkBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return Convert.ToBase64String(png.ToArray());
    }

    private static string ExtractHiddenInputValue(string html, string inputName)
    {
        var match = Regex.Match(
            html,
            $@"name=""{Regex.Escape(inputName)}""\s+value=""([^""]+)""",
            RegexOptions.CultureInvariant);
        Assert.True(match.Success, $"Hidden input '{inputName}' not found in HTML.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private sealed class DelegateHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed record ObservedRequest(
        string Method,
        string Path,
        string? ApiKey,
        string? IdempotencyKey,
        string? AuthorizationHeader);

    private sealed record SimulatedDbCallerKey(
        Guid Id,
        string Name,
        string KeyHash,
        bool IsEnabled,
        McpKeyAccessMode AccessMode,
        bool Revoked,
        bool Expired);

    private sealed class FakeKhabarwaApiHandler(string expectedApiKey) : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, (string PayloadHash, IngestedNews News)> _receipts = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<Guid, (IngestedNews News, SaveArticleRequest Article)> _articles = new();
        private readonly ConcurrentDictionary<string, SimulatedDbCallerKey> _dbCallerKeys = new(StringComparer.Ordinal);

        public RegionItem BiharState { get; } = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), null, "Bihar", "बिहार", "bihar", true);
        public RegionItem PatnaDivision { get; } = new(Guid.Parse("22222222-2222-2222-2222-222222222222"), Guid.Parse("11111111-1111-1111-1111-111111111111"), "Patna", "पटना", "patna-div", true);
        public RegionItem PatnaDistrict { get; } = new(Guid.Parse("33333333-3333-3333-3333-333333333333"), Guid.Parse("22222222-2222-2222-2222-222222222222"), "Patna", "पटना", "patna", true);
        public RegionItem InactiveDistrict { get; } = new(Guid.Parse("33333333-3333-3333-3333-333333333399"), Guid.Parse("22222222-2222-2222-2222-222222222222"), "Old District", "पुराना जिला", "old-district", false);
        public RegionItem PatnaSadarSubdivision { get; } = new(Guid.Parse("44444444-4444-4444-4444-444444444444"), Guid.Parse("33333333-3333-3333-3333-333333333333"), "Patna Sadar", "पटना सदर", "patna-sadar", true);
        public RegionItem OtherDistrictSubdivision { get; } = new(Guid.Parse("44444444-4444-4444-4444-444444444499"), Guid.Parse("33333333-3333-3333-3333-333333333388"), "Gaya Sadar", "गया सदर", "gaya-sadar", true);
        public RegionItem PhulwariBlock { get; } = new(Guid.Parse("55555555-5555-5555-5555-555555555555"), Guid.Parse("44444444-4444-4444-4444-444444444444"), "Phulwari", "फुलवारी", "phulwari", true);
        public RegionItem OtherSubdivisionBlock { get; } = new(Guid.Parse("55555555-5555-5555-5555-555555555599"), Guid.Parse("44444444-4444-4444-4444-444444444499"), "Bodh Gaya", "बोधगया", "bodh-gaya", true);
        public CategoryItem ActiveCategory { get; } = new(Guid.Parse("66666666-6666-6666-6666-666666666666"), "Governance", "शासन", "governance", true, 1);

        public List<ObservedRequest> ObservedRequests { get; } = [];
        public List<IngestedNews> PublicFeed { get; } = [];
        public IngestNewsRequest? LastIngestedPayload { get; private set; }
        public Exception? NextIngestException { get; set; }
        public (HttpStatusCode StatusCode, string Body)? NextIngestErrorResponse { get; set; }
        public Exception? NextVerifyCallerException { get; set; }
        public (HttpStatusCode StatusCode, string Body)? NextVerifyCallerErrorResponse { get; set; }

        public void SeedDbCallerKey(
            string idSeed,
            string name,
            string rawSecret,
            bool isEnabled,
            McpKeyAccessMode accessMode,
            bool revoked = false,
            bool expired = false)
        {
            var hash = McpCallerKeyStore.ComputeKeyHashHex(rawSecret);
            var id = Guid.NewGuid();
            _dbCallerKeys[hash] = new SimulatedDbCallerKey(id, name, hash, isEnabled, accessMode, revoked, expired);
        }

        public Guid SeedExistingDraft(string slug, string status)
        {
            var id = Guid.NewGuid();
            var news = new IngestedNews(id, status, slug, 1, null);
            var article = new SaveArticleRequest("सीडेड समाचार", slug, "सारांश", "सामग्री", ActiveCategory.Id, PatnaDistrict.Id,
                "एसईओ", "विवरण", "कैप्शन", false, false, null, [new ArticleSourceInput("Source", "https://example.test/seeded")]);
            _articles[id] = (news, article);
            return id;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var apiKey = request.Headers.TryGetValues("X-API-Key", out var apiVals) ? apiVals.FirstOrDefault() : null;
            var idempotencyKey = request.Headers.TryGetValues("Idempotency-Key", out var idemVals) ? idemVals.FirstOrDefault() : null;
            var authHeader = request.Headers.Authorization?.ToString();
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var query = request.RequestUri?.Query ?? string.Empty;

            lock (ObservedRequests)
                ObservedRequests.Add(new ObservedRequest(request.Method.Method, path, apiKey, idempotencyKey, authHeader));

            if (request.Method == HttpMethod.Get && path == "/api/v1/news/latest")
                return JsonResponse(HttpStatusCode.OK, new PublicNewsPage([], 0, 1, 20));

            if (request.Method == HttpMethod.Get && path.StartsWith("/api/v1/news/", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            if (!string.Equals(apiKey, expectedApiKey, StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);

            if (request.Method == HttpMethod.Post && path == "/api/v1/integration/mcp/verify-caller")
            {
                if (NextVerifyCallerException is not null)
                    throw NextVerifyCallerException;

                if (NextVerifyCallerErrorResponse is { } verifyErr)
                {
                    return new HttpResponseMessage(verifyErr.StatusCode)
                    {
                        Content = new StringContent(verifyErr.Body, Encoding.UTF8, "application/json")
                    };
                }

                var verifyReq = await request.Content!.ReadFromJsonAsync<VerifyMcpCallerRequest>(WebJson, cancellationToken);
                Assert.NotNull(verifyReq);
                var incomingHash = McpCallerKeyStore.ComputeKeyHashHex(verifyReq.CallerSecret.Trim());
                if (!_dbCallerKeys.TryGetValue(incomingHash, out var foundKey) || foundKey.Revoked || foundKey.Expired)
                    return JsonResponse(HttpStatusCode.OK, new VerifyMcpCallerResponse(false, 401, "Invalid MCP caller key."));

                if (!foundKey.IsEnabled)
                    return JsonResponse(HttpStatusCode.OK, new VerifyMcpCallerResponse(false, 403, "MCP caller key is disabled.", foundKey.Id, foundKey.Name, foundKey.AccessMode));

                if (foundKey.AccessMode != McpKeyAccessMode.Draft)
                    return JsonResponse(HttpStatusCode.OK, new VerifyMcpCallerResponse(false, 403, "This MCP server is draft-only; publish access is disabled.", foundKey.Id, foundKey.Name, foundKey.AccessMode));

                return JsonResponse(HttpStatusCode.OK, new VerifyMcpCallerResponse(true, 200, null, foundKey.Id, foundKey.Name, foundKey.AccessMode));
            }

            if (request.Method == HttpMethod.Get && path == "/api/v1/integration/regions")
                return JsonResponse(HttpStatusCode.OK, new[] { PatnaDistrict });

            if (request.Method == HttpMethod.Get && path.StartsWith("/api/v1/integration/regions/", StringComparison.Ordinal))
            {
                var level = path["/api/v1/integration/regions/".Length..];
                var parentId = ParseQueryGuid(query, "parentId");
                var items = level.ToLowerInvariant() switch
                {
                    "state" => [BiharState],
                    "division" when parentId == BiharState.Id => [PatnaDivision],
                    "district" when parentId == PatnaDivision.Id => [PatnaDistrict],
                    "subdivision" when parentId == PatnaDistrict.Id => [PatnaSadarSubdivision],
                    "block" when parentId == PatnaSadarSubdivision.Id => [PhulwariBlock],
                    _ => Array.Empty<RegionItem>()
                };
                return JsonResponse(HttpStatusCode.OK, items);
            }

            if (request.Method == HttpMethod.Get && path == "/api/v1/integration/categories")
                return JsonResponse(HttpStatusCode.OK, new[] { ActiveCategory });

            if (request.Method == HttpMethod.Post && path == "/api/v1/integration/news/check-duplicate")
            {
                var checkReq = await request.Content!.ReadFromJsonAsync<DuplicateCheckRequest>(WebJson, cancellationToken);
                Assert.NotNull(checkReq);
                var exactHeadline = _articles.Values.Any(x => string.Equals(x.Article.Title, checkReq.Title, StringComparison.OrdinalIgnoreCase));
                var existingSlug = _articles.Values.Any(x => string.Equals(x.Article.Slug, checkReq.Slug, StringComparison.OrdinalIgnoreCase));
                var requestedUrls = (checkReq.Sources ?? []).Select(s => s.Url).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var sharedSource = _articles.Values.Any(x => x.Article.Sources.Any(s => requestedUrls.Contains(s.Url)));
                return JsonResponse(HttpStatusCode.OK, new DuplicateCheckResponse(exactHeadline, existingSlug, sharedSource));
            }

            if (request.Method == HttpMethod.Post && path == "/api/v1/integration/news/ingest")
            {
                if (NextIngestException is not null)
                    throw NextIngestException;

                if (NextIngestErrorResponse is { } errResp)
                {
                    return new HttpResponseMessage(errResp.StatusCode)
                    {
                        Content = new StringContent(errResp.Body, Encoding.UTF8, "application/json")
                    };
                }

                if (string.IsNullOrWhiteSpace(idempotencyKey))
                    return JsonResponse(HttpStatusCode.BadRequest, new { title = "Idempotency-Key is required." });

                var rawBody = await request.Content!.ReadAsStringAsync(cancellationToken);
                var ingestReq = JsonSerializer.Deserialize<IngestNewsRequest>(rawBody, WebJson);
                Assert.NotNull(ingestReq);
                LastIngestedPayload = ingestReq;

                var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawBody)));
                if (_receipts.TryGetValue(idempotencyKey, out var existing))
                {
                    if (!string.Equals(existing.PayloadHash, payloadHash, StringComparison.Ordinal))
                        return JsonResponse(HttpStatusCode.Conflict, new { title = "Idempotency key reused with different payload." });

                    return JsonResponse(HttpStatusCode.OK, existing.News);
                }

                var collision = _articles.Values.Any(x =>
                    string.Equals(x.Article.Slug, ingestReq.Article.Slug, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(x.Article.Title, ingestReq.Article.Title, StringComparison.OrdinalIgnoreCase));
                if (collision)
                    return JsonResponse(HttpStatusCode.Conflict, new { title = "Duplicate article slug or headline." });

                var created = new IngestedNews(Guid.NewGuid(), "PendingApproval", ingestReq.Article.Slug, 1, null);
                _receipts[idempotencyKey] = (payloadHash, created);
                _articles[created.NewsId] = (created, ingestReq.Article);
                return JsonResponse(HttpStatusCode.Created, created);
            }

            if (request.Method == HttpMethod.Get &&
                path.StartsWith("/api/v1/integration/news/", StringComparison.Ordinal) &&
                path.EndsWith("/status", StringComparison.Ordinal))
            {
                var idSegment = path["/api/v1/integration/news/".Length..^"/status".Length];
                if (Guid.TryParse(idSegment, out var id) && _articles.TryGetValue(id, out var found))
                    return JsonResponse(HttpStatusCode.OK, found.News);

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static Guid? ParseQueryGuid(string query, string key)
        {
            if (string.IsNullOrWhiteSpace(query))
                return null;

            foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var idx = pair.IndexOf('=');
                if (idx <= 0)
                    continue;

                if (string.Equals(pair[..idx], key, StringComparison.OrdinalIgnoreCase) &&
                    Guid.TryParse(Uri.UnescapeDataString(pair[(idx + 1)..]), out var parsed))
                {
                    return parsed;
                }
            }

            return null;
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, object body) =>
            new(status)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, WebJson), Encoding.UTF8, "application/json")
            };
    }

    private sealed class InMemoryInProcessMcpServices(string expectedIntegrationSecret)
        : IMcpKeyService, IIntegrationKeyService, IMasterDataService, INewsIntegrationService, IMediaService, IMcpGateway
    {
        private sealed record StoredKey(Guid Id, string Name, string Hash, bool Enabled, McpKeyAccessMode Mode, McpKeyPermissions? Permissions = null);
        private sealed record StoredArticle(
            Guid Id,
            SaveArticleRequest Article,
            string Status,
            int Version,
            DateTimeOffset CreatedAt,
            DateTimeOffset UpdatedAt,
            DateTimeOffset? PublishedAt,
            string? RejectionReason,
            int? EnglishSourceVersion = null);

        private readonly ConcurrentDictionary<string, StoredKey> _callerKeysByHash = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<Guid, string> _hashById = new();
        private readonly ConcurrentDictionary<string, (string PayloadHash, IngestedNews News)> _receipts = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<Guid, StoredArticle> _articles = new();
        private readonly ConcurrentDictionary<Guid, MediaItem> _media = new();
        private readonly ConcurrentDictionary<Guid, McpSocialPostSummary> _socialPosts = new();
        private readonly McpSocialAccountSummary _fbAccount = new(Guid.Parse("99999999-9999-9999-9999-999999999999"), "Facebook", "Khabarwa Official", true, DateTimeOffset.UtcNow);
        private readonly IntegrationIdentity _identity = new(Guid.Parse("77777777-7777-7777-7777-777777777777"), Guid.Parse("88888888-8888-8888-8888-888888888888"));

        public bool HasDefaultActiveKey { get; set; } = true;
        public CategoryItem Category { get; } = new(Guid.Parse("66666666-6666-6666-6666-666666666666"), "Governance", "शासन", "governance", true, 1);
        public RegionItem BiharState { get; } = new(Guid.Parse("11111111-1111-1111-1111-111111111111"), null, "Bihar", "बिहार", "bihar", true);
        public RegionItem PatnaDivision { get; } = new(Guid.Parse("22222222-2222-2222-2222-222222222222"), Guid.Parse("11111111-1111-1111-1111-111111111111"), "Patna", "पटना", "patna-div", true);
        public RegionItem SaranDivision { get; } = new(Guid.Parse("22222222-2222-2222-2222-222222222233"), Guid.Parse("11111111-1111-1111-1111-111111111111"), "Saran", "सारण", "saran-div", true);
        public RegionItem District { get; } = new(Guid.Parse("33333333-3333-3333-3333-333333333333"), Guid.Parse("22222222-2222-2222-2222-222222222222"), "Patna", "पटना", "patna", true);
        public RegionItem ChapraDistrict { get; } = new(Guid.Parse("33333333-3333-3333-3333-333333333344"), Guid.Parse("22222222-2222-2222-2222-222222222233"), "Chapra", "छपरा", "chapra", true);
        public RegionItem ChapraSubdivision { get; } = new(Guid.Parse("44444444-4444-4444-4444-444444444455"), Guid.Parse("33333333-3333-3333-3333-333333333344"), "Chapra Sadar", "छपरा सदर", "chapra-sadar", true);
        public RegionItem EkmaBlock { get; } = new(Guid.Parse("55555555-5555-5555-5555-555555555566"), Guid.Parse("44444444-4444-4444-4444-444444444455"), "Ekma", "एकमा", "ekma", true);

        public Guid AddCallerKey(string rawSecret, bool isEnabled, McpKeyAccessMode mode, McpKeyPermissions? permissions = null)
        {
            var id = Guid.NewGuid();
            var hash = McpCallerKeyStore.ComputeKeyHashHex(rawSecret);
            _callerKeysByHash[hash] = new StoredKey(id, $"Key-{mode}", hash, isEnabled, mode, permissions);
            _hashById[id] = hash;
            return id;
        }

        public void SetCallerKeyState(Guid id, bool isEnabled, McpKeyAccessMode mode, McpKeyPermissions? permissions = null)
        {
            if (_hashById.TryGetValue(id, out var hash) && _callerKeysByHash.TryGetValue(hash, out var current))
                _callerKeysByHash[hash] = current with { Enabled = isEnabled, Mode = mode, Permissions = permissions };
        }

        public Task<VerifyMcpCallerResponse> VerifyCallerAsync(string callerSecret, CancellationToken ct)
        {
            var hash = McpCallerKeyStore.ComputeKeyHashHex(callerSecret.Trim());
            return Task.FromResult(Evaluate(_callerKeysByHash.TryGetValue(hash, out var key) ? key : null));
        }

        public Task<VerifyMcpCallerResponse> VerifyByIdAsync(Guid id, CancellationToken ct)
        {
            var key = _hashById.TryGetValue(id, out var hash) && _callerKeysByHash.TryGetValue(hash, out var found) ? found : null;
            return Task.FromResult(Evaluate(key));
        }

        private static VerifyMcpCallerResponse Evaluate(StoredKey? key)
        {
            if (key is null)
                return new VerifyMcpCallerResponse(false, 401, "Invalid MCP caller key.");
            if (!key.Enabled)
                return new VerifyMcpCallerResponse(false, 403, "MCP caller key is disabled.", key.Id, key.Name, key.Mode);
            if (!Enum.IsDefined(key.Mode))
                return new VerifyMcpCallerResponse(false, 403, "Invalid MCP caller key access mode.", key.Id, key.Name, key.Mode);
            return new VerifyMcpCallerResponse(true, 200, null, key.Id, key.Name, key.Mode, key.Permissions);
        }

        public Task<IReadOnlyList<McpAccessKeyItem>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<McpAccessKeyItem>>([]);

        public Task<CreatedMcpKey?> CreateAsync(CreateMcpKeyRequest request, CancellationToken ct)
        {
            if (request.AccessMode is not McpKeyAccessMode mode || !Enum.IsDefined(mode))
                return Task.FromResult<CreatedMcpKey?>(null);

            var perms = request.Permissions ?? (mode == McpKeyAccessMode.Publish ? McpKeyPermissions.PublishDefault : McpKeyPermissions.DraftDefault);
            var secret = "khm_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            var id = AddCallerKey(secret, request.IsEnabled, mode, perms);
            var now = DateTimeOffset.UtcNow;
            var item = new McpAccessKeyItem(id, request.Name.Trim(), secret[..12], request.IsEnabled, mode, now, now.AddDays(request.ValidDays), null, perms);
            return Task.FromResult<CreatedMcpKey?>(new CreatedMcpKey(item, secret));
        }

        public Task<McpAccessKeyItem?> UpdateAccessAsync(Guid id, UpdateMcpKeyAccessRequest request, CancellationToken ct) => Task.FromResult<McpAccessKeyItem?>(null);
        public Task<bool> RevokeAsync(Guid id, CancellationToken ct) => Task.FromResult(false);

        public Task<IntegrationIdentity?> AuthenticateAsync(string secret, CancellationToken ct) =>
            Task.FromResult<IntegrationIdentity?>(string.Equals(secret, expectedIntegrationSecret, StringComparison.Ordinal) ? _identity : null);
        public Task<IntegrationIdentity?> ResolveDefaultActiveAsync(CancellationToken ct) =>
            Task.FromResult<IntegrationIdentity?>(HasDefaultActiveKey ? _identity : null);
        public Task<CreatedIntegrationKey?> CreateAsync(CreateIntegrationKeyRequest request, CancellationToken ct) => Task.FromResult<CreatedIntegrationKey?>(null);
        Task<IReadOnlyList<IntegrationKeyItem>> IIntegrationKeyService.ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<IntegrationKeyItem>>([]);
        Task<bool> IIntegrationKeyService.RevokeAsync(Guid id, CancellationToken ct) => Task.FromResult(false);

        public Task<IReadOnlyList<RegionItem>> RegionsAsync(RegionLevel level, Guid? parentId, bool includeInactive, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RegionItem>>(level switch
            {
                RegionLevel.State => [BiharState],
                RegionLevel.Division => [PatnaDivision, SaranDivision],
                RegionLevel.District => [District, ChapraDistrict],
                RegionLevel.Subdivision => [ChapraSubdivision],
                RegionLevel.Block => [EkmaBlock],
                _ => []
            });

        public Task<IReadOnlyList<CategoryItem>> CategoriesAsync(bool includeInactive, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CategoryItem>>([Category]);
        public Task<(MasterResult Result, CategoryItem? Item)> SaveCategoryAsync(Guid? id, CategoryRequest request, CancellationToken ct) =>
            Task.FromResult<(MasterResult, CategoryItem?)>((MasterResult.NotFound, null));
        public Task<(MasterResult Result, RegionItem? Item)> SaveRegionAsync(RegionLevel level, Guid? id, RegionRequest request, CancellationToken ct) =>
            Task.FromResult<(MasterResult, RegionItem?)>((MasterResult.NotFound, null));

        public Task<(IngestionResult Result, IngestedNews? News)> IngestAsync(IntegrationIdentity identity, string idempotencyKey, IngestNewsRequest request, CancellationToken ct)
        {
            var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, WebJson))));
            if (_receipts.TryGetValue(idempotencyKey, out var existing))
            {
                return string.Equals(existing.PayloadHash, payloadHash, StringComparison.Ordinal)
                    ? Task.FromResult<(IngestionResult, IngestedNews?)>((IngestionResult.Replayed, existing.News))
                    : Task.FromResult<(IngestionResult, IngestedNews?)>((IngestionResult.Conflict, null));
            }

            var now = DateTimeOffset.UtcNow;
            var id = Guid.NewGuid();
            var created = new IngestedNews(id, "PendingApproval", request.Article.Slug, 1, null);
            _receipts[idempotencyKey] = (payloadHash, created);
            _articles[id] = new StoredArticle(
                id,
                request.Article,
                "PendingApproval",
                1,
                now,
                now,
                null,
                null,
                request.Article.English is not null ? 1 : null);
            return Task.FromResult<(IngestionResult, IngestedNews?)>((IngestionResult.Created, created));
        }

        public Task<IngestedNews?> StatusAsync(IntegrationIdentity identity, Guid id, CancellationToken ct) =>
            Task.FromResult(_articles.TryGetValue(id, out var a)
                ? new IngestedNews(a.Id, a.Status, a.Article.Slug, a.Version, a.Status == "Published" ? $"/news/{a.Article.Slug}" : null)
                : null);

        public Task<IReadOnlyList<IngestedNews>> RecentAsync(IntegrationIdentity identity, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<IngestedNews>>([]);

        public Task<DuplicateCheckResponse?> CheckDuplicatesAsync(DuplicateCheckRequest request, CancellationToken ct) =>
            Task.FromResult<DuplicateCheckResponse?>(new DuplicateCheckResponse(false, false, false));

        public Task<MediaPage> ListAsync(Guid actorId, bool isAdmin, string? search, int page, int pageSize, CancellationToken ct, bool unusedOnly = false)
        {
            var items = _media.Values
                .Where(m => string.IsNullOrWhiteSpace(search) ||
                            m.OriginalName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                            m.AltText.Contains(search, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(m => m.CreatedAt)
                .Take(pageSize)
                .ToList();
            return Task.FromResult(new MediaPage(items, items.Count, page, pageSize));
        }

        public Task<MediaContent?> GetContentAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct) => Task.FromResult<MediaContent?>(null);
        public Task<MediaItem?> CropAsync(Guid id, Guid actorId, bool isAdmin, MediaCropRequest crop, CancellationToken ct) => Task.FromResult<MediaItem?>(null);
        public Task<MediaDeleteResult> DeleteUnusedAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct) => Task.FromResult(MediaDeleteResult.NotFound);
        public Task<MediaContent?> ThumbnailAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct) => Task.FromResult<MediaContent?>(null);

        public Task<MediaItem?> UploadAsync(Guid actorId, MediaUpload upload, CancellationToken ct)
        {
            using var stream = new SKMemoryStream(upload.Bytes);
            using var codec = SKCodec.Create(stream);
            if (codec is null)
                return Task.FromResult<MediaItem?>(null);

            using var bitmap = SKBitmap.Decode(codec);
            if (bitmap is null)
                return Task.FromResult<MediaItem?>(null);

            using var image = SKImage.FromBitmap(bitmap);
            using var webp = image.Encode(SKEncodedImageFormat.Webp, 82);
            if (webp is null)
                return Task.FromResult<MediaItem?>(null);

            var id = Guid.NewGuid();
            var item = new MediaItem(id, upload.OriginalName, upload.AltText, upload.Credit, upload.RightsNote, "image/webp",
                bitmap.Width, bitmap.Height, webp.Size, DateTimeOffset.UtcNow, false);
            _media[id] = item;
            return Task.FromResult<MediaItem?>(item);
        }

        public Task<IReadOnlyList<RegionItem>> GetDistrictsAsync(Guid? divisionId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<RegionItem>>([District, ChapraDistrict]);

        public Task<IReadOnlyList<RegionItem>> GetRegionsByLevelAsync(string level, Guid? parentId, CancellationToken ct) =>
            RegionsAsync(Enum.Parse<RegionLevel>(level, true), parentId, false, ct);

        public Task<IReadOnlyList<CategoryItem>> GetCategoriesAsync(CancellationToken ct) =>
            CategoriesAsync(false, ct);

        public Task<DuplicateCheckResponse> CheckDuplicateAsync(DuplicateCheckRequest request, CancellationToken ct) =>
            Task.FromResult(new DuplicateCheckResponse(false, false, false));

        public async Task<(IngestedNews News, bool Replayed)> SubmitDraftAsync(string idempotencyKey, SaveArticleRequest article, CancellationToken ct)
        {
            if (!HasDefaultActiveKey)
                throw new McpUpstreamException(403, "No active IntegrationApiKey with an active BackOfficeUser exists in database. Create one in /admin/integration.");

            var (res, news) = await IngestAsync(_identity, idempotencyKey, new IngestNewsRequest(article), ct);
            return res switch
            {
                IngestionResult.Created when news is not null => (news, false),
                IngestionResult.Replayed when news is not null => (news, true),
                IngestionResult.Conflict => throw new McpUpstreamException(409, "Duplicate article or idempotency key reused with different data."),
                _ => throw new McpUpstreamException(400, "Invalid article.")
            };
        }

        public Task<IngestedNews?> GetDraftStatusAsync(Guid articleId, CancellationToken ct) =>
            StatusAsync(_identity, articleId, ct);

        public Task<IReadOnlyList<ResolvedRegionMatch>> ResolveRegionAsync(string query, int limit, CancellationToken ct)
        {
            var matches = new List<ResolvedRegionMatch>();
            if (query.Contains("Ekma", StringComparison.OrdinalIgnoreCase) || query.Contains("Chapra", StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(new ResolvedRegionMatch(
                    BiharState.Id, BiharState.Name, SaranDivision.Id, SaranDivision.Name,
                    ChapraDistrict.Id, ChapraDistrict.Name, ChapraSubdivision.Id, ChapraSubdivision.Name,
                    EkmaBlock.Id, EkmaBlock.Name, "Block"));
            }
            else if (query.Contains("Patna", StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(new ResolvedRegionMatch(
                    BiharState.Id, BiharState.Name, PatnaDivision.Id, PatnaDivision.Name,
                    District.Id, District.Name, null, null, null, null, "District"));
            }
            return Task.FromResult<IReadOnlyList<ResolvedRegionMatch>>(matches.Take(limit).ToList());
        }

        public async Task<IReadOnlyList<McpMediaSummary>> SearchMediaAsync(string? query, int limit, CancellationToken ct)
        {
            var page = await ListAsync(_identity.OwnerId, true, query, 1, limit, ct);
            return page.Items.Select(m => new McpMediaSummary(
                m.Id, m.OriginalName, m.AltText, m.Credit, m.ContentType, m.Width, m.Height,
                (int)m.SizeBytes, $"/api/v1/media/{m.Id:D}/thumbnail", m.CreatedAt)).ToList();
        }

        public async Task<McpMediaSummary> UploadMediaAsync(UploadMcpMediaRequest request, CancellationToken ct)
        {
            var raw = request.Base64Data!;
            var marker = raw.IndexOf(";base64,", StringComparison.OrdinalIgnoreCase);
            if (marker >= 0) raw = raw[(marker + ";base64,".Length)..];
            var bytes = Convert.FromBase64String(raw);
            var saved = await UploadAsync(_identity.OwnerId, new MediaUpload(request.FileName ?? "upload.png", request.AltText, request.Credit, request.RightsNote ?? "Editorial", bytes), ct)
                ?? throw new McpUpstreamException(400, "Invalid image.");
            return new McpMediaSummary(saved.Id, saved.OriginalName, saved.AltText, saved.Credit, saved.ContentType,
                saved.Width, saved.Height, (int)saved.SizeBytes, $"/api/v1/media/{saved.Id:D}/thumbnail", saved.CreatedAt);
        }

        public Task<McpDraftStatusResult?> GetDraftDetailStatusAsync(Guid articleId, CancellationToken ct)
        {
            if (!HasDefaultActiveKey)
                throw new McpUpstreamException(403, "No active IntegrationApiKey with an active BackOfficeUser exists in database. Create one in /admin/integration.");

            if (!_articles.TryGetValue(articleId, out var a))
                return Task.FromResult<McpDraftStatusResult?>(null);

            return Task.FromResult<McpDraftStatusResult?>(new McpDraftStatusResult(
                a.Id, a.Status, a.Article.Slug, a.Version,
                a.Status == "Published" ? $"/news/{a.Article.Slug}" : null,
                a.Article.FeaturedMediaId, a.RejectionReason));
        }

        public Task<IReadOnlyList<McpDraftSummary>> ListMyDraftsAsync(string? status, int limit, CancellationToken ct)
        {
            var items = _articles.Values
                .Where(a => string.IsNullOrWhiteSpace(status) || string.Equals(a.Status, status, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a => a.UpdatedAt)
                .Take(limit)
                .Select(ToSummary)
                .ToList();
            return Task.FromResult<IReadOnlyList<McpDraftSummary>>(items);
        }

        public Task<IngestedNews> UpdateDraftAsync(Guid articleId, SaveArticleRequest article, CancellationToken ct)
        {
            if (!_articles.TryGetValue(articleId, out var existing))
                throw new McpUpstreamException(404, "Draft not found.");
            if (existing.Version != article.Version)
                throw new McpUpstreamException(409, "Version conflict.");

            var nextVersion = existing.Version + 1;
            var updated = existing with
            {
                Article = article with { Version = nextVersion },
                Status = "PendingApproval",
                Version = nextVersion,
                UpdatedAt = DateTimeOffset.UtcNow,
                EnglishSourceVersion = article.English is not null ? nextVersion : existing.EnglishSourceVersion
            };
            _articles[articleId] = updated;
            return Task.FromResult(new IngestedNews(updated.Id, updated.Status, updated.Article.Slug, updated.Version, null));
        }

        public Task<IReadOnlyList<McpRecentArticleSummary>> SearchRecentArticlesAsync(string? query, Guid? districtId, Guid? categoryId, int hours, int limit, CancellationToken ct)
        {
            var items = _articles.Values
                .Where(a => a.Status == "Published"
                    && (!districtId.HasValue || a.Article.DistrictId == districtId.Value)
                    && (!categoryId.HasValue || a.Article.CategoryId == categoryId.Value)
                    && (string.IsNullOrWhiteSpace(query) || a.Article.Title.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .Take(limit)
                .Select(a => new McpRecentArticleSummary(
                    a.Id, a.Article.Title, a.Article.Slug, a.Article.Summary, Category.Name,
                    a.Article.DistrictId == ChapraDistrict.Id ? ChapraDistrict.Name : District.Name,
                    a.Article.FeaturedMediaId, a.PublishedAt ?? a.UpdatedAt, $"/news/{a.Article.Slug}"))
                .ToList();
            return Task.FromResult<IReadOnlyList<McpRecentArticleSummary>>(items);
        }

        public Task<IReadOnlyList<McpDraftSummary>> ListPendingDraftsAsync(Guid? districtId, Guid? categoryId, int limit, CancellationToken ct)
        {
            var items = _articles.Values
                .Where(a => a.Status is "PendingApproval" or "UnderReview"
                    && (!districtId.HasValue || a.Article.DistrictId == districtId.Value)
                    && (!categoryId.HasValue || a.Article.CategoryId == categoryId.Value))
                .Take(limit)
                .Select(ToSummary)
                .ToList();
            return Task.FromResult<IReadOnlyList<McpDraftSummary>>(items);
        }

        public Task<McpDraftDetail?> GetPendingDraftDetailAsync(Guid articleId, CancellationToken ct)
        {
            if (!_articles.TryGetValue(articleId, out var a))
                return Task.FromResult<McpDraftDetail?>(null);

            return Task.FromResult<McpDraftDetail?>(new McpDraftDetail(
                a.Id, a.Article.Title, a.Article.Slug, a.Article.Summary, a.Article.Content, a.Status, a.Version,
                a.Article.CategoryId, Category.Name, a.Article.DistrictId,
                a.Article.DistrictId == ChapraDistrict.Id ? ChapraDistrict.Name : District.Name,
                a.Article.SubdivisionId, null, a.Article.BlockId, null, a.Article.FeaturedMediaId,
                a.Article.Tags ?? [], a.Article.Sources, a.Article.SeoTitle, a.Article.SeoDescription, a.Article.SocialCaption,
                a.Article.IsBreakingNews, a.Article.IsFeatured, a.Article.EventAt, a.CreatedAt, a.UpdatedAt, a.RejectionReason, true,
                a.Article.English, a.Article.English is not null && a.EnglishSourceVersion == a.Version,
                _socialPosts.Values.Where(p => p.ArticleId == articleId).ToList()));
        }

        public Task<McpWorkflowActionResult> PublishVerifiedDraftAsync(McpCallerContext caller, Guid articleId, int version, string verificationNote, Guid? featuredMediaId, ArticleTranslation? english, FacebookPostDraftInput? facebookPost, CancellationToken ct)
        {
            if (caller.AccessMode != McpKeyAccessMode.Publish)
                throw new McpUpstreamException(403, "Publish mode required.");
            if (!_articles.TryGetValue(articleId, out var a))
                throw new McpUpstreamException(404, "Draft not found.");
            if (a.Version != version)
                throw new McpUpstreamException(409, "Version conflict.");

            var now = DateTimeOffset.UtcNow;
            var nextVersion = a.Version + 2;
            var updatedArticle = featuredMediaId.HasValue ? a.Article with { FeaturedMediaId = featuredMediaId.Value } : a.Article;
            if (english is not null)
                updatedArticle = updatedArticle with { English = english };
            var hasCurrentEnglish = english is not null || (a.Article.English is not null && a.EnglishSourceVersion == a.Version);
            _articles[articleId] = a with
            {
                Article = updatedArticle,
                Status = "Published",
                Version = nextVersion,
                UpdatedAt = now,
                PublishedAt = now,
                EnglishSourceVersion = hasCurrentEnglish ? nextVersion : a.EnglishSourceVersion
            };
            foreach (var post in _socialPosts.Values.Where(p => p.ArticleId == articleId && p.Status == "Draft").ToList())
                _socialPosts[post.SocialPostId] = post with { Status = "Ready", UpdatedAt = now };
            if (facebookPost is not null)
                SaveFacebookPostDraftAsync(caller, articleId, facebookPost, ct).GetAwaiter().GetResult();
            return Task.FromResult(new McpWorkflowActionResult(articleId, "Published", updatedArticle.Slug, nextVersion, now, now, $"/news/{updatedArticle.Slug}", verificationNote));
        }

        public Task<McpWorkflowActionResult> RejectDraftAsync(McpCallerContext caller, Guid articleId, int version, string reason, CancellationToken ct)
        {
            if (caller.AccessMode != McpKeyAccessMode.Publish)
                throw new McpUpstreamException(403, "Publish mode required.");
            if (!_articles.TryGetValue(articleId, out var a))
                throw new McpUpstreamException(404, "Draft not found.");
            if (a.Version != version)
                throw new McpUpstreamException(409, "Version conflict.");

            var now = DateTimeOffset.UtcNow;
            var nextVersion = a.Version + 1;
            _articles[articleId] = a with { Status = "Rejected", Version = nextVersion, UpdatedAt = now, RejectionReason = reason };
            return Task.FromResult(new McpWorkflowActionResult(articleId, "Rejected", a.Article.Slug, nextVersion, now, null, null, reason));
        }

        public Task<McpEnglishTranslationState?> GetEnglishTranslationAsync(McpCallerContext caller, Guid articleId, CancellationToken ct)
        {
            if (!_articles.TryGetValue(articleId, out var a))
                return Task.FromResult<McpEnglishTranslationState?>(null);

            return Task.FromResult<McpEnglishTranslationState?>(new McpEnglishTranslationState(
                a.Id, a.Status, a.Version, a.Article.Title, a.Article.Summary, a.Article.Content,
                a.Article.English, a.Article.English is not null && a.EnglishSourceVersion == a.Version));
        }

        public Task<McpEnglishTranslationState> SaveEnglishTranslationAsync(McpCallerContext caller, Guid articleId, SaveTranslationRequest request, CancellationToken ct)
        {
            if (!_articles.TryGetValue(articleId, out var a))
                throw new McpUpstreamException(404, "Article not found.");
            if (caller.AccessMode != McpKeyAccessMode.Publish && a.Status is not ("PendingApproval" or "Rejected"))
                throw new McpUpstreamException(403, "Draft-only keys require Publish mode to edit published English translations.");
            if (a.Version != request.Version)
                throw new McpUpstreamException(409, $"Version conflict: expected version {a.Version}.");

            var nextVersion = a.Version + 1;
            var english = new ArticleTranslation(request.Title.Trim(), request.Summary.Trim(), request.Content.Trim());
            var updated = a with
            {
                Article = a.Article with { English = english },
                Version = nextVersion,
                UpdatedAt = DateTimeOffset.UtcNow,
                EnglishSourceVersion = nextVersion
            };
            _articles[articleId] = updated;
            return Task.FromResult(new McpEnglishTranslationState(
                updated.Id, updated.Status, updated.Version, updated.Article.Title, updated.Article.Summary,
                updated.Article.Content, updated.Article.English, true));
        }

        public Task<IReadOnlyList<McpSocialAccountSummary>> ListSocialAccountsAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<McpSocialAccountSummary>>([_fbAccount]);

        public Task<McpSocialPostSummary> SaveFacebookPostDraftAsync(McpCallerContext caller, Guid articleId, FacebookPostDraftInput input, CancellationToken ct)
        {
            if (!_articles.TryGetValue(articleId, out var a))
                throw new McpUpstreamException(404, "Article not found.");
            if (caller.AccessMode != McpKeyAccessMode.Publish && a.Status is not ("PendingApproval" or "Rejected"))
                throw new McpUpstreamException(403, "Publish mode required for published articles.");

            var existing = _socialPosts.Values.FirstOrDefault(p => p.ArticleId == articleId && p.AccountId == _fbAccount.AccountId);
            var id = existing?.SocialPostId ?? Guid.NewGuid();
            var url = $"https://www.khabarwa.live/news/{a.Article.Slug}";
            var status = a.Status == "Published" ? "Ready" : "Draft";
            var caption = string.IsNullOrWhiteSpace(input.Caption) ? a.Article.Title : input.Caption.Trim();
            var saved = new McpSocialPostSummary(
                id, articleId, _fbAccount.AccountId, "Facebook", status, caption, url, "",
                input.LinkInComment, input.LinkInComment ? $"पूरी खबर पढ़ें:\n{url}" : null,
                "", "", "", 0, DateTimeOffset.UtcNow, null);
            _socialPosts[id] = saved;
            return Task.FromResult(saved);
        }

        public Task<IReadOnlyList<McpSocialPostSummary>> ListSocialPostsAsync(Guid? articleId, string? status, int limit, CancellationToken ct)
        {
            var items = _socialPosts.Values
                .Where(p => (!articleId.HasValue || p.ArticleId == articleId.Value) &&
                            (string.IsNullOrWhiteSpace(status) || p.Status == status))
                .Take(limit)
                .ToList();
            return Task.FromResult<IReadOnlyList<McpSocialPostSummary>>(items);
        }

        public Task<McpSocialPostSummary> PublishSocialPostAsync(McpCallerContext caller, Guid socialPostId, CancellationToken ct)
        {
            if (caller.AccessMode != McpKeyAccessMode.Publish)
                throw new McpUpstreamException(403, "Publish mode required.");
            if (!_socialPosts.TryGetValue(socialPostId, out var post))
                throw new McpUpstreamException(404, "Social post not found.");
            if (post.Status != "Ready")
                throw new McpUpstreamException(409, "Social post is not Ready.");

            var now = DateTimeOffset.UtcNow;
            var published = post with
            {
                Status = "Published",
                ExternalPostId = "fb_post_123",
                CommentId = post.LinkInComment ? "fb_comment_456" : "",
                Attempts = post.Attempts + 1,
                UpdatedAt = now,
                PublishedAt = now
            };
            _socialPosts[socialPostId] = published;
            return Task.FromResult(published);
        }

        public Task<BulkNewsWorkflowResult> BulkPublishDraftsAsync(McpCallerContext caller, bool publish, IReadOnlyList<Guid>? articleIds, Guid? districtId, Guid? categoryId, string note, int limit, CancellationToken ct)
        {
            if (caller.AccessMode != McpKeyAccessMode.Publish)
                throw new McpUpstreamException(403, "Publish mode required.");

            var targets = _articles.Values
                .Where(a => articleIds is { Count: > 0 }
                    ? articleIds.Contains(a.Id)
                    : (publish ? a.Status is "PendingApproval" or "UnderReview" or "Approved" : a.Status is "PendingApproval" or "UnderReview"))
                .Take(limit)
                .ToList();

            var items = new List<BulkNewsWorkflowItemResult>(targets.Count);
            var now = DateTimeOffset.UtcNow;
            foreach (var t in targets)
            {
                var nextStatus = publish ? "Published" : "Approved";
                var nextVer = t.Version + (publish && t.Status != "Approved" ? 2 : 1);
                _articles[t.Id] = t with { Status = nextStatus, Version = nextVer, UpdatedAt = now, PublishedAt = publish ? now : t.PublishedAt };
                if (publish)
                {
                    foreach (var post in _socialPosts.Values.Where(p => p.ArticleId == t.Id && p.Status == "Draft").ToList())
                        _socialPosts[post.SocialPostId] = post with { Status = "Ready", UpdatedAt = now };
                }
                items.Add(new BulkNewsWorkflowItemResult(t.Id, nextStatus, true));
            }
            return Task.FromResult(new BulkNewsWorkflowResult(items.Count, items.Count, 0, items));
        }

        public Task<BulkSocialResult> PrepareAllFacebookPostsAsync(McpCallerContext caller, Guid? accountId, bool linkInComment, int limit, CancellationToken ct)
        {
            if (caller.AccessMode != McpKeyAccessMode.Publish)
                throw new McpUpstreamException(403, "Publish mode required.");

            var publishedArticles = _articles.Values
                .Where(a => a.Status == "Published" && !_socialPosts.Values.Any(p => p.ArticleId == a.Id && p.AccountId == _fbAccount.AccountId))
                .Take(limit)
                .ToList();

            var items = new List<BulkSocialItemResult>(publishedArticles.Count);
            foreach (var a in publishedArticles)
            {
                var saved = SaveFacebookPostDraftAsync(caller, a.Id, new FacebookPostDraftInput(null, linkInComment, accountId), ct).GetAwaiter().GetResult();
                items.Add(new BulkSocialItemResult(saved.SocialPostId, a.Id, saved.Status, true));
            }
            return Task.FromResult(new BulkSocialResult(items.Count, items.Count, 0, items));
        }

        public Task<BulkSocialResult> PublishAllSocialPostsAsync(McpCallerContext caller, IReadOnlyList<Guid>? socialPostIds, string? platform, int limit, CancellationToken ct)
        {
            if (caller.AccessMode != McpKeyAccessMode.Publish)
                throw new McpUpstreamException(403, "Publish mode required.");

            var targets = _socialPosts.Values
                .Where(p => (socialPostIds is { Count: > 0 } ? socialPostIds.Contains(p.SocialPostId) : p.Status == "Ready") &&
                            (string.IsNullOrWhiteSpace(platform) || p.Platform == platform))
                .Take(limit)
                .ToList();

            var items = new List<BulkSocialItemResult>(targets.Count);
            foreach (var post in targets)
            {
                var pub = PublishSocialPostAsync(caller, post.SocialPostId, ct).GetAwaiter().GetResult();
                items.Add(new BulkSocialItemResult(pub.SocialPostId, pub.ArticleId, pub.Status, true));
            }
            return Task.FromResult(new BulkSocialResult(items.Count, items.Count, 0, items));
        }

        private McpDraftSummary ToSummary(StoredArticle a) => new(
            a.Id, a.Article.Title, a.Article.Slug, a.Status, a.Version, a.Article.CategoryId, Category.Name,
            a.Article.DistrictId, a.Article.DistrictId == ChapraDistrict.Id ? ChapraDistrict.Name : District.Name,
            a.Article.FeaturedMediaId, a.Article.Sources.Count, a.CreatedAt, a.UpdatedAt, a.RejectionReason);
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Khabarwa.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private sealed class InMemoryTestMcpOAuthService : IMcpOAuthService
    {
        private readonly IMcpKeyService _mcpKeys;
        private readonly JwtOptions _jwtOptions;
        private readonly string _superAdminEmail;
        private readonly string _superAdminHash;
        private readonly User _superAdminUser;
        private readonly PasswordHasher<User> _passwords = new();
        private readonly McpOAuthService _realPrepareAndVerify;
        private readonly ConcurrentDictionary<string, (string ClientId, string RedirectUri, string CodeChallenge, string Scope, DateTimeOffset ExpiresAt)> _codes = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, DateTimeOffset> _usedRequestNonces = new(StringComparer.Ordinal);

        public InMemoryTestMcpOAuthService(
            IMcpKeyService mcpKeys,
            JwtOptions jwtOptions,
            string superAdminEmail,
            string superAdminPassword)
        {
            _mcpKeys = mcpKeys;
            _jwtOptions = jwtOptions;
            _superAdminEmail = superAdminEmail.Trim().ToUpperInvariant();
            _superAdminUser = new User
            {
                Id = Guid.NewGuid(),
                Email = superAdminEmail,
                NormalizedEmail = _superAdminEmail,
                DisplayName = "SuperAdmin",
                Role = UserRole.SuperAdmin,
                IsActive = true
            };
            _superAdminHash = _passwords.HashPassword(_superAdminUser, superAdminPassword);
            _superAdminUser.PasswordHash = _superAdminHash;

            _realPrepareAndVerify = new McpOAuthService(
                db: null!,
                _passwords,
                mcpKeys,
                jwtOptions,
                new ConfigurationBuilder().Build(),
                new TestHostEnvironment("Testing"),
                TimeProvider.System,
                new McpOAuthStateStore());
        }

        public McpOAuthAuthorizePrepareResult PrepareAuthorize(
            string? clientId,
            string? redirectUri,
            string? responseType,
            string? codeChallenge,
            string? codeChallengeMethod,
            string? state,
            string? scope) =>
            _realPrepareAndVerify.PrepareAuthorize(clientId, redirectUri, responseType, codeChallenge, codeChallengeMethod, state, scope);

        public Task<VerifyMcpCallerResponse> VerifyAccessTokenAsync(string jwtToken, CancellationToken ct) =>
            _realPrepareAndVerify.VerifyAccessTokenAsync(jwtToken, ct);

        public async Task<McpOAuthAuthorizeSubmitResult> AuthorizeWithSuperAdminAsync(
            string? requestToken,
            string? email,
            string? password,
            CancellationToken ct)
        {
            var now = DateTimeOffset.UtcNow;
            if (!TryConsumeRequestToken(requestToken, now, out var payload))
                return new McpOAuthAuthorizeSubmitResult(false, 400, "Authorization request is invalid or expired.", null);

            var retryToken = ReissueRequestToken(payload, now);

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password) ||
                !string.Equals(email.Trim().ToUpperInvariant(), _superAdminEmail, StringComparison.Ordinal) ||
                _passwords.VerifyHashedPassword(_superAdminUser, _superAdminHash, password) == PasswordVerificationResult.Failed)
            {
                return new McpOAuthAuthorizeSubmitResult(false, 401, "Invalid SuperAdmin email or password.", null,
                    retryToken, payload.ClientId, payload.RedirectUri, payload.Scope);
            }

            var effectiveScope = string.Equals(payload.Scope, "mcp:publish", StringComparison.Ordinal)
                ? "mcp:publish"
                : "mcp:draft";

            if (Guid.TryParse(payload.ClientId, out var keyId))
            {
                var verify = await _mcpKeys.VerifyByIdAsync(keyId, ct);
                if (!verify.IsAuthorized)
                    return new McpOAuthAuthorizeSubmitResult(false, verify.StatusCode, verify.ErrorMessage, null, retryToken, payload.ClientId, payload.RedirectUri, payload.Scope);

                if (string.Equals(payload.Scope, "mcp:publish", StringComparison.Ordinal) &&
                    verify.AccessMode != McpKeyAccessMode.Publish)
                {
                    return new McpOAuthAuthorizeSubmitResult(false, 403, "This MCP access key is Draft-only; mcp:publish scope is not permitted.", null, retryToken, payload.ClientId, payload.RedirectUri, payload.Scope);
                }

                effectiveScope = verify.AccessMode == McpKeyAccessMode.Publish ? "mcp:publish" : "mcp:draft";
            }

            var code = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
            _codes[code] = (payload.ClientId, payload.RedirectUri, payload.CodeChallenge, effectiveScope, now.AddSeconds(120));
            var redirectUrl = QueryHelpers.AddQueryString(payload.RedirectUri, "code", code);
            if (!string.IsNullOrEmpty(payload.State))
                redirectUrl = QueryHelpers.AddQueryString(redirectUrl, "state", payload.State);

            return new McpOAuthAuthorizeSubmitResult(true, 302, null, redirectUrl);
        }

        public async Task<McpOAuthTokenResult> ExchangeTokenAsync(
            string? grantType,
            string? code,
            string? redirectUri,
            string? codeVerifier,
            string? refreshToken,
            string? clientId,
            string? clientSecret,
            CancellationToken ct)
        {
            var trimmedSecret = clientSecret?.Trim();
            var trimmedClientId = clientId?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedSecret))
                return new McpOAuthTokenResult(false, 401, Error: "invalid_client", ErrorDescription: "Client secret is required.");

            var verify = await _mcpKeys.VerifyCallerAsync(trimmedSecret, ct);
            if (!verify.IsAuthorized || verify.KeyId is null)
            {
                var status = verify.StatusCode == 403 ? 403 : 401;
                return new McpOAuthTokenResult(false, status, Error: status == 403 ? "access_denied" : "invalid_client", ErrorDescription: verify.ErrorMessage);
            }

            if (Guid.TryParse(trimmedClientId, out var parsedCid) && verify.KeyId.Value != parsedCid)
                return new McpOAuthTokenResult(false, 401, Error: "invalid_client", ErrorDescription: "Client ID mismatch.");

            var now = DateTimeOffset.UtcNow;
            if (string.Equals(grantType?.Trim(), "authorization_code", StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(redirectUri) || string.IsNullOrWhiteSpace(codeVerifier))
                    return new McpOAuthTokenResult(false, 400, Error: "invalid_request", ErrorDescription: "Missing fields.");

                if (!_codes.TryRemove(code.Trim(), out var entry) || entry.ExpiresAt <= now)
                    return new McpOAuthTokenResult(false, 400, Error: "invalid_grant", ErrorDescription: "Invalid or expired code.");

                if (!string.IsNullOrWhiteSpace(trimmedClientId) && !string.Equals(entry.ClientId, trimmedClientId, StringComparison.Ordinal))
                    return new McpOAuthTokenResult(false, 400, Error: "invalid_grant", ErrorDescription: "client_id mismatch.");

                if (!string.Equals(entry.RedirectUri, redirectUri.Trim(), StringComparison.Ordinal))
                    return new McpOAuthTokenResult(false, 400, Error: "invalid_grant", ErrorDescription: "redirect_uri mismatch.");

                var expectedChallenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier.Trim())));
                if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expectedChallenge), Encoding.ASCII.GetBytes(entry.CodeChallenge)))
                    return new McpOAuthTokenResult(false, 400, Error: "invalid_grant", ErrorDescription: "PKCE check failed.");

                return IssueTokens(verify.KeyId.Value, verify.KeyName ?? "", entry.ClientId, entry.Scope, now);
            }

            if (string.Equals(grantType?.Trim(), "refresh_token", StringComparison.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(refreshToken))
                    return new McpOAuthTokenResult(false, 400, Error: "invalid_request", ErrorDescription: "refresh_token is required.");

                var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
                try
                {
                    var principal = handler.ValidateToken(refreshToken.Trim(), new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = _jwtOptions.Issuer,
                        ValidateAudience = true,
                        ValidAudience = "khabarwa-mcp",
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new SymmetricSecurityKey(_jwtOptions.GetSigningKey())
                    }, out _);

                    if (principal.FindFirst("typ")?.Value != "mcp_oauth_refresh")
                        return new McpOAuthTokenResult(false, 400, Error: "invalid_grant", ErrorDescription: "Invalid refresh token.");

                    var keyVerify = await _mcpKeys.VerifyByIdAsync(verify.KeyId.Value, ct);
                    if (!keyVerify.IsAuthorized || keyVerify.KeyId is null)
                    {
                        var status = keyVerify.StatusCode == 403 ? 403 : 401;
                        return new McpOAuthTokenResult(false, status, Error: status == 403 ? "access_denied" : "invalid_grant", ErrorDescription: keyVerify.ErrorMessage);
                    }

                    return IssueTokens(
                        keyVerify.KeyId.Value,
                        keyVerify.KeyName ?? "",
                        trimmedClientId ?? keyVerify.KeyId.Value.ToString("D"),
                        keyVerify.AccessMode == McpKeyAccessMode.Publish ? "mcp:publish" : "mcp:draft",
                        now);
                }
                catch (SecurityTokenException)
                {
                    return new McpOAuthTokenResult(false, 400, Error: "invalid_grant", ErrorDescription: "Invalid refresh token.");
                }
            }

            return new McpOAuthTokenResult(false, 400, Error: "unsupported_grant_type", ErrorDescription: "Unsupported grant_type.");
        }

        private McpOAuthTokenResult IssueTokens(Guid keyId, string keyName, string clientId, string scope, DateTimeOffset now)
        {
            var creds = new SigningCredentials(new SymmetricSecurityKey(_jwtOptions.GetSigningKey()), SecurityAlgorithms.HmacSha256);
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var accessJwt = new JwtSecurityToken(
                issuer: _jwtOptions.Issuer,
                audience: "khabarwa-mcp",
                claims:
                [
                    new Claim(JwtRegisteredClaimNames.Sub, keyId.ToString("D")),
                    new Claim("typ", "mcp_oauth"),
                    new Claim("mcp_key_id", keyId.ToString("D")),
                    new Claim("mcp_key_name", keyName),
                    new Claim("scope", scope)
                ],
                notBefore: now.UtcDateTime,
                expires: now.AddSeconds(3600).UtcDateTime,
                signingCredentials: creds);

            var refreshJwt = new JwtSecurityToken(
                issuer: _jwtOptions.Issuer,
                audience: "khabarwa-mcp",
                claims:
                [
                    new Claim(JwtRegisteredClaimNames.Sub, keyId.ToString("D")),
                    new Claim("typ", "mcp_oauth_refresh"),
                    new Claim("mcp_key_id", keyId.ToString("D")),
                    new Claim("client_id", clientId)
                ],
                notBefore: now.UtcDateTime,
                expires: now.AddDays(30).UtcDateTime,
                signingCredentials: creds);

            return new McpOAuthTokenResult(true, 200, handler.WriteToken(accessJwt), 3600, handler.WriteToken(refreshJwt), scope);
        }

        private sealed record RequestPayload(string ClientId, string RedirectUri, string CodeChallenge, string? State, string Scope, string Nonce, long Exp);

        private bool TryConsumeRequestToken(string? requestToken, DateTimeOffset now, out RequestPayload payload)
        {
            payload = default!;
            if (string.IsNullOrWhiteSpace(requestToken)) return false;
            var parts = requestToken.Trim().Split('.');
            if (parts.Length != 2) return false;
            var payloadBytes = Base64Url.DecodeFromChars(parts[0]);
            var sigBytes = Base64Url.DecodeFromChars(parts[1]);
            var expectedSig = HMACSHA256.HashData(_jwtOptions.GetSigningKey(), payloadBytes);
            if (!CryptographicOperations.FixedTimeEquals(sigBytes, expectedSig)) return false;
            var parsed = JsonSerializer.Deserialize<RequestPayload>(payloadBytes);
            if (parsed is null || parsed.Exp <= now.ToUnixTimeSeconds() || !_usedRequestNonces.TryAdd(parsed.Nonce, now)) return false;
            payload = parsed;
            return true;
        }

        private string ReissueRequestToken(RequestPayload original, DateTimeOffset now)
        {
            var next = original with { Nonce = Guid.NewGuid().ToString("N"), Exp = now.AddMinutes(10).ToUnixTimeSeconds() };
            var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(next);
            var sig = HMACSHA256.HashData(_jwtOptions.GetSigningKey(), payloadBytes);
            return $"{Base64Url.EncodeToString(payloadBytes)}.{Base64Url.EncodeToString(sig)}";
        }
    }
}
