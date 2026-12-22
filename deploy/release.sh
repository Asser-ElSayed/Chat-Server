#!/usr/bin/env bash
# Run as the dedicated deployment user on a single Docker host.
set -euo pipefail
umask 077
root="$HOME/relay"
sha=${1:?release commit required}
host=${2:?public hostname required}
[[ "$sha" =~ ^[a-f0-9]{40}$ && "$host" =~ ^[a-z0-9.-]+$ ]]
cd "$root"
exec 9>deploy.lock
flock -n 9 || { echo 'Another release is running'; exit 1; }
mkdir -p backups
if [[ ! -f secrets.env ]]; then
    # Never regenerate credentials over an existing database.
    if docker volume inspect relay_database >/dev/null 2>&1; then
        echo 'Restore secrets.env for the existing database before deploying.'
        exit 1
    fi
    printf 'DB_PASSWORD=%s\nJWT_KEY=%s\n' "$(openssl rand -hex 32)" "$(openssl rand -hex 48)" > secrets.tmp
    mv secrets.tmp secrets.env
fi
release="$root/releases/$sha"
previous=$(readlink -f current || :)
[[ -f "$previous/release.env" ]] || previous=''
printf 'RELAY_IMAGE=relay:%s\nRELAY_HOST=%s\n' "$sha" "$host" > "$release/release.env"
stack() {
    local path=$1
    shift
    docker compose -p relay --env-file "$root/secrets.env" --env-file "$path/release.env" -f "$path/compose.yaml" "$@"
}
ready() {
    local name=$1
    for _ in {1..36}; do
        if [[ $(curl --resolve "$name:443:127.0.0.1" -fsS --max-time 5 "https://$name/health" 2>/dev/null) == Healthy ]] &&
            curl --resolve "$name:443:127.0.0.1" -fsS --max-time 5 "https://$name/" -o /dev/null; then
            return 0
        fi
        sleep 5
    done
    return 1
}
activate() {
    stack "$1" up -d --no-deps app &&
    stack "$1" up -d --no-deps proxy &&
    ready "$2"
}

docker image inspect "relay:$sha" >/dev/null
stack "$release" config --quiet
stack "$release" up -d --wait db
backup="backups/$(date -u +%Y%m%dT%H%M%SZ)-$sha.dump"
stack "$release" exec -T db pg_dump -U relay -Fc relay > "$backup.tmp"
stack "$release" exec -T db pg_restore --list < "$backup.tmp" >/dev/null
mv "$backup.tmp" "$backup"
stack "$release" run --rm --no-deps app --migrate
if ! activate "$release" "$host"; then
    echo 'Readiness failed. Database migrations are retained.'
    if [[ -n "$previous" && "$previous" != "$release" ]]; then
        activate "$previous" "$(sed -n 's/^RELAY_HOST=//p' "$previous/release.env")" || {
            echo 'Rollback failed. Operator intervention required.'
            exit 1
        }
        echo 'Previous application restored.'
    fi
    exit 1
fi
ln -sfn "$release" current
# Retain the live and previous images without pruning other Docker workloads.
for path in "$root"/releases/*; do
    tag=${path##*/}
    [[ "$tag" =~ ^[a-f0-9]{40}$ && "$path" != "$release" && "$path" != "$previous" ]] || continue
    [[ -f "$path/release.env" ]] || continue
    docker image rm "relay:$tag" >/dev/null 2>&1 || true
done
find backups -type f -name '*.dump' -mtime +7 -delete
echo "Healthy release $sha on https://$host/"
