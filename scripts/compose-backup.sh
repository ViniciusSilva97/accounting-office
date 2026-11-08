#!/usr/bin/env bash
set -euo pipefail

fail() {
    printf '%s\n' "$*" >&2
    exit 1
}

if [[ $# != 3 || ( $1 != backup && $1 != restore ) ]]; then
    fail 'Uso: bash scripts/compose-backup.sh {backup|restore} PROJETO_COMPOSE DIRETORIO'
fi

action=$1
project=$2
bundle=$3
[[ $project =~ ^[a-z0-9][a-z0-9_-]*$ ]] || fail 'Nome de projeto Compose inválido.'
[[ -n $bundle ]] || fail 'Informe o diretório da cópia.'

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
compose=(docker compose --file compose.yaml --project-name "$project")
project_filter="label=com.docker.compose.project=$project"
umask 077

if [[ $action == backup ]]; then
    database=$("${compose[@]}" ps --status running --quiet db)
    [[ -n $database ]] || fail 'O serviço db do projeto de origem deve estar em execução.'
    writers=$(docker ps -q --filter "$project_filter" --filter label=com.docker.compose.service=web)
    [[ -z $writers ]] || fail 'Pare o serviço web e seus contêineres avulsos antes de copiar.'

    mkdir -p -- "$(dirname -- "$bundle")"
    mkdir -- "$bundle"
    "${compose[@]}" exec -T db sh -ec '
        export PGPASSWORD="$POSTGRES_PASSWORD"
        exec pg_dump -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom
    ' > "$bundle/database.dump"
    "${compose[@]}" run --rm --no-deps -T --user root --entrypoint tar web \
        --numeric-owner -C /var/lib/accounting-office -cf - documents keys > "$bundle/files.tar"
    (
        cd -- "$bundle"
        sha256sum database.dump files.tar > SHA256SUMS.tmp
        mv -- SHA256SUMS.tmp SHA256SUMS
    )
    printf 'Cópia concluída em %s.\n' "$bundle"
    exit 0
fi

(
    cd -- "$bundle"
    sha256sum database.dump files.tar | cmp -s - SHA256SUMS
) || fail 'Cópia incompleta ou corrompida. Verifique os dois arquivos e SHA256SUMS.'

containers=$(docker ps -aq --filter "$project_filter")
volumes=$(docker volume ls -q --filter "$project_filter")
networks=$(docker network ls -q --filter "$project_filter")
[[ -z $containers && -z $volumes && -z $networks ]] ||
    fail 'O projeto de destino já tem recursos. Escolha um nome novo.'

"${compose[@]}" up -d --wait --wait-timeout 90 db
"${compose[@]}" exec -T db sh -ec '
    export PGPASSWORD="$POSTGRES_PASSWORD" PGCONNECT_TIMEOUT=3
    for attempt in $(seq 1 30); do
        if psql -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT 1" >/dev/null 2>&1; then
            exec pg_restore -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
                --single-transaction --exit-on-error --no-owner --no-privileges
        fi
        sleep 1
    done
    echo "PostgreSQL indisponível por TCP." >&2
    exit 1
' < "$bundle/database.dump"
"${compose[@]}" run --rm --no-deps -T --user root --entrypoint tar web \
    --numeric-owner --same-owner --same-permissions -C /var/lib/accounting-office -xf - < "$bundle/files.tar"
printf 'Restauração concluída no projeto %s. O serviço web está parado.\n' "$project"
