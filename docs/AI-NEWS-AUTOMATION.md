# Khabarwa AI news automation — operating contract

## Deployment gate
- Deploy API and UI; use a real HTTPS API origin, verify health/live and health/ready, and apply existing EF migrations explicitly.
- Create a dedicated active BackOfficeUser and issue an integration API key through SuperAdmin /admin/integration. Store the returned secret in a trusted credential store, never in prompts, repository files, logs, screenshots, query strings, or browser storage. Rotate before expiry. An external automation runner must have authorized access to that secret.
- Import docs/integration.openapi.json after replacing the example server URL. Check real HTTPS connectivity using authenticated category and region reads. A localhost address is not accessible to a cloud runner.
- No provider or scheduler is installed by this document. The API does not crawl sources or call an AI model. The editorial operator owns source verification and approval.

## Suggested recurring run (IST)
Proposed cadence: hourly; bounded batch of up to 5 new eligible stories per run. Tune after editorial capacity and source availability are confirmed. Start with Bihar; use a rolling 24-hour discovery window and prefer genuinely new developments. Compare event date and publication date; do not recycle old news as breaking. Read recent submitted records and duplicate indicators before submitting. Do not assume an article becomes published.

## Research and verification rules
1. Find current Bihar reporting, authoritative government releases and direct primary sources. Open each actual source and check publication date, event date, names, location and claims. Prefer primary evidence plus independent corroboration where feasible, especially for serious allegations, election, health or public-safety claims. Never treat an unverified social media post or an inaccessible headline as verified fact.
2. If facts conflict or cannot be checked, skip and report the reason. Attribute allegations and distinguish confirmed facts from claims. Do not fabricate quotes, sources, numbers, locations, times or dates.
3. Write original Hindi reporting, not a translation or reproduction of another outlet. Cite the actual source names and URLs. Use short attributed quotations only where essential. Never scrape or reuse copyrighted images; leave featuredMediaId absent.
4. Match the live category and geographic masters, using /regions for districts or /regions/{level} for states and child discovery. State has no parent; Division, District, Subdivision and Block require the immediate parent ID. Do not invent UUIDs or infer a block from an ambiguous name. Use null for unverified finer locations. Use districtId for verified primary district, and additionalDistrictIds only for verified distinct affected districts.

## Submission sequence
- GET /api/v1/integration/categories and /api/v1/integration/regions. Cache the returned IDs only within the run.
- GET /api/v1/integration/news/recent (most recent 50 owned by this key).
- Construct article fields according to the OpenAPI Article schema: title <=300, slug <=200 lowercase ASCII hyphenated, summary <=1200, content <=100000, seoTitle <=160, seoDescription <=320, socialCaption <=2200; version=0; one or more actual source URLs (max 20); optional eventAt ISO 8601 if verified; tags max 20, each <=80; no featuredMediaId. Keep isFeatured and isBreakingNews false unless editorial rules explicitly justify them.
- POST /api/v1/integration/news/check-duplicate with title, slug, categoryId, districtId and sources. Exact headline or existing slug means skip. Shared source is an advisory flag: inspect whether it covers the same event. If uncertain, skip; a false flag is not proof of uniqueness.
- POST /api/v1/integration/news/ingest with X-API-Key and a stable Idempotency-Key, such as a deterministic digest of canonical story identity. Use identical parsed payload and the same key for retry; do not generate a new key to bypass conflict.
- 201: accepted as PendingApproval. 200: replay, not a new article. 409: stop and inspect duplication or key/payload conflict. 400: validate inputs; do not blindly retry. 401/403: stop the run and notify operator to verify credential. 429: honor Retry-After where present and stop or defer. Timeout/5xx: outcome uncertain; retry the same unchanged payload/key only with bounded backoff. Never call admin publication endpoints.
- GET /api/v1/integration/news/{id}/status or /news/recent to report owned records. The API currently does not supply a public URL; do not invent it.

## Run report
Record run start/end IST, checked/eligible/submitted/skipped/replayed/failed counts, story titles and source links, returned IDs and statuses. Do not include credentials or full private request headers. A run with no verified new story is a valid result. Human SuperAdmin checks sources, classification, copyright, and editorial accuracy before publication. Nothing should auto-post to Meta.

## Acceptance test
Use a disposable staging database and dedicated staging credential. Verify missing-key rejection, duplicate check, pending approval, same-key replay, changed-payload conflict, key-scoped status, disabled credential and inactive-region exclusion. Production activation requires a separate actual deployment smoke test and an authorized scheduling environment that can invoke the integration securely.
