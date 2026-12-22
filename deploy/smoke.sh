#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export RELAY_IMAGE=${1:?image tag required}
export DB_PASSWORD JWT_KEY
DB_PASSWORD=$(openssl rand -hex 24)
JWT_KEY=$(openssl rand -hex 48)
export RELAY_HOST=localhost HTTP_PORT=18080 HTTPS_PORT=18443
project="relay-check-$$"
compose() { docker compose -p "$project" -f compose.yaml "$@"; }
trap 'compose down -v' EXIT
compose config --quiet
compose up -d --wait db
compose run --rm --no-deps app --migrate
compose up -d app proxy
# The localhost certificate is issued by the disposable Caddy instance.
url=https://localhost:18443
curl -kfsS --retry 12 --retry-delay 2 --retry-all-errors "$url/health" | grep -qx Healthy
curl -kfsS "$url/" | grep -q 'Relay'
curl -kfsS "$url/app.js" -o /dev/null
compose exec -T db pg_dump -U relay -Fc relay | compose exec -T db pg_restore --list >/dev/null
echo "Container, migration, backup and TLS proxy checks passed."
