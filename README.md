# Khabarwa · खबरवा

अपनी मिट्टी, अपनी खबर।

Khabarwa is a Hindi news platform with an editorial CMS, human approval workflow, public website, external news ingestion, media, social distribution, advertising, analytics and compliance tooling. See [current release audit](docs/RELEASE-AUDIT.md) for implemented functionality and outstanding deployment gates. The project has not been verified on a live production host.

## Architecture

- `Khabarwa.UI`: standalone Blazor WebAssembly, a centralized HTTP client and locally compiled Tailwind CSS.
- `Khabarwa.Api`: ASP.NET Core controllers, Problem Details and development OpenAPI.
- `Khabarwa.Application`: service contracts and transport DTOs.
- `Khabarwa.Domain`: dependency-free home for domain entities and rules.
- `Khabarwa.Infrastructure`: service implementations, PostgreSQL/EF Core and DI.
- `Khabarwa.Tests`: xUnit integration tests; CI provisions an isolated PostgreSQL instance.

Request path: **Controller → Application interface → Infrastructure service → EF Core → PostgreSQL**, following the [WASM reference](https://github.com/Rishabhks45/WEB_WSAM-PROJECT-SETUP). No CQRS, MediatR or generic repository layer. API and UI can publish independently; CI also produces a combined same-origin deployment artifact.

## Run locally

Prerequisites: .NET 10 SDK 10.0.405 or later in the .NET 10 line and Node.js 22+. PostgreSQL is needed for readiness, not liveness. Set the connection string locally with user secrets (never in WASM or source control):

```sh
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<your local PostgreSQL connection string>" --project src/Khabarwa.Api
dotnet run --project src/Khabarwa.Api --launch-profile http
# In a second terminal:
dotnet run --project src/Khabarwa.UI --launch-profile http
```

Open `http://localhost:5101`. The existing HTTPS profiles remain at 7100 (API) and 7101 (UI); trust the .NET development certificate to use them. The API is on `http://localhost:5100`; use `/health/live`, `/health/ready`, or `/openapi/v1.json` in Development. Readiness is HTTP 503 when the database is missing, unavailable or has pending known migrations. The API never migrates or seeds a database implicitly on normal startup.

For deployment, inject `ConnectionStrings__DefaultConnection` server-side. The UI defaults to same-origin requests; serve it behind a same-origin proxy or set `ApiBaseUrl` in its public settings to your API's HTTPS URL and configure the matching `Cors__AllowedOrigins__0` on the API. Use TLS at the deployment boundary.

## Build and test

```sh
dotnet build Khabarwa.slnx -c Release
dotnet test Khabarwa.slnx -c Release --filter "Category!=PostgreSql"
dotnet publish src/Khabarwa.UI -c Release -o artifacts/ui
```

Set `KHABARWA_TEST_POSTGRES` to a disposable PostgreSQL instance and run without the filter for full coverage. CI runs all tests, checks the API and generated Tailwind in Chromium, and verifies the published WASM stylesheet. To run Chromium tests locally after the Release build, run `npm ci`, `npx playwright install chromium` and `npm test` from `tests/browser`. Stop any local app instances on ports 5100 and 5101 first.

## Historical implementation notes

The following sections record successive development increments. Earlier statements about pending features describe their status at that increment, not current release status. Consult the current release audit above for the authoritative checklist.

### Authentication API (initial implementation)

Configure a base64-encoded random signing key of at least 32 bytes via `Jwt__SigningKey` or development user secrets. Do not commit keys. Login, refresh and logout are under `/api/v1/auth`. Auth is unavailable without the signing key and configured database. Explicit database migration and initial administrator provisioning commands are available. UI login and end-to-end verification are still required before deployment.

### Provision authentication database
Set the database connection and JWT signing key as described above. Set BootstrapAdmin__Email, BootstrapAdmin__DisplayName and BootstrapAdmin__Password using environment variables or a local secret store (minimum 14 characters for the password).
```sh
dotnet run --project src/Khabarwa.Api --no-launch-profile -- --migrate
dotnet run --project src/Khabarwa.Api --no-launch-profile -- --bootstrap-admin
```
Remove bootstrap credentials from the environment after use. The command refuses to create another SuperAdmin when one already exists, and never changes an existing account. Run maintenance commands from a single deployment process. No automatic database changes occur on API startup.

### Editorial UI
Open /login to sign in. SuperAdmin and BackOfficeUser have separate protected dashboard routes. Access tokens are kept in memory, refresh tokens in per-tab sessionStorage. The session restores on reload and refreshes before expiration on editorial pages and authenticated calls. Browser route guards are convenience only; server endpoints must enforce role authorization. Session storage is accessible to same-origin JavaScript, so CSP and XSS hardening are required before production. The browser smoke test mocks auth HTTP responses; database integration tests cover the actual backend separately. Dashboard shells do not yet implement CMS features.

### Staff management
SuperAdmin can list, create, edit, deactivate and reset passwords for BackOfficeUser accounts at /admin/users. SuperAdmin accounts cannot be modified through these staff endpoints. Both roles can change their own password at /account/password. Password changes revoke stored refresh tokens and invalidate old credential-stamped access tokens; protected endpoints recheck account status. No email delivery or self-service forgotten-password flow is implemented yet.

### Password recovery
Configure SMTP STARTTLS via server-only Email__SmtpHost, Email__SmtpPort (default 587), Email__FromAddress, Email__SmtpUsername, Email__SmtpPassword and Email__PublicUiUrl (trusted HTTPS UI base URL). Forgot-password returns a generic accepted response; reset links expire in 20 minutes, are signed against the current password hash, and become invalid after any password change. Redemption atomically changes the hash and revokes refresh tokens. No new database table is necessary. SMTP delivery is synchronous in this initial implementation; production still needs timing-side-channel mitigation, durable email delivery, stricter recovery rate limits and a real provider smoke test. Do not log reset links or credentials.

### Region and category masters
Run the existing --migrate command to add States, Divisions, Districts, Subdivisions, Blocks, Localities and NewsCategories. The migration seeds Bihar with 9 divisions and 38 districts, sourced from https://bvm.bihar.gov.in/district/, plus 14 editorial categories. Lower levels are schema-ready but not seeded. Public reads: /api/v1/masters/regions/{level}?parentId=... and /api/v1/masters/categories. SuperAdmin CRUD (create/update and deactivate, no hard deletes) under /api/v1/admin/masters. Region levels: State, Division, District, Subdivision, Block, Locality. Slugs are unique within parent scopes; seeded names are English/Hindi. Existing region parent changes are rejected to protect links. Public lists omit inactive records and their descendants. Admin UI follows in the next increment.

### Master data admin UI
SuperAdmin routes `/admin/regions` and `/admin/categories` provide search, status filtering, create/edit and activation controls. Region navigation uses dependent parent selectors for all six levels. Records are deactivated rather than deleted. Lower-level Bihar seed records are not included in this increment.

### Editorial shell and dashboard
The responsive sidebar has desktop collapse and mobile overlay navigation, role-specific links, a read-only profile page and shared SVG icons, metric cards, toast host, and a reusable native dialog component. The dashboard retrieves active coverage and category counts from PostgreSQL; staff counts are only returned to SuperAdmin. News KPIs are not shown until the CMS exists. The profile is read-only for now; drawer and further CRUD component consolidation remain pending.

### Editorial UI increment
The reusable native dialog supports a 500px responsive right drawer, used by region and category forms. Staff can edit their own display name; email and role remain read-only. The profile API reads current database values instead of stale JWT display-name claims.

### News CMS foundation
Manual articles can be created as drafts and edited by their author or SuperAdmin. The API supports paging, filtering, detail, source URLs and versioned revisions. Content is stored as plain text; safe rich-text formatting, media, tags, multi-region assignment and approval/publishing are later increments. One category and optional district per article are supported initially. Slugs and normalized title/category/district fingerprints are unique. Only drafts and rejected articles are editable through this endpoint. No public article endpoint or publication operation is exposed yet.

### Editorial news UI
Both editorial roles can use `/editorial/news`, `/editorial/news/create`, `/editorial/news/{id}` and `/editorial/news/{id}/revisions`. The editor supports Hindi plain text, category/district selectors, event timestamp in IST, source references, SEO preview and social caption. Revisions are read-only snapshots. The UI does not publish; the approval workflow is a separate increment. Rich text, tags, multi-region assignments and media remain pending.

### Article classification and formatting
Articles now support up to 20 Hindi/English free-form tags stored in a PostgreSQL text array, and up to 20 additional districts through a foreign-key join table alongside the primary district. Revision snapshots include both. The editor offers safe plain-text formatting markers for headings, bold paragraphs and bullets with an encoded Razor preview (no raw HTML). Central tag CRUD, full WYSIWYG editing, additional subdivision/block mapping and public rendering are not yet implemented.

### Private editorial media
JPEG/PNG/WebP uploads (5 MiB maximum, 4096px per side, 12MP maximum) are decoded as single-frame raster images and re-encoded to WebP using SkiaSharp. Alt text and rights note are mandatory; credit is optional. The initial implementation stores bytes in PostgreSQL bytea, avoids file-system paths, and restricts reads to the owner or SuperAdmin. `FeaturedMediaId` is an optional protected article foreign key included in revision snapshots. No public media access, deletion, thumbnail variants, EXIF orientation normalization, or object-storage migration is included yet. Production needs quotas and retention policy.

### News approval workflow
Only SuperAdmin can review, approve, reject, publish and archive. Authors can submit their own draft/rejected articles; SuperAdmin may also submit any draft. Publication requires Approved status, at least one source and active category/district mappings. Reject/archive require a note. Every successful transition increments the article concurrency version and atomically writes NewsApprovalHistory; content revisions remain separate. SuperAdmin duplicate suggestions compare shared normalized source URLs and headline token overlap (bounded recent same-category candidates); suggestions are advisory and not proof of duplication. Public article/media routes and workflow UI remain pending. No social post or news scheduler is triggered by publication.

### Approval management UI
SuperAdmin `/admin/news-approval` provides paged stage queues. Both editorial roles access saved-article review at `/editorial/news/{id}/workflow`. Actions are separate from unsaved editor changes, use the saved concurrency version, and require confirmation; rejection and archive require a reason. Source references, duplicate suggestions (admin only), and transition history are shown. Publication changes database status only until the public website is implemented.

### External news integration
SuperAdmin can create/list/revoke credentials at `/api/v1/admin/integration/keys`; keys are bound to active BackOfficeUser accounts, expire in 1–365 days, and only their SHA-256 digest is stored. The full secret is returned once. Send `X-API-Key` and, for POST `/api/v1/integration/news/ingest`, `Idempotency-Key` (1–128 ASCII letters/digits/dot/underscore/colon/hyphen). The JSON body is `{ "article": { ...SaveArticleRequest fields... } }` with version 0, at least one source, and no featuredMediaId. AI ingestion atomically inserts a PendingApproval article, revision, approval history and receipt; replay of the same parsed payload returns the original article's current status, changed payload conflicts. Status/recent are scoped to the issuing key. `regions` returns active districts, `categories` returns active categories, and `news/check-duplicate` returns boolean indicators. API keys cannot authorize JWT editorial routes. No automatic publisher, scheduler or actual ChatGPT plugin is installed. Initial rate limit is 60 requests/minute per IP; production needs HTTPS, proxy-aware rate limiting and key rotation strategy. Admin key UI and failed-attempt logs remain pending.

### Integration admin and audit
`/admin/integration` shows API-key management, ingestion counters and paged HTTP outcome logs. Authorized ingestion requests reaching the MVC resource filter are logged without request body, secret or headers. Logging uses an independent scope and is best effort; rejected authentication, upstream/rate-limit errors and process crashes are not recorded here. Success receipts remain transactional. Key secrets are displayed once and not persisted by the UI. The portable OpenAPI contract is in `docs/integration.openapi.json`; replace its example server URL with the deployed HTTPS API origin and configure X-API-Key separately. No scheduler or plugin has been connected yet.

### Public website foundation
Anonymous `/api/v1/homepage`, `news/latest`, `news/breaking`, `news/category/{slug}`, `news/district/{slug}`, `news/search?q=...`, `news/{slug}` and `media/{id}/content` expose only currently published articles with active classifications. Public image bytes require a reference from an eligible published article. Responses are non-cacheable initially to honor archival promptly. Search uses bounded literal substring matching and exact tags, not a full-text index. District slugs currently identify matching active districts across divisions. Reserved public news route names must not be used as article slugs. News trending, SSR/SEO, advertising and production deployment are separate phases.

### Public sharing and advertisement layout
Published article pages offer WhatsApp, Facebook and copy-link sharing. Optional placeholder ad slots are disabled by default and can be enabled through UI configuration `Advertising:Slots:home-top`, `home-between-sections`, `article-before-body`, and `article-after-body`. No external advertisement script or live advertising integration is enabled. Trending analytics remains pending.

### Trending news
Article pages submit best-effort view events after rendering. PostgreSQL atomically increments anonymous IST-day aggregate counters. Trending ranks positive views across the last seven IST calendar days, only currently visible published articles. A per-IP 30/minute limiter and per-component suppression reduce accidental duplicate events; this is not unique readership or bot-proof analytics. No fake trending data is seeded.

State feeds use published articles mapped to active primary or secondary districts in the selected state. Articles without district mapping are not assigned to a state implicitly. About and editorial-process pages are informational; publisher contact details, grievance mechanism, legal terms and privacy disclosures must be finalized before launch.

### Media improvements
Public news cards use authorization-checked, on-demand WebP thumbnails (longest edge at most 480 px, quality 76 for resized images). Full articles retain original stored WebP images. Editorial users can crop a new copy with pixel coordinates and an overlay preview; credit, alt text and rights metadata are inherited. The unused-media filter and explicit deletion exclude media referenced by current articles or historical revision JSON; foreign keys also protect concurrent attachment. Thumbnails are not persisted or cached; production CDN, quotas and EXIF orientation processing remain pending. No existing media is automatically deleted.

### Local article coverage
Articles optionally map one primary subdivision and block within the primary district, with restrictive foreign keys and hierarchical validation at save/submit/approve/publish. Inactive local mappings suppress public visibility. `/local-news` provides a cascading public selector; `/subdivision/{id}` and `/block/{id}` use stable GUIDs to avoid ambiguous slugs. Existing district mapping remains compatible. Subdivision/block masters must be entered or imported by SuperAdmin; no unverified regional master records have been seeded. Integration accepts optional IDs but region discovery for these levels remains to be expanded.

### Social publishing foundation
SuperAdmin provisions Facebook Page or Instagram professional-account IDs and pre-obtained Meta credentials manually. Configure `Social__EncryptionKey` (base64 32 random bytes, persist securely across restarts), `Social__GraphVersion`, `Social__PublicUiOrigin` and `Social__PublicApiOrigin` (HTTPS origins). Tokens use AES-GCM with per-account associated data; secret never returned. `/api/v1/admin/social/accounts`, `/posts`, and `/posts/{id}/deliver` support manual preparation and delivery of published news only. Facebook publishes link posts; Instagram uses the Facebook Login Graph API path, an image container then a separate deliver invocation after readiness. Uncertain network outcomes become Unknown (or Sending on crash) and are not automatically retried; reconcile manually before further posting. Unique article/account pair prevents duplicate queue creation. OAuth, live credential verification, reconciliation UI, retry policy and live platform permission tests remain pending. No website news scheduler or auto-publish is introduced.

### Social administration UI
SuperAdmin-only `/admin/social/accounts` supports manual account configuration, credential replacement, and disabling. `/admin/social/posts` supports paged history, published-article selection, caption preparation, stored-post preview, and explicit confirmation before each delivery. Instagram has separate container and publish steps. A link from a published article workflow preselects its article. Unknown/Sending/Failed outcomes are not retried from this UI. No secrets are persisted in browser storage; actual Meta account authorization and live deployment remain required.

### SEO hosting (opt-in)
For production, publish the WASM project and copy its published wwwroot contents into the API publish directory's wwwroot. Set `Seo__HostWasm=true`, `Seo__PublicOrigin=https://your-real-domain/`, and optionally `Seo__PublisherName`. Use same-origin API configuration in the deployed WASM app. The API serves initial HTML with article body, title, canonical, OG metadata and JSON-LD to all user agents at `/news/{slug}`, then the same WASM app starts. Missing/archived articles return 404. Home and latest have server-readable initial HTML. The fallback static shell is deliberately noindex until additional feed routes get server HTML. `/sitemap.xml` indexes article chunks (1000/article chunk), `/news-sitemap.xml` lists up to 1000 published items from the last 48 hours, and `/robots.txt` advertises both. Configure the true public domain; no assumed domain or Search Console verification is shipped. Google News inclusion is not guaranteed. If more than 1000 articles are published in 48 hours, split news sitemaps in a follow-up. Public UI should be hosted by this API or an equivalent same-origin proxy in production; standalone dev hosting remains unchanged.

### Extended public SEO
Server-rendered feeds cover latest, breaking, trending, category, district, state, subdivision and block. Names come from active masters; unknown or inactive masters and out-of-range pages return 404. Search and empty feeds use noindex. Feed pagination is URL-based (`?page=N`) in both the initial HTML and WASM client, with self-canonical links. Homepage links to active categories/states/districts; informational pages have crawlable HTML. Sitemaps include published articles and stable information pages rather than enumerating empty regional feeds. Article social images include JPEG dimensions and Twitter image metadata. Same-origin production deployment and actual crawler/share debugger verification are still required. Client-side navigation can retain initial-document meta tags until full reload; search-engine requests to canonical URLs receive the correct server-rendered metadata.

### Advertisement management backend
Four known placements are managed through `/api/v1/admin/advertisements/placements` (GET, PUT by key) and `/settings` (GET). All default to disabled; version 0 represents an unsaved placement. Each stores one House (plain text plus HTTPS destination) or AdSense (numeric ad unit ID) configuration with optional UTC start/end times and optimistic concurrency. `/api/v1/advertisements/active` exposes only currently active placements. No arbitrary scripts or HTML are accepted. Set `Advertising__PublisherId` to the actual `pub-` ID and `Advertising__AdSenseEnabled=true` only after site approval and consent setup; root `/ads.txt` is generated from the validated ID when SEO hosting is enabled. AdSense configuration alone does not show ads: public components and management UI are next. No ad impression, click, revenue simulation or Google request is made. The current static placeholder remains until frontend integration.

### Advertisement frontend
SuperAdmin `/admin/advertisements` edits the four placements, with IST campaign times, sponsor preview, concurrency-safe saving, and read-only server AdSense configuration. Public slots query the active API and render text-only sponsor links with rel=sponsored; no placeholder or request is rendered for inactive slots. The optional AdSense JS adapter validates IDs, loads Google's responsive script once, and pushes one ad per mounted slot only when a real deployment-specific `window.khabarwaAdvertisingConsent.canLoadAds()` returns true. It defaults to no Google requests. A certified CMP integration, consent signal/revocation handling, actual publisher approval, HTTPS configuration and live verification remain prerequisites; the adapter is not a CMP or proof of compliance. No ads appear in admin previews. No automatic refresh or simulated clicks/impressions. Campaign changes are picked up on subsequent page mounts, not pushed to an already-open tab.

### Analytics and reporting
SuperAdmin `/admin/analytics` uses GET `/api/v1/admin/analytics?days=7|30|90`. IST calendar periods include the current partial day, zero-filled daily views, all recorded historical article views (including archived articles), current category and primary district attribution (unassigned separately; secondary districts not double counted), top 20 viewed articles, distinct article publication history, AI ingestion receipts, authenticated ingestion outcomes and confirmed social publication timestamps. PostgreSQL repeatable-read provides a consistent report snapshot. No visitor identifiers, estimated unique readers, fabricated earnings, or conversion attribution are added. AdSense revenue is null until a real provider reporting connection exists; sponsor billing, traffic referrals, bot filtering and financial reconciliation are not implemented.

### Site settings and editorial policy foundation
SuperAdmin can manage public branding, publisher identity, business contact and grievance contact details, office address, and validated Facebook/Instagram links. No personal contact information or legal text is prefilled. Four policy types support draft/unpublished and explicit publication, with optimistic concurrency and plain-text body rendering. No policy is published by default. Actual publisher details and reviewed legal text must be supplied before launch; this feature does not establish regulatory compliance. Correction requests and grievance case tracking are a separate next step.

### Editorial grievances and correction notices
Anonymous submission is disabled unless `Grievances__Enabled=true`, a grievance email is configured and both privacy/grievance policies are published. Submit via POST `/api/v1/grievances` and track via POST `/api/v1/grievances/track` with the receipt secret in the body, never the URL. Only the SHA-256 reference hash is stored; public tracking returns status and timestamps, not complaint text or email. SuperAdmin uses `/api/v1/admin/grievances` with Submitted -> InReview -> Resolved/Rejected, version checks and actor-stamped history. Correction notices are append-only, version-checked, and linked to visible published articles; they do not silently edit the original article body. The public article contract includes notices. No email verification, email delivery, automated legal deadlines or retention automation is included. Configure protected database access, log redaction, abuse controls and a reviewed data retention policy before enabling submissions. UI and server-rendered correction display follow in the next increment.

### English article translation
SuperAdmin may save a reviewed English headline, summary and body for a published article. The public article response exposes English only when the saved translation matches the current article version. Subsequent article changes, including correction notices, invalidate the translation until reviewed again. Hindi remains the default and canonical content; the language switch is client-side and does not create separate indexed English URLs. No external translation API, automatic translation, whole-site UI localization or per-language SEO is included. Run the new migration before startup.

### Shared selection controls
`CustomSelect<TValue>` provides searchable typed options, selected states, placeholder/clear options, Escape dismissal and field change notifications for EditForm. `CustomCalendar` provides date selection, month/year navigation, optional IST hour/minute entry and explicit Apply/Clear. Existing district/category/local geography filters, social/account selectors, analytics filters and campaign/editorial dates use these controls. Panels expand inline to avoid clipping inside drawers. Native browser select/date pickers are replaced at these call sites; standard text/number inputs and native checkboxes remain. Keyboard Tab navigation and Escape are supported; advanced listbox arrow-key navigation, outside-click dismissal and screen-reader/device verification remain follow-ups.

### Public UI polish
Selectors and calendars now use browser top-layer popovers with viewport-aware positioning, outside-click/focus dismissal, Escape, and selector arrow/Enter keyboard navigation. District control has distinct loading, unavailable and failed states with retry; search supports English/Hindi names and the district route reflects the selection. News cards and matching homepage skeletons share visual hierarchy. Modern browsers with native Popover API are required. Production district data still depends on correct API origin, CORS and migrated database; missing data is not replaced with a fabricated district list.

### Public UI redesign increment 2
Mobile bottom navigation, compact logo/search and district bar, active category links, structured footer, section header and compact headline components, ranked trending cards and a non-fabricated empty homepage. Browser coverage checks the 390px mobile viewport and bottom navigation. Existing API contracts and database remain unchanged.

### Article reader redesign
Responsive typography, three font sizes, client-side reading progress, estimated reading time, compact sharing, published/updated timestamps, breadcrumb links, related compact stories, matched skeleton and correction notices in both WASM and initial SEO HTML. Translation remains opt-in, correction notices display in their original language. Progress is local to the article viewport and no new analytics events are sent. No database changes.

### Elvorysa-inspired admin design
Reference: Elvorysa WebServer AdminLayout and portal CSS at commit 4e51b7f. Khabarwa retains its own branding, authorization and route structure. Light 240/72px sidebar, collapsible navigation groups, 62px toolbar, independently scrolling workspace and menu, compact metrics and API-backed dashboard chart/top articles. No backend or database changes. No Elvorysa dependencies copied.

### Admin UI refinement and startup shell
Shared compact table, pager, semantic status pill and per-cell skeleton components now cover articles, approval queue, staff, categories and regions. Staff edit/reset moves to the existing modal drawer. Category filters use CustomSelect. The initial WASM shell has a branded loading indicator driven by Blazor progress CSS, a delayed retry option and startup failure feedback. SEO template markers are preserved; production server-rendered article content is not replaced by a loader. No schema changes. Other admin modules still require individual refinement.

### Authentication and profile UI
Dedicated responsive AuthLayout for login, forgot and reset password; shared password fields with visibility controls and existing EditForm validation, inline busy states, accessible labels and error feedback. Profile identity and security panels use actual account data, with a read-only email and display-name editing; no profile-image upload or remember-me persistence added. Existing API contracts, roles, session behavior and minimum password policy are retained. Live SMTP delivery is not verified by this UI change.

### Editorial composer redesign
Live headline, summary, slug, SEO and caption counters; safe selection-aware line formatting, original article preview, explicit source counts, and featured-image picker in a modal drawer with server paging. Existing article save, classification, permissions and approval contracts remain unchanged. The editor deliberately uses the existing safe text markers, not arbitrary HTML or a full WYSIWYG document format. Upload still opens the media library in a separate tab; list thumbnails are not fetched automatically. No schema changes.

### Media library refinement
Authenticated WebP thumbnails use the existing private thumbnail endpoint with a shared four-request concurrency cap. Grid cards, upload drawer and bounded local file preview, metadata view, centered crop ratio presets and precise pixel inputs, shared pagination, and existing reference protection are supported. Crop still saves a separate copy. Ratio presets are not a drag-to-resize cropper. No schema changes or public access to private images. Browser coverage checks protected thumbnails, crop preset and disabled deletion. Profile name now updates on input to avoid a disabled save button swallowing the first click.

### Distribution and advertisement UI refinement
Social account overview counts are local configuration counts, not Meta connectivity checks. Account search and filters operate on the returned full account list. Social post metrics explicitly distinguish all prepared posts from current-page delivery counts. Shared platform badges, status pills, table paging, confirmation and campaign preview styles preserve existing delivery guards, token handling, IST schedules and consent gate. No provider calls, new analytics data, database changes or live AdSense preview are introduced.

### Settings, integrations and feedback UI
Grouped public settings, live brand preview, unsaved profile indicator, versioned policy table and editor; saving a policy no longer reloads and discards unsaved profile fields. Integration key search, status pills, shared table pagination and key creation drawer retain one-time secret behavior. Shared ConfirmDialog handles key revocation, image deletion and account disabling with explicit Cancel/Confirm. Success toasts expire after eight seconds; errors remain dismissible; timers are cancelled on disposal. Existing API contracts, authorization and migrations are unchanged. No new legal or provider integrations are enabled.

### Global themes
Public, authentication and editorial layouts expose Light, Dark and System preferences. Light remains the default; the preference is saved to localStorage (browser/device-specific), and System follows the OS color scheme. A small head script applies the palette before the WASM boot screen. Dark tokens and compatibility overrides cover the shared surfaces, controls, dialogs, tables and reading/editor styles. The selector uses the native compact HTML select for reliable keyboard and mobile accessibility. No account-level sync, migration or external theme dependency. Full page-by-page contrast and screenshot audit remains separate.

### UI audit increment
Refined feed skeletons, error/empty states, cancel-on-navigation requests, local-region retry and bilingual search, workflow status and reading preview, revisions and translation fields, analytics tables, and mobile/contrast CSS. Added public feed/local-news viewport tests at 360, 768 and 1440 pixels in both palettes. CI retains screenshots, failure screenshots and traces in browser-ui-evidence. These tests use mocked API responses, not live production content. Full page-by-page visual and accessibility verification still requires reviewing the generated evidence and testing remaining admin routes.

### Admin audit expansion
Added read-only fixture-based Chromium coverage of 14 admin and account routes at 360, 768 and 1440 px in both themes, including root and workspace overflow assertions, rendered-data checks and category drawer bounds. Short-viewport modal bodies can scroll independently of their header/footer. Region filters and master/staff fields use shared controls. Screenshot artifacts are retained by CI. This is automated fixture-based coverage, not a manual visual sign-off or live provider/production test. The full accessibility standard is not certified.

### Grievance and correction UI
Public `/grievances` submits complaints only when the existing availability endpoint permits it; secret reference tracking remains available independently. Reference is not stored or put in the URL. SuperAdmin `/admin/grievances` exposes paged status filters and private review history, with valid transitions and version-conflict handling. Published article workflow provides an explicitly confirmed append-only public correction notice. No additional migration or automatic publication/notification of complaints. The existing `Grievances:Enabled`, published privacy and grievance policies and configured grievance email prerequisites still apply. Public complaint UI has a mocked browser regression; live deployment and legal review remain pending.

### External automation readiness
The integration contract now supports active State/Division/District/Subdivision/Block discovery with explicit parent IDs, preserving the existing district endpoint. The OpenAPI schema and PostgreSQL integration test cover child discovery and inactive ancestor exclusion. See [AI news automation operating contract](docs/AI-NEWS-AUTOMATION.md) for proposed hourly workflow, source verification, deduplication, safe credential handling and retry/reporting rules. No scheduler is active and no news was submitted to a live system. Deployment, real HTTPS API URL and secure runner credentials are prerequisites. No new migration.

### Production readiness
See [production deployment guide](docs/PRODUCTION-DEPLOYMENT.md). CI now publishes a combined API/WASM deployment artifact; production checks require a database connection and valid JWT configuration, validate HTTPS CORS origins, add baseline security and private-response headers, and support explicitly configured trusted proxy IPs. TLS termination, strict script CSP, provider credentials and production deployment verification remain separate. No new database migration.

### Performance increment
Added migration `20261211001600_PublicFeedIndexes` with mixed-direction composite indexes for publication-date sorting and category feeds. Empty/out-of-range pages avoid fetching cards, and the homepage trending section skips an unused total-count query. A dedicated 32 MiB, ten-minute, per-process media derivative cache avoids repeated decoding on cache hits; every public hit still checks current database visibility. The cache only accepts derivatives up to 1 MiB including entry overhead. Selected public GET responses use HTTPS Brotli/Gzip compression, excluding private endpoints; news images use asynchronous decoding and lead-image fetch priority. No article/visibility data is cached. Apply the migration explicitly after backup, preferably in a maintenance window because ordinary index creation can block writes. Measure actual query plans, cold/warm response latency and WASM transfer sizes on staging; no measured speedup is claimed.

### Operations readiness
See [operations guide](docs/OPERATIONS.md). Request telemetry adds server-generated request IDs, structured route-template logging and .NET counter/histogram instruments without raw URL or request bodies. Readiness checks known migrations as well as database connectivity with a bounded deadline. PostgreSQL custom-format backup and new-database-only restore scripts verify archive/checksum; CI exercises a disposable restore and refusal to overwrite. No real backup schedule or monitoring collector is configured. No new migration.

### Release package smoke gate
CI now tests the combined published API/WASM package in Production mode against a newly migrated disposable PostgreSQL database. It checks actual HTTP endpoints and Chromium sign-in, session restoration and profile; no API mocks in this release smoke test. Development appsettings files are excluded from the deployment package. See [deployment guide](docs/PRODUCTION-DEPLOYMENT.md). No new migration.
