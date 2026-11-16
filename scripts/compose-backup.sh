#!/usr/bin/env bash
set -euo pipefail

fail() {
    printf '%s\n' "$*" >&2
    exit 1
}

case ${1:-} in
    backup|restore) [[ $# == 3 ]] || fail 'Informe ação, projeto Compose e diretório.' ;;
    rotate) [[ $# == 3 || $# == 4 ]] || fail 'Informe rotate, projeto, diretório e quantidade opcional.' ;;
    *) fail 'Uso: bash scripts/compose-backup.sh {backup|restore|rotate} PROJETO_COMPOSE DIRETORIO [COPIAS]' ;;
esac

action=$1
project=$2
bundle=$3
[[ $project =~ ^[a-z0-9][a-z0-9_-]*$ ]] || fail 'Nome de projeto Compose inválido.'
[[ -n $bundle ]] || fail 'Informe o diretório da cópia.'
retention=${4:-7}
[[ $retention =~ ^[1-9][0-9]{0,2}$ ]] || fail 'Informe de 1 a 999 cópias para retenção.'

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
compose=(docker compose --file compose.yaml --project-name "$project")
project_filter="label=com.docker.compose.project=$project"
umask 077

lock_root="${TMPDIR:-/tmp}/accounting-office-backup-locks"
mkdir -p -- "$lock_root"
lock="$lock_root/$project"
mkdir -- "$lock" 2>/dev/null || fail 'Já existe uma operação de backup ou restauração para este projeto.'
running_web=()
staging=''

restart_web() {
    if (( ${#running_web[@]} > 0 )); then
        docker start "${running_web[@]}" >/dev/null || return 1
        running_web=()
    fi
}

cleanup() {
    local status=$?
    trap - EXIT INT TERM
    if ! restart_web; then
        printf 'Não foi possível religar o web. Verifique o Docker e reinicie o serviço.\n' >&2
        status=1
    fi
    if [[ -n $staging ]]; then
        rm -rf -- "$staging" || status=1
    fi
    rm -rf -- "$lock" || status=1
    exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
printf '%s\n' "$$" > "$lock/pid"

verify_bundle() (
    cd -- "$1" || return 1
    for file in database.dump files.tar SHA256SUMS; do
        [[ -f $file && ! -L $file ]] || return 1
    done
    sha256sum database.dump files.tar | cmp -s - SHA256SUMS
)

backup_bundle() {
    local destination=$1 database writers
    database=$("${compose[@]}" ps --status running --quiet db)
    [[ -n $database ]] || fail 'O serviço db do projeto de origem deve estar em execução.'
    writers=$(docker ps -q --filter "$project_filter" --filter label=com.docker.compose.service=web)
    [[ -z $writers ]] || fail 'Pare o serviço web e seus contêineres avulsos antes de copiar.'

    mkdir -p -- "$(dirname -- "$destination")"
    mkdir -- "$destination"
    "${compose[@]}" exec -T db sh -ec '
        export PGPASSWORD="$POSTGRES_PASSWORD"
        exec pg_dump -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom
    ' > "$destination/database.dump"
    "${compose[@]}" run --rm --no-deps -T --user root --entrypoint tar web \
        --numeric-owner -C /var/lib/accounting-office -cf - documents keys recordings > "$destination/files.tar"
    (
        cd -- "$destination"
        sha256sum database.dump files.tar > SHA256SUMS.tmp
        mv -- SHA256SUMS.tmp SHA256SUMS
    )
    printf 'Cópia concluída em %s.\n' "$destination"
}

prune_bundles() {
    local newest=$1 candidate name remaining=$((retention - 1))
    local candidates=() ordered=()
    for candidate in "$bundle"/backup-*; do
        [[ -d $candidate && ! -L $candidate && $candidate != "$newest" ]] || continue
        name=${candidate##*/}
        [[ $name =~ ^backup-[0-9]{8}T[0-9]{6}Z-[a-zA-Z0-9]+$ ]] || continue
        if verify_bundle "$candidate" 2>/dev/null; then
            candidates+=("$name")
        else
            printf 'Retenção ignorou cópia incompleta ou alterada em %s.\n' "$candidate" >&2
        fi
    done
    (( ${#candidates[@]} > 0 )) || return 0
    mapfile -t ordered < <(printf '%s\n' "${candidates[@]}" | sort -r)
    for name in "${ordered[@]}"; do
        if (( remaining > 0 )); then
            remaining=$((remaining - 1))
        else
            rm -rf -- "$bundle/$name"
            printf 'Retenção removeu %s.\n' "$bundle/$name"
        fi
    done
}

if [[ $action == backup ]]; then
    backup_bundle "$bundle"
    exit 0
fi

if [[ $action == rotate ]]; then
    mkdir -p -- "$bundle"
    bundle=$(cd -- "$bundle" && pwd -P)
    owner="$bundle/.backup-project"
    if [[ ! -e $owner && ! -L $owner ]]; then
        (set -o noclobber; printf '%s\n' "$project" > "$owner") ||
            fail 'Outro processo está configurando este diretório de cópias.'
    fi
    [[ -f $owner && ! -L $owner && $(cat -- "$owner") == "$project" ]] ||
        fail 'Use um diretório exclusivo para as cópias deste projeto.'
    # Interrompe somente os contêineres web que estavam ligados neste projeto.
    web_ids=$(docker ps -q --filter "$project_filter" --filter label=com.docker.compose.service=web)
    if [[ -n $web_ids ]]; then
        mapfile -t web_to_stop <<< "$web_ids"
        for container in "${web_to_stop[@]}"; do
            oneoff=$(docker inspect --format '{{index .Config.Labels "com.docker.compose.oneoff"}}' "$container")
            [[ ${oneoff,,} != true ]] || fail 'Finalize os comandos web avulsos antes da cópia agendada.'
        done
        running_web=("${web_to_stop[@]}")
        docker stop "${running_web[@]}" >/dev/null
    fi
    stamp=$(date -u +%Y%m%dT%H%M%SZ)
    staging=$(mktemp -d "$bundle/.pending-$stamp-XXXXXX")
    completed="$bundle/backup-$stamp-${staging##*-}"
    [[ ! -e $completed && ! -L $completed ]] || fail 'O diretório de destino já existe.'
    backup_bundle "$staging/bundle"
    verify_bundle "$staging/bundle" || fail 'A verificação da nova cópia falhou.'
    mv -- "$staging/bundle" "$completed"
    rmdir -- "$staging"
    staging=''
    restart_web || fail 'A cópia terminou, mas o serviço web precisa ser religado.'
    prune_bundles "$completed"
    printf 'Cópia verificada em %s. Retenção de %s cópia(s).\n' "$completed" "$retention"
    exit 0
fi

verify_bundle "$bundle" || fail 'Cópia incompleta ou corrompida. Verifique os dois arquivos e SHA256SUMS.'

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
