#!/usr/bin/env bash
set -euo pipefail
[[ $# == 1 ]] || { echo 'Informe a imagem de teste.' >&2; exit 1; }
cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
umask 077
bundle=$(mktemp -d)
suffix=${bundle##*.}
source_project=recording-restore-source-${suffix,,}
target_project=recording-restore-target-${suffix,,}
source_compose=(docker compose -f compose.yaml -f tests/compose.recording-restore.yaml --project-name "$source_project")
cleanup() {
    "${source_compose[@]}" down -v --remove-orphans
    docker compose --project-name "$target_project" down -v --remove-orphans
    rm -rf -- "$bundle"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
export MEILI_MASTER_KEY=recording-restore-disposable-key-12345
export POSTGRES_DB=recording_restore_test POSTGRES_USER=recording_restore_test POSTGRES_PASSWORD=recording-restore-test-only
docker tag "$1" "$source_project-web"
docker tag "$1" "$target_project-web"
"${source_compose[@]}" up -d --wait db
source_port=$("${source_compose[@]}" port db 5432)
source_port=${source_port##*:}
[[ $source_port =~ ^[0-9]+$ ]]
export TEST_DATABASE_CONNECTION="Host=127.0.0.1;Port=$source_port;Database=$POSTGRES_DB;Username=$POSTGRES_USER;Password=$POSTGRES_PASSWORD"
export TEST_RECORDING_RESTORE_BUNDLE="$bundle"
export TEST_RECORDING_RESTORE_SOURCE="$source_project"
export TEST_RECORDING_RESTORE_TARGET="$target_project"
export TEST_RECORDING_RESTORE_DRIVER="$PWD/tests/recording-restore-driver.sh"
result="$PWD/tests/AccountingOffice.IntegrationTests/TestResults/recording-restore.trx"
rm -f -- "$result"
dotnet test tests/AccountingOffice.IntegrationTests --configuration Release \
    --filter FullyQualifiedName~Recording_backup_restores_media_permissions_removals_and_quota \
    --logger 'trx;LogFileName=recording-restore.trx'
python3 - "$result" <<'PY'
import sys, xml.etree.ElementTree as ET
ns = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
results = ET.parse(sys.argv[1]).findall('.//t:UnitTestResult', ns)
if len(results) != 1 or results[0].get('outcome') != 'Passed' or not results[0].get('testName', '').endswith('Recording_backup_restores_media_permissions_removals_and_quota'):
    raise SystemExit('O cenário obrigatório de restauração não foi executado e aprovado.')
print('Restauração dirigida: cenário obrigatório executado e aprovado.')
PY
