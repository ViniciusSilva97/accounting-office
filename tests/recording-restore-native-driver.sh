#!/usr/bin/env bash
set -euo pipefail
umask 077
: "${TEST_RECORDING_RESTORE_BUNDLE:?}"
: "${PGHOST:?}" "${PGPORT:?}" "${PGUSER:?}" "${PGPASSWORD:?}" "${PGDATABASE:?}"
[[ $PGHOST == 127.0.0.1 && $PGPORT =~ ^[0-9]+$ && $PGUSER == recording_restore_test && $PGDATABASE == recording_restore_test && $PGPASSWORD == recording-restore-test-only ]]
pg() {
    local tool=$1; shift
    if [[ -n ${TEST_RECORDING_NATIVE_PG_BIN:-} ]]; then "${TEST_RECORDING_NATIVE_PG_BIN}/$tool" "$@"; else "$tool" "$@"; fi
}
bundle=$TEST_RECORDING_RESTORE_BUNDLE
[[ -d $bundle/source-media ]]
target=recording_restore_test_target_${BASHPID}_${RANDOM}
# The harness only permits its fixed disposable source and a newly created target.
pg pg_dump --format=custom > "$bundle/database.dump"
tar -C "$bundle/source-media" -cf "$bundle/files.tar" .
pg createdb "$target"
printf '%s' "$target" > "$bundle/target-name"
PGDATABASE=$target pg pg_restore --dbname="$target" --single-transaction --exit-on-error --no-owner --no-privileges < "$bundle/database.dump"
mkdir "$bundle/target-media"
tar --no-same-owner --same-permissions -C "$bundle/target-media" -xf "$bundle/files.tar"
printf 'Host=127.0.0.1;Port=%s;Database=%s;Username=recording_restore_test;Password=recording-restore-test-only' "$PGPORT" "$target" > "$bundle/target-connection"
