#!/usr/bin/env bash
set -euo pipefail
: "${TEST_RECORDING_RESTORE_BUNDLE:?}"
: "${TEST_RECORDING_RESTORE_SOURCE:?}"
: "${TEST_RECORDING_RESTORE_TARGET:?}"
bundle=$TEST_RECORDING_RESTORE_BUNDLE
source_project=$TEST_RECORDING_RESTORE_SOURCE
target_project=$TEST_RECORDING_RESTORE_TARGET
[[ $source_project == recording-restore-source-* && $target_project == recording-restore-target-* ]]
source_compose=(docker compose -f compose.yaml -f tests/compose.recording-restore.yaml --project-name "$source_project")
target_compose=(docker compose -f compose.yaml -f tests/compose.recording-restore.yaml --project-name "$target_project")

# The .NET fixture has stopped its source TestServer before invoking this driver.
tar -C "$bundle/source-media" -cf - . | "${source_compose[@]}" run --rm --no-deps -T --user root --entrypoint sh web -ec '
    root=/var/lib/accounting-office/recordings
    tar --no-same-owner --same-permissions -C "$root" -xf -
    chown -R app:app "$root"
'
bash scripts/compose-backup.sh backup "$source_project" "$bundle/archive"
bash scripts/compose-backup.sh restore "$target_project" "$bundle/archive"
[[ -z $("${target_compose[@]}" ps --status running --quiet web) ]]
# Publish only a random local test port after the operational restore leaves the web stopped.
"${target_compose[@]}" up -d --wait db
target_port=$("${target_compose[@]}" port db 5432)
target_port=${target_port##*:}
[[ $target_port =~ ^[0-9]+$ ]]
umask 077
printf 'Host=127.0.0.1;Port=%s;Database=%s;Username=%s;Password=%s' \
    "$target_port" "$POSTGRES_DB" "$POSTGRES_USER" "$POSTGRES_PASSWORD" > "$bundle/target-connection"
mkdir "$bundle/target-media"
"${target_compose[@]}" run --rm --no-deps -T --user root --entrypoint tar web \
    -C /var/lib/accounting-office/recordings -cf - . |
    tar --no-same-owner --same-permissions -C "$bundle/target-media" -xf -
