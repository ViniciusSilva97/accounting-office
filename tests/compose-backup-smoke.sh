#!/usr/bin/env bash
set -euo pipefail

bundle=$(mktemp -d)
suffix=${bundle##*.}
source_project=backup-ci-source-${suffix,,}
target_project=backup-ci-target-${suffix,,}
invalid_project=backup-ci-invalid-${suffix,,}
source_compose=(docker compose --project-name "$source_project")
target_compose=(docker compose --project-name "$target_project")
export MEILI_MASTER_KEY=disposable-backup-ci-master-key-12345
export POSTGRES_DB=backup_test POSTGRES_USER=backup_test POSTGRES_PASSWORD=backup-test-only

cleanup() {
    "${source_compose[@]}" down -v --remove-orphans
    "${target_compose[@]}" down -v --remove-orphans
    docker compose --project-name "$invalid_project" down -v --remove-orphans
    rm -rf -- "$bundle"
}
trap cleanup EXIT

docker tag "$1" "$source_project-web"
docker tag "$1" "$target_project-web"
"${source_compose[@]}" up -d --wait db
"${source_compose[@]}" exec -T db sh -ec '
    export PGPASSWORD="$POSTGRES_PASSWORD"
    for attempt in $(seq 1 30); do
        if psql -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT 1" >/dev/null 2>&1; then
            exec psql -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1 \
                -c "CREATE TABLE backup_probe (id int PRIMARY KEY); INSERT INTO backup_probe VALUES (42);"
        fi
        sleep 1
    done
    exit 1
'
"${source_compose[@]}" run --rm --no-deps -T --entrypoint sh web -ec '
    root=/var/lib/accounting-office
    mkdir -p "$root/documents/business-files"
    printf documento > "$root/documents/amostra.pdf"
    printf fiscal > "$root/documents/business-files/amostra.xml"
    umask 077
    printf chave > "$root/keys/key.xml"
    mkdir -p "$root/recordings/test-capture"
    printf bloco-privado > "$root/recordings/test-capture/000000.chunk"
    mkdir -p "$root/recordings/test-capture/finalization"
    printf midia-privada > "$root/recordings/test-capture/finalization/attempt-01.webm"
    mkdir -p "$root/recordings/.leases"
    chmod 700 "$root/recordings/.leases"
    printf recording-removal-v1 > "$root/recordings/.leases/removed-probe.removed"
    : > "$root/recordings/.leases/removed-probe.lock"
    printf descartavel > /app/password-reset-outbox/token
'

bash scripts/compose-backup.sh rotate "$source_project" "$bundle/scheduled" 2
copies=("$bundle"/scheduled/backup-*)
[[ ${#copies[@]} == 1 ]]
copy=${copies[0]}
bash scripts/compose-backup.sh restore "$target_project" "$copy"
restored=$("${target_compose[@]}" exec -T db sh -ec '
    psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -At -c "SELECT id FROM backup_probe"
')
[[ $restored == 42 ]]
[[ -z $("${target_compose[@]}" ps --status running --quiet web) ]]
"${target_compose[@]}" run --rm --no-deps -T --entrypoint sh web -ec '
    root=/var/lib/accounting-office
    test "$(cat "$root/documents/amostra.pdf")" = documento
    test "$(cat "$root/documents/business-files/amostra.xml")" = fiscal
    test "$(cat "$root/keys/key.xml")" = chave
    test "$(cat "$root/recordings/test-capture/000000.chunk")" = bloco-privado
    test "$(cat "$root/recordings/test-capture/finalization/attempt-01.webm")" = midia-privada
    test "$(stat -c %a "$root/recordings/test-capture/finalization/attempt-01.webm")" = 600
    test "$(stat -c %a "$root/recordings/test-capture/000000.chunk")" = 600
    test "$(cat "$root/recordings/.leases/removed-probe.removed")" = recording-removal-v1
    test -f "$root/recordings/.leases/removed-probe.lock"
    test "$(stat -c %a "$root/recordings/.leases/removed-probe.removed")" = 600
    test "$(stat -c %a "$root/recordings/.leases/removed-probe.lock")" = 600
    test "$(stat -c %a "$root/recordings/.leases")" = 700
    test "$(stat -c %a "$root/keys/key.xml")" = 600
    test ! -e /app/password-reset-outbox/token
'
if bash scripts/compose-backup.sh restore "$target_project" "$copy"; then
    echo 'A restauração deveria rejeitar um projeto existente.' >&2
    exit 1
fi

printf corrompido >> "$copy/files.tar"
if bash scripts/compose-backup.sh restore "$invalid_project" "$copy"; then
    echo 'A restauração deveria rejeitar uma cópia alterada.' >&2
    exit 1
fi
[[ -z $(docker ps -aq --filter "label=com.docker.compose.project=$invalid_project") ]]

