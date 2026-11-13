#!/usr/bin/env bash
set -euo pipefail

cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.."
work=$(mktemp -d)
worker=''
cleanup() {
    if [[ -n $worker ]]; then
        rm -f -- "$work/state/block_dump"
        wait "$worker" 2>/dev/null || true
    fi
    rm -rf -- "$work"
}
trap cleanup EXIT
mkdir -p "$work/bin" "$work/state" "$work/tmp"
export BACKUP_TEST_STATE="$work/state" TMPDIR="$work/tmp"
export PATH="$work/bin:$PATH"

# Simula somente o Docker. A restauração real continua no smoke test do CI.
cat > "$work/bin/docker" <<'PY'
#!/usr/bin/env python3
import os
import sys
import time
from pathlib import Path

state = Path(os.environ["BACKUP_TEST_STATE"])
args = sys.argv[1:]
with (state / "calls").open("a") as log:
    log.write(" ".join(args) + "\n")
if args[0] == "ps":
    print((state / "running").read_text().strip())
elif args[0] == "inspect":
    print("True" if (state / "oneoff").exists() else "False")
elif args[0] == "stop":
    (state / "running").write_text("")
elif args[0] == "start":
    if (state / "fail_start").exists():
        sys.exit(1)
    (state / "running").write_text("\n".join(args[1:]))
elif args[0] == "compose":
    command = args[5:]
    if command[0] == "ps":
        if not (state / "missing_db").exists():
            print("db1")
    elif command[0] == "exec":
        (state / "dump_started").touch()
        deadline = time.monotonic() + 10
        while (state / "block_dump").exists():
            if time.monotonic() >= deadline:
                sys.exit(1)
            time.sleep(0.02)
        sys.stdout.write("dump ficticio")
    elif command[0] == "run":
        sys.stdout.write("arquivo ficticio")
        if (state / "fail_tar").exists():
            sys.exit(1)
    else:
        sys.exit("Comando compose inesperado: " + repr(command))
else:
    sys.exit("Comando Docker inesperado: " + repr(args))
PY
chmod +x "$work/bin/docker"

expect_failure() {
    if "$@" > "$work/failure.log" 2>&1; then
        printf 'O comando deveria falhar: %s\n' "$*" >&2
        exit 1
    fi
}

fixture() {
    local folder=$1
    mkdir -p "$folder"
    printf banco > "$folder/database.dump"
    printf arquivos > "$folder/files.tar"
    (cd "$folder" && sha256sum database.dump files.tar > SHA256SUMS)
}

copy_count() {
    find "$1" -mindepth 1 -maxdepth 1 -type d -name 'backup-*' | wc -l
}

run_copy() {
    bash scripts/compose-backup.sh rotate test-backup "$1" "${2:-2}" > "$work/copy.log" 2>&1
}

root="$work/cópias com espaço"
mkdir -p "$root"
old="$root/backup-20190101T030000Z-100"
recent="$root/backup-20200101T030000Z-200"
corrupt="$root/backup-20180101T030000Z-300"
fixture "$old"
fixture "$recent"
fixture "$corrupt"
printf alterado >> "$corrupt/files.tar"
fixture "$root/copia-manual"
ln -s "$work/state" "$root/backup-20170101T030000Z-400"
printf web1 > "$work/state/running"
run_copy "$root"
[[ ! -e $old && -d $recent && -d $corrupt && -d $root/copia-manual ]]
[[ -L $root/backup-20170101T030000Z-400 ]]
[[ $(copy_count "$root") == 3 ]]
[[ $(cat "$work/state/running") == web1 ]]

# Falha parcial, falha de banco e falha de retomada preservam as cópias antigas.
touch "$work/state/fail_tar"
expect_failure run_copy "$root" 1
[[ -d $recent && $(copy_count "$root") == 3 ]]
[[ $(cat "$work/state/running") == web1 ]]
[[ -z $(find "$root" -maxdepth 1 -name '.pending-*' -print) ]]
rm "$work/state/fail_tar"
touch "$work/state/missing_db"
expect_failure run_copy "$root"
[[ $(cat "$work/state/running") == web1 ]]
rm "$work/state/missing_db"
touch "$work/state/fail_start"
expect_failure run_copy "$root" 1
[[ -d $recent && $(copy_count "$root") == 4 ]]
rm "$work/state/fail_start"

