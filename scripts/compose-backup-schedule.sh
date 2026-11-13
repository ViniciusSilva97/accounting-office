#!/usr/bin/env bash
set -euo pipefail

fail() {
    printf '%s\n' "$*" >&2
    exit 1
}

[[ $# == 3 || $# == 4 ]] ||
    fail 'Uso: bash scripts/compose-backup-schedule.sh PROJETO DIRETORIO HH:MM [COPIAS]'
project=$1
bundle=$2
scheduled_time=$3
retention=${4:-7}
[[ $project =~ ^[a-z0-9][a-z0-9_-]*$ ]] || fail 'Nome de projeto Compose inválido.'
[[ -n $bundle ]] || fail 'Informe o diretório das cópias.'
[[ $scheduled_time =~ ^([01][0-9]|2[0-3]):[0-5][0-9]$ ]] || fail 'Informe o horário no formato HH:MM.'
[[ $retention =~ ^[1-9][0-9]{0,2}$ ]] || fail 'Informe de 1 a 999 cópias para retenção.'

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
umask 077
mkdir -p -- "$bundle"
bundle=$(cd -- "$bundle" && pwd -P)
lock_root="${TMPDIR:-/tmp}/accounting-office-backup-locks"
mkdir -p -- "$lock_root"
lock="$lock_root/$project.schedule"
mkdir -- "$lock" 2>/dev/null || fail 'Já existe um agendador para este projeto.'
cleanup() {
    local status=$?
    trap - EXIT INT TERM
    rm -rf -- "$lock"
    exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
printf '%s\n' "$$" > "$lock/pid"
marker="$bundle/.last-attempt-$project"
printf 'Agendador ativo para %s às %s, no horário local do computador. Retenção de %s cópia(s).\n' +    "$project" "$scheduled_time" "$retention"

while true; do
    today=$(date +%F)
    now=$(date +%H:%M)
    last_attempt=''
    if [[ -f $marker ]]; then
        last_attempt=$(cat -- "$marker")
    fi
    if [[ $last_attempt != "$today" && ( $now == "$scheduled_time" || $now > "$scheduled_time" ) ]]; then
        printf '%s\n' "$today" > "$marker.tmp"
        mv -- "$marker.tmp" "$marker"
        printf '%s Iniciando cópia de %s.\n' "$(date -Iseconds)" "$project"
        if bash scripts/compose-backup.sh rotate "$project" "$bundle" "$retention"; then
            printf '%s Cópia diária concluída.\n' "$(date -Iseconds)"
        else
            printf '%s Falha na cópia diária. Confira o erro e use rotate para tentar novamente.\n' +                "$(date -Iseconds)" >&2
        fi
    fi
    sleep 30
done
