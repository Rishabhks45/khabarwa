# Operations, backup and monitoring

## Readiness
GET /health/live is process liveness. GET /health/ready verifies PostgreSQL connectivity and that no known EF migrations are pending, with a three-second cooperative deadline. It returns only ready/not-ready, not connection details. It does not prove data integrity, provider health, or that the database is not ahead of the app. Apply migrations explicitly before promotion.

## Telemetry
Production console logs include JSON output. Request telemetry emits method, route template, status, elapsed milliseconds and a generated X-Request-Id. Static asset successes are omitted from the custom request logs. No URL values, query string, request/response body, credential or reporter details are included in these custom events. Framework, proxy, database and hosting logs must also be reviewed for sensitive content. Do not enable EF sensitive-data logging. Logs require external collection, access controls and retention configuration.

Meter Khabarwa.Api.Operations exposes khabarwa.http.requests and khabarwa.http.duration (ms) through .NET metrics. An external .NET-compatible collector is required; no public metrics endpoint or dashboard is installed. Configure uptime probes for HTTPS /health/live and /health/ready, suggested every 60 seconds, alert after three consecutive failures, plus alerts for sustained 5xx and high latency. These are proposed thresholds, not measured SLOs.

## PostgreSQL backup
Use PostgreSQL client tools compatible with the database version, on a trusted operator host with bash and sha256sum (Linux or WSL). Configure PGHOST, PGPORT, PGUSER, PGDATABASE and a protected PGPASSFILE or approved secret store; require TLS with certificate verification as supported by the host. Do not put passwords in command arguments or source control. Run:

    bash scripts/backup-postgres.sh /secure/backups

The custom-format logical dump includes DB-backed article media, records and schema, but not deployment secrets or cluster-level roles. The script verifies archive readability and writes a SHA-256 checksum. Protect both files, encrypt backup storage, and copy off-host. Checksum detects corruption, not malicious replacement. A daily backup with 7 daily and 4 weekly retained copies is a suggested starting point; confirm RPO/RTO and legal retention requirements. Automate via your host's scheduler only after testing. Use provider point-in-time recovery where available.

## Restore drill
Use an isolated database server or explicitly authorized staging instance with a role allowed to create new databases. Never restore untrusted archives. Verify that the target host is staging before running:

    bash scripts/restore-postgres.sh /secure/backups/khabarwa-EXAMPLE.dump khabarwa_restore_drill01

The script checks checksum, enforces a new khabarwa_restore_ name, refuses the configured source name, and fails if the target already exists. Restore is transactional; on failure the newly created database may remain and must be inspected or removed manually. It never drops or overwrites a database. Run application readiness, validate row counts, sample articles/media, approval history and configuration, and record measured restore duration. Rotate or disable integration credentials and Meta delivery before exposing a restored environment. Preserve the separately secured Social encryption key and deployment secrets for authorized disaster recovery; do not copy production secrets into public staging.

CI exercises backup/restore using a disposable PostgreSQL fixture, not the real database. No production backup, recovery, alerts, scheduler or collector has been activated.
