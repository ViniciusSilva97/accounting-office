#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
umask 077
export PGHOST=127.0.0.1 PGPORT=${TEST_RECORDING_NATIVE_PG_PORT:-5432}
export PGUSER=recording_restore_test PGPASSWORD=recording-restore-test-only PGDATABASE=recording_restore_test
[[ $PGPORT =~ ^[0-9]+$ ]]
pg() {
    local tool=$1; shift
    if [[ -n ${TEST_RECORDING_NATIVE_PG_BIN:-} ]]; then "${TEST_RECORDING_NATIVE_PG_BIN}/$tool" "$@"; else "$tool" "$@"; fi
}
# This is an explicitly disposable, exclusive local PostgreSQL role/cluster.
pg psql --no-psqlrc --dbname=postgres --set=ON_ERROR_STOP=1 --tuples-only --no-align --command='SELECT current_user' | grep -Fx recording_restore_test
bundle=$(mktemp -d -t recording-restore-native-XXXXXXXX)
cleanup() {
    if [[ -f $bundle/target-name ]]; then
        local target; target=$(cat "$bundle/target-name")
        if [[ $target =~ ^recording_restore_test_target_[0-9]+_[0-9]+$ ]]; then
            pg dropdb --if-exists "$target" || true
        fi
    fi
    rm -rf -- "$bundle"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
export TEST_DATABASE_CONNECTION="Host=127.0.0.1;Port=$PGPORT;Database=$PGDATABASE;Username=$PGUSER;Password=$PGPASSWORD"
export TEST_RECORDING_RESTORE_BUNDLE=$bundle
export TEST_RECORDING_RESTORE_SOURCE=recording-restore-source-native
export TEST_RECORDING_RESTORE_DRIVER="$PWD/tests/recording-restore-native-driver.sh"
result="$PWD/tests/AccountingOffice.IntegrationTests/TestResults/recording-restore-native.trx"
rm -f -- "$result"
"${TEST_DOTNET_BIN:-dotnet}" test tests/AccountingOffice.IntegrationTests --configuration Release --no-build -m:1 \
    --filter FullyQualifiedName~Recording_backup_restores_media_permissions_removals_and_quota \
    --logger 'trx;LogFileName=recording-restore-native.trx'
python3 - "$result" <<'PY'
import sys, xml.etree.ElementTree as ET
ns={'t':'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
results=ET.parse(sys.argv[1]).findall('.//t:UnitTestResult',ns)
if len(results)!=1 or results[0].get('outcome')!='Passed' or not results[0].get('testName','').endswith('Recording_backup_restores_media_permissions_removals_and_quota'):
    raise SystemExit('A recuperação nativa obrigatória não foi executada e aprovada.')
print('Recuperação nativa aprovada: PostgreSQL, SLA/histórico, mídia, permissões, remoções e quota.')
PY
