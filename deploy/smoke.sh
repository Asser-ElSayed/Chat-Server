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
trap 'docker rm -f "$project-hosted" >/dev/null 2>&1 || true; compose down -v' EXIT
compose config --quiet
compose up -d --wait db
# Reproduce the managed web service without a pre-deploy migration step.
compose exec -T db createdb -U relay hosted
docker run -d --name "$project-hosted" --network "${project}_default" \
    -p 127.0.0.1:18081:8080 -e MigrateOnStartup=true \
    -e RENDER_EXTERNAL_HOSTNAME=relay-test.onrender.com \
    -e "ConnectionStrings__DefaultConnection=Host=db;Database=hosted;Username=relay;Password=$DB_PASSWORD" \
    -e "Jwt__SigningKey=$JWT_KEY" "$RELAY_IMAGE"
curl -fsS --retry 12 --retry-delay 2 --retry-all-errors http://127.0.0.1:18081/live | grep -qx OK
curl -fsS http://127.0.0.1:18081/health | grep -qx Healthy
curl -fsS -D - -o /dev/null http://127.0.0.1:18081/ | grep -i 'content-security-policy:.*wss://relay-test.onrender.com'
docker stop "$project-hosted" >/dev/null

compose run --rm --no-deps app --migrate
compose up -d app proxy
# The localhost certificate is issued by the disposable Caddy instance.
url=https://localhost:18443
curl -kfsS --retry 12 --retry-delay 2 --retry-all-errors "$url/health" | grep -qx Healthy
curl -kfsS "$url/" | grep -q 'Relay'
curl -kfsS "$url/app.js" -o /dev/null
compose exec -T db pg_dump -U relay -Fc relay | compose exec -T db pg_restore --list >/dev/null
echo "Container, migration, backup and TLS proxy checks passed."
