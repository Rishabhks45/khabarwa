#!/usr/bin/env bash
# Restore only into a new, isolated database; never overwrite an existing database.
set -euo pipefail
umask 077
: "${1:?Usage: bash scripts/restore-postgres.sh backup.dump khabarwa_restore_NAME}"
: "${2:?Provide a NEW khabarwa_restore_ database name}"
dump="$1"
target="$2"
[[ "$target" =~ ^khabarwa_restore_[a-z0-9_]{1,40}$ ]] || { echo "Target must match khabarwa_restore_ followed by a unique lowercase suffix." >&2; exit 2; }
[[ "$target" != "${PGDATABASE:-}" ]] || { echo "Source and target must differ." >&2; exit 2; }
[[ -f "$dump" && -f "$dump.sha256" ]] || { echo "Backup or checksum missing." >&2; exit 2; }
expected="$(awk 'NR==1{print $1}' "$dump.sha256")"
actual="$(sha256sum -- "$dump" | awk '{print $1}')"
[[ "$expected" =~ ^[a-f0-9]{64}$ && "$actual" == "$expected" ]] || { echo "Checksum mismatch." >&2; exit 2; }
pg_restore --list "$dump" >/dev/null
# createdb fails if target exists; never use --clean or --create during restore.
createdb --maintenance-db=postgres -- "$target"
pg_restore --dbname="$target" --no-owner --no-privileges --exit-on-error --single-transaction "$dump"
printf 'Restored into new database %s. Validate before use.\n' "$target"
