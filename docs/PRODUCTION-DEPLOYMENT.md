# Khabarwa production deployment

## Supported topology
The CI artifact **khabarwa-deployment** contains the framework-dependent .NET 10 API and the published Blazor WASM assets in its wwwroot. Recommended: same HTTPS origin, PostgreSQL external to the app, and an IIS/ASP.NET Core Module or Kestrel reverse-proxy host. The generated web.config is for IIS. Do not upload the repository or development settings as the web root. Runtime and hosting bundle must support .NET 10. Keep access credentials outside the package.

## Required server-only settings
- ASPNETCORE_ENVIRONMENT=Production
- ConnectionStrings__DefaultConnection: production PostgreSQL connection (TLS and provider-specific CA validation).
- Jwt__SigningKey: base64 of at least 32 cryptographically random bytes; stable across restarts and replicas. Never commit it. Rotation invalidates existing sessions.
- AllowedHosts: actual hostname(s), not wildcard, as supplied by the hosting configuration.
- Seo__HostWasm=true
- Seo__PublicOrigin: actual canonical HTTPS origin without path, query or fragment.
- Seo__PublisherName: actual publisher name.
- Cors__AllowedOrigins: leave empty for same-origin hosting. Separate UI requires exact HTTPS origin without trailing slash and its matching public ApiBaseUrl.
- Security__TrustedProxies__0: actual immediate reverse-proxy IP only when explicit forwarded header processing is necessary. The proxy must overwrite incoming forwarded headers. One hop is accepted; configure multi-hop topology separately. Never trust arbitrary proxies or client-supplied X-Forwarded-* headers. IIS integration may already supply forwarded headers; avoid double configuration.
- Optional provider settings are documented in README (SMTP, Social, Advertising, Grievances). Keep disabled until configured and verified. Credentials must never be in WASM appsettings.

## Deploy in staging first
1. Download the successful CI deployment artifact and unpack to a separate staging directory. Keep the existing deployment intact.
2. Configure secrets and environment on the server. Back up the target database before schema changes.
3. With the intended environment and connection settings run: dotnet Khabarwa.Api.dll --migrate
4. For a new database only, set BootstrapAdmin__Email, BootstrapAdmin__DisplayName, BootstrapAdmin__Password and run: dotnet Khabarwa.Api.dll --bootstrap-admin. Remove bootstrap password from runtime environment after provisioning. Do not use demo credentials.
5. Start the app or configure the IIS site to the unpacked directory. Terminate TLS at the trusted hosting layer and reject/redirect plain HTTP at that boundary. HSTS is emitted for production HTTPS requests.
6. Check HTTPS /health/live (200) and /health/ready (200). Readiness now checks DB connectivity and pending known migrations; verify migration success and restored data independently.
7. Test homepage, article, category, district, login, role restrictions, news submission and approval, sitemap.xml, robots.txt, media delivery, password recovery, and grievance settings. Verify API unknown routes return 404.
8. Inspect security headers on the initial HTML and unauthorized/private API responses. Ensure private routes are never cached by CDN. Only enable CDN caching for deliberately public assets.
9. Promote the tested package. Save a rollback copy and a database backup; rollback of the app does not automatically roll back schema changes.

## Security boundary
Production refuses to start with missing DB configuration or invalid JWT config. Baseline CSP restricts base, object, framing and form actions; it is not a full script-src policy. Tightening script/connect/frame directives requires a real staging WASM and consent-provider audit. No blanket unsafe-eval policy is added. Private routes receive no-store and no-referrer. Edge TLS, trusted proxy/host configuration, secrets rotation, restricted DB permissions, backup/restore, operational logging and live security testing remain deployment responsibilities. Rate limiting is process-local; shared/distributed quotas require separate infrastructure.

## Release acceptance
No live server or domain is provisioned by CI. Do not enable real AI news submissions, social delivery, ads or grievances until the applicable production checks, editorial/legal review, and credentials are completed.

## CI package smoke verification
The release job starts the published DLL from its final directory in Production mode against an isolated fresh PostgreSQL database, migrates and provisions a temporary SuperAdmin, verifies HTTP endpoints, then runs a real Chromium login/reload/profile scenario without API mocks. Only successful jobs upload the deployment artifact. Development settings are removed from the combined package. CI uses loopback HTTP and a synthetic canonical HTTPS origin; real IIS/TLS, DNS and third-party providers are not exercised.

## MonsterASP manual Git deploy
Choose Build .NET app, branch `feature/editorial-compliance`, project `src/Khabarwa.Api/Khabarwa.Api.csproj`. The API publish target invokes standalone WASM publish and includes its wwwroot in the API output automatically; CI exercises this same path without a separate manual copy. Node/npm and a compatible .NET 10 SDK must be available to the hosting build process. If the provider blocks the nested build or npm, use the successful CI deployment artifact instead. Keep server-only production configuration protected; configure Seo__HostWasm=true and Seo__PublicOrigin=https://khabarwa.tryasp.net for this staging hostname. Migrations and bootstrap remain explicit maintenance commands. No automatic deployment is configured.

MonsterASP build compatibility: the combined target invokes the exact SDK's MSBuild.dll through its absolute dotnet host with `-restore -t:Publish`. NuGet reevaluates the project after restoring generated WASM imports. The target does not depend on a PATH-resolved SDK. Windows CI checks API-only publish from a fresh checkout. The hosting build still requires npm and WASM SDK support; if those are unavailable, use the validated `khabarwa-deployment` artifact with manual upload. The cryptography dependency is pinned to 10.0.16 for GHSA-jhxf-6qff-p2jg; ensure the host's installed .NET runtime is patched separately.

The earlier in-process Restore/Publish approach reproduced MSB4057 (ResolveWasmOutputs) on a clean Windows checkout. The new Windows regression test invokes the outer SDK by absolute path, removes its directory from PATH, then checks all required published files. CI verification is required before using this revision on the hosting provider.

## Persistent hosting settings
Prefer server-managed environment variables if the hosting plan exposes them. Alternatively, create `appsettings.Production.json` on the server beside `Khabarwa.Api.dll`, never under the nested public `wwwroot/`. In MonsterASP Git deploy Protected files, save `appsettings.Production.json` (relative to the deployment root); also protect `appsettings.json` if it contains existing server settings until these have been migrated. Keep a secure backup outside the deployment directory. Git ignores production/local configuration files and the project excludes them from publish output, but Git ignore and MSBuild do not prevent a host from deleting destination files during a clean/sync deployment. The hosting protection setting must be enabled and verified after each publish, or use provider-managed environment variables independent of deployment. Do not store secrets in WASM appsettings, source control or CI artifacts. Windows CI creates non-secret production settings sentinels and checks they do not appear in the published output. No schema change.
