#!/usr/bin/env bash
# CI only: dedicated disposable database and loopback HTTP, never a real deployment.
set -euo pipefail
: "${POSTGRES_CONTAINER:?CI PostgreSQL service container required}"
package="$(realpath "${1:?Published package directory required}")"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
evidence="$root/artifacts/release-evidence"
mkdir -p "$evidence"
test -f "$package/Khabarwa.Api.dll"
test -s "$package/wwwroot/_framework/blazor.webassembly.js"
test ! -e "$package/appsettings.Development.json"
test ! -e "$package/wwwroot/appsettings.Development.json"
db="khabarwa_release_${GITHUB_RUN_ID:-$$}_${GITHUB_RUN_ATTEMPT:-1}"
pid=""
created=0
cleanup(){
  if [[ -n "$pid" ]]; then kill "$pid" 2>/dev/null || true; wait "$pid" 2>/dev/null || true; fi
  if [[ "$created" == 1 ]]; then
    docker exec -e PGPASSWORD=ci_only "$POSTGRES_CONTAINER" dropdb -h 127.0.0.1 -U khabarwa_test --if-exists "$db" || true
  fi
}
trap cleanup EXIT
docker exec -e PGPASSWORD=ci_only "$POSTGRES_CONTAINER" createdb -h 127.0.0.1 -U khabarwa_test "$db"
created=1
export ASPNETCORE_ENVIRONMENT=Production
export DOTNET_ENVIRONMENT=Production
export ASPNETCORE_URLS=http://127.0.0.1:5199
export ConnectionStrings__DefaultConnection="Host=127.0.0.1;Port=5432;Database=$db;Username=khabarwa_test;Password=ci_only"
export Jwt__SigningKey="$(openssl rand -base64 48)"
export Seo__HostWasm=true
export Seo__PublicOrigin=https://release.example.test
export AllowedHosts=127.0.0.1
export BootstrapAdmin__Email=release-admin@example.test
export BootstrapAdmin__DisplayName="Release Admin"
export BootstrapAdmin__Password="$(openssl rand -hex 24)"
export KHABARWA_RELEASE_EMAIL="$BootstrapAdmin__Email"
export KHABARWA_RELEASE_PASSWORD="$BootstrapAdmin__Password"
(cd "$package" && dotnet Khabarwa.Api.dll --migrate && dotnet Khabarwa.Api.dll --bootstrap-admin)
unset BootstrapAdmin__Password BootstrapAdmin__Email BootstrapAdmin__DisplayName
(cd "$package" && exec dotnet Khabarwa.Api.dll) >"$evidence/server.log" 2>&1 &
pid=$!
origin=http://127.0.0.1:5199
ready=0
for _ in $(seq 1 60); do
  if curl --silent --fail "$origin/health/ready" >/dev/null; then ready=1; break; fi
  if ! kill -0 "$pid" 2>/dev/null; then echo "Published application exited; inspect CI server log." >&2; exit 1; fi
  sleep 1
done
test "$ready" = 1
python3 "$root/scripts/check-release-http.py" "$origin" | tee "$evidence/http-checks.txt"
(cd "$root/tests/browser" && npx playwright test --config=release.config.ts)
printf 'Published package smoke checks passed.\n' > "$evidence/result.txt"
