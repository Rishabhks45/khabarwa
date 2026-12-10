# Release readiness audit

Baseline reviewed: 26c23efbc88666e9704f6c31487e821a3f415bf4, feature/editorial-compliance. Repository inventory: 20 controller files, 33 Razor page files, 21 C# test files. The baseline performance CI passed. Operations CI built and passed 36 .NET tests but stopped at unavailable postgresql-client-17 package; the subsequent browser and deployment steps did not run. This increment replaces that dependency with client tools from the existing PostgreSQL 17 service container.

## Implemented in repository
- .NET 10 Blazor WASM / Tailwind UI and controller-based ASP.NET Core API, Application interfaces, Infrastructure EF Core PostgreSQL, dependency-free Domain. No MediatR project dependency. A CI architecture guard checks project references and MediatR package references.
- Authentication, staff administration, password recovery implementation, profile, region/category management, editorial content, approval and revision history, image upload/crop/thumbnail, public article/list/search/trending, integration keys/receipts/duplicate indicators, social preparation and delivery, SEO/sitemaps, ads configuration, analytics, website settings, grievance and correction UI, manual English translation.
- Shared responsive layouts, selection controls, skeletons, light/dark/system theme, browser scenarios, deployment packaging, production validation, bounded image variant cache, query indexes, readiness, structured telemetry, backup/restore scripts.

## Release gates (not verified in production)
1. Successful latest CI, including backup/restore and combined package.
2. Deploy to actual HTTPS hosting, apply all known migrations, verify /health/live and /health/ready, configure canonical SEO origin and real domain, configure server-only JWT/database secrets.
3. Review actual screenshots, keyboard/accessibility and device behavior. Mock browser checks are not comprehensive manual visual verification.
4. Provision verified publisher/contact details and reviewed legal policies; only enable grievances when prerequisites are satisfied.
5. Configure SMTP provider and verify real password recovery. Durable email delivery and additional recovery abuse/timing mitigation remain improvements.
6. Configure an external AI runner with dedicated key, approved research/source verification and human approval. No live scheduler is active. Lower-level geography requires verified master records.
7. Verify Meta platform permissions, credentials and staging publishing. OAuth and uncertain-delivery reconciliation UI are not complete. Never automatically retry uncertain publication.
8. Verify search indexing in Search Console, AdSense account and actual consent provider. Revenue reporting does not fetch live AdSense earnings.
9. Configure production monitoring collector, secure backup schedule/off-host retention and perform actual restore drill. CI fixtures are not production backups.
10. Benchmark real database query plans, transfer sizes and latency; perform strict script-level CSP and deployment security review.

## Scope limits
This audit inspected project manifests, route/controller structure, selected implementation files, current docs, repository filename inventory and CI results. No demo/placeholder-named production files were found in the inventory; this is not proof that every string, dead branch, or unreachable code path has been eliminated. Static editorial content and environment examples are legitimate; test fixtures are intentionally synthetic. No full WYSIWYG, automatic translation, live ad revenue, or additional provider service is assumed. No production credentials, hosting access or live measurements were available. No new schema migration is introduced in this increment.

## Release package validation increment
Added an automated package-level production-mode smoke gate using a disposable migrated PostgreSQL database, random ephemeral credentials and real Chromium UI/API interactions. HTTP assertions cover health, static assets, public masters, SEO and protected routes. CI publishes smoke evidence; the deployment artifact requires this gate to pass. The smoke gate is not a live deployment or provider verification.
