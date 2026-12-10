#!/usr/bin/env bash
# Run on a trusted operator host. libpq PG* variables / protected PGPASSFILE supply credentials.
set -euo pipefail
umask 077
: "${PGDATABASE:?Set PGDATABASE to the source database name}"
: "${1:?Usage: bash scripts/backup-postgres.sh /secure/backup-directory}"
out="$1"
mkdir -p -- "$out"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
tmp="$(mktemp "$out/.khabarwa-$stamp.XXXXXXXX")"
trap 'rm -f -- "$tmp"' EXIT
pg_dump --format=custom --no-owner --no-privileges --file="$tmp"
pg_restore --list "$tmp" >/dev/null
name="khabarwa-$stamp-${tmp##*.}.dump"
mv -- "$tmp" "$out/$name"
(cd "$out" && sha256sum "$name" > "$name.sha256")
printf 'Backup created: %s\n' "$out/$name"