# Um web inicialmente desligado continua desligado.
: > "$work/state/running"
run_copy "$root" 1
[[ ! -s $work/state/running && ! -e $recent ]]
[[ $(copy_count "$root") == 2 ]]
expect_failure bash scripts/compose-backup.sh rotate outro-projeto "$root"
expect_failure run_copy "$root" 0
expect_failure run_copy "$root" 1000
printf web1 > "$work/state/running"
touch "$work/state/oneoff"
expect_failure run_copy "$root"
[[ $(cat "$work/state/running") == web1 ]]
rm "$work/state/oneoff"

# A exclusão mútua abrange a cópia manual e a restauração.
touch "$work/state/block_dump"
rm -f "$work/state/dump_started"
run_copy "$work/concurrent" &
worker=$!
for attempt in $(seq 1 100); do
    [[ -f $work/state/dump_started ]] && break
    sleep 0.02
done
[[ -f $work/state/dump_started ]]
expect_failure bash scripts/compose-backup.sh backup test-backup "$work/manual"
expect_failure bash scripts/compose-backup.sh restore test-backup "$work/manual"
rm "$work/state/block_dump"
wait "$worker"
worker=''
[[ $(cat "$work/state/running") == web1 ]]
[[ $(copy_count "$work/concurrent") == 1 ]]

# Uma interrupção durante o dump limpa o pacote parcial e religa o web.
touch "$work/state/block_dump"
rm -f "$work/state/dump_started"
bash scripts/compose-backup.sh rotate test-backup "$work/interrupted" 2 > "$work/interrupted.log" 2>&1 &
worker=$!
for attempt in $(seq 1 100); do
    [[ -f $work/state/dump_started ]] && break
    sleep 0.02
done
[[ -f $work/state/dump_started ]]
kill -TERM "$worker"
rm "$work/state/block_dump"
if wait "$worker"; then
    printf 'A operação interrompida deveria falhar.\n' >&2
    exit 1
fi
worker=''
[[ $(cat "$work/state/running") == web1 ]]
[[ $(copy_count "$work/interrupted") == 0 ]]
[[ -z $(find "$work/interrupted" -maxdepth 1 -name '.pending-*' -print) ]]

# Confere o agendamento com relógio e esperas simulados.
cat > "$work/bin/date" <<'SH'
#!/usr/bin/env bash
read -r day clock < "$BACKUP_TEST_STATE/clock"
case "$*" in
    +%F) printf '%s\n' "$day" ;;
    +%H:%M) printf '%s\n' "$clock" ;;
    -Iseconds) printf '%sT%s:00\n' "$day" "$clock" ;;
    '-u +%Y%m%dT%H%M%SZ') printf '%sT030000Z\n' "${day//-/}" ;;
    *) exit 1 ;;
esac
SH
cat > "$work/bin/sleep" <<'SH'
#!/usr/bin/env bash
count=0
if [[ -f $BACKUP_TEST_STATE/ticks ]]; then read -r count < "$BACKUP_TEST_STATE/ticks"; fi
count=$((count + 1))
printf '%s\n' "$count" > "$BACKUP_TEST_STATE/ticks"
[[ $count -lt 3 ]]
SH
chmod +x "$work/bin/date" "$work/bin/sleep"
watch_root="$work/daily"
watch_once() {
    rm -f "$work/state/ticks"
    # O sleep simulado encerra o processo após três consultas do relógio.
    expect_failure bash scripts/compose-backup-schedule.sh test-backup "$watch_root" 03:00 2
}
printf '2026-11-12 02:59\n' > "$work/state/clock"
watch_once
[[ $(copy_count "$watch_root") == 0 ]]
printf '2026-11-12 03:00\n' > "$work/state/clock"
watch_once
[[ $(copy_count "$watch_root") == 1 ]]
watch_once
[[ $(copy_count "$watch_root") == 1 ]]
printf '2026-11-13 04:00\n' > "$work/state/clock"
watch_once
[[ $(copy_count "$watch_root") == 2 ]]
[[ $(cat "$watch_root/.last-attempt-test-backup") == 2026-11-13 ]]
before=$(find "$watch_root" -maxdepth 1 -name 'backup-*' | sort)
printf '2026-11-14 04:00\n' > "$work/state/clock"
touch "$work/state/fail_tar"
watch_once
rm "$work/state/fail_tar"
watch_once
[[ $(find "$watch_root" -maxdepth 1 -name 'backup-*' | sort) == "$before" ]]
[[ $(cat "$watch_root/.last-attempt-test-backup") == 2026-11-14 ]]
run_copy "$watch_root"
[[ $(find "$watch_root" -maxdepth 1 -name 'backup-*' | sort) != "$before" ]]
expect_failure bash scripts/compose-backup-schedule.sh test-backup "$watch_root" 24:00
printf 'Testes de agendamento, retenção e falhas aprovados.\n'
