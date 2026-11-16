#!/usr/bin/env bash
set -euo pipefail
umask 077
bundle=$(mktemp -d)
container=accounting-video-ci-${bundle##*.}
lan_suffix=${bundle##*.}
lan_project=accounting-lan-ci-${lan_suffix,,}
lan_compose=(docker compose --project-name "$lan_project" -f compose.yaml -f compose.https.lan.yaml -f "$bundle/lan-smoke.yaml")
cleanup() {
    result=$?
    if [ -f "$bundle/lan-smoke.yaml" ]; then
        if [ "$result" -ne 0 ]; then "${lan_compose[@]}" logs --tail 80 >&2 || true; fi
        "${lan_compose[@]}" down --volumes --remove-orphans >/dev/null 2>&1 || true
    fi
    docker rm -f "$container" >/dev/null 2>&1 || true
    rm -rf -- "$bundle"
}
trap cleanup EXIT
export MEILI_MASTER_KEY=disposable-video-ci-master-key-12345
export POSTGRES_PASSWORD=disposable-video-ci-password
export APP_PORT=8080

docker compose -f compose.yaml -f compose.video.local.yaml config --format json > "$bundle/local-compose.json"
python3 - "$bundle/local-compose.json" <<'PY'
import json, sys
local = json.load(open(sys.argv[1])); web = local['services']['web']; env = web['environment']
assert env['AppointmentVideo__Enabled'] == env['AppointmentVideo__LocalTesting'] == 'true'
assert env['ASPNETCORE_ENVIRONMENT'] == 'Development'
assert env['Realtime__PublicOrigin'] == 'http://localhost:8080'
assert len(web['ports']) == 1 and web['ports'][0]['host_ip'] == '127.0.0.1'
assert not any(name in local['services'] for name in ('video_turn', 'video_proxy'))
print('Compose local: vídeo ativo em Development e porta restrita a loopback OK')
PY

python3 - "$bundle" <<'PY'
from pathlib import Path
import sys
sys.path.insert(0, 'scripts')
import video_environment
root = Path(sys.argv[1])
values = video_environment.prepare(root / 'profile.env', 'office.example.com', 'turn.example.com', '8.8.8.8')
# Network test uses a documentation address only as the advertised relay address.
values['VIDEO_TURN_PUBLIC_IP'] = '203.0.113.10'
(root / 'turn.env').write_text('\n'.join(f'{key}={value}' for key, value in values.items()) + '\n')
PY

docker compose --env-file "$bundle/profile.env" -f compose.yaml -f compose.video.yaml config --format json > "$bundle/compose.json"
python3 - "$bundle/compose.json" <<'PY'
import json, sys
config = json.load(open(sys.argv[1]))
web = config['services']['web']
assert not web.get('ports'), 'web must not bypass the HTTPS proxy'
assert web['environment']['AppointmentVideo__Enabled'] == 'false'
assert web['environment']['AppointmentVideo__GroupEnabled'] == 'false'
assert web['environment']['ReverseProxy__KnownProxy'] == config['services']['video_proxy']['networks']['video_proxy']['ipv4_address']
assert 'Host: office.example.com' in web['healthcheck']['test']
assert config['services']['video_turn']['image'] == 'coturn/coturn:4.19.0-r0'
assert config['services']['video_proxy']['image'] == 'caddy:2.11.9-alpine'
print('Compose de vídeo: configuração e isolamento OK')
PY

docker run --rm --network none --entrypoint caddy \
    --env VIDEO_WEB_HOST=office.example.com \
    --mount "type=bind,src=$PWD/deploy/video/Caddyfile,dst=/etc/caddy/Caddyfile,readonly" \
    caddy:2.11.9-alpine validate --config /etc/caddy/Caddyfile --adapter caddyfile

docker run -d --name "$container" --read-only \
    --tmpfs /tmp:mode=1777 --tmpfs /var/lib/coturn:mode=1777 \
    --env-file "$bundle/turn.env" -p 127.0.0.1::3478/udp \
    --mount "type=bind,src=$PWD/deploy/video/turn-entrypoint.sh,dst=/opt/accounting-office/turn-entrypoint.sh,readonly" \
    --entrypoint /bin/sh coturn/coturn:4.19.0-r0 /opt/accounting-office/turn-entrypoint.sh >/dev/null
mapping=$(docker port "$container" 3478/udp)
python3 - "$bundle/profile.env" "${mapping##*:}" <<'PY'
from pathlib import Path
import sys, time
sys.path.insert(0, 'scripts')
from video_environment import read
from turn_probe import ProbeError, probe
values = read(Path(sys.argv[1])); port = int(sys.argv[2])
for attempt in range(30):
    try:
        probe('127.0.0.1', port, values['APPOINTMENT_VIDEO_TURN_SECRET'], '203.0.113.10', timeout=.5)
        break
    except ProbeError:
        if attempt == 29: raise SystemExit('coturn não confirmou alocação/liberação autenticadas.')
        time.sleep(.2)
try:
    probe('127.0.0.1', port, 'disposable-wrong-secret-for-test', '203.0.113.10')
except ProbeError:
    pass
else:
    raise SystemExit('coturn aceitou uma credencial inválida.')
print('coturn real: alocação, integridade, IP anunciado, liberação e rejeição de segredo incorreto OK')
PY


# Exercise the LAN HTTPS profile and the exact Caddy configuration with a real TLS client.
export LAN_HTTPS_HOST=127.0.0.1
docker compose -f compose.yaml -f compose.https.lan.yaml config --format json > "$bundle/lan-compose.json"
python3 - "$bundle/lan-compose.json" <<'PY'
import json, sys
config = json.load(open(sys.argv[1]))
web = config['services']['web']; proxy = config['services']['lan_https']
env = web['environment']
assert not web.get('ports'), 'LAN HTTPS must not expose web directly'
assert env['AppointmentVideo__Enabled'] == env['AppointmentVideo__LocalTesting'] == 'true'
assert env['ASPNETCORE_ENVIRONMENT'] == 'Development'
assert env['AppointmentVideo__GroupEnabled'] == 'true'
assert env['Realtime__PublicOrigin'] == 'https://127.0.0.1:8443'
assert env['AllowedHosts'] == '127.0.0.1'
assert env['ReverseProxy__KnownProxy'] == proxy['networks']['lan_proxy']['ipv4_address']
assert web['networks']['lan_proxy']['ipv4_address'] != env['ReverseProxy__KnownProxy']
assert proxy['ports'][0]['host_ip'] == '127.0.0.1'
assert int(proxy['ports'][0]['published']) == proxy['ports'][0]['target'] == 8443
print('Compose HTTPS LAN: origem, proxy confiável e publicação restrita ao IP OK')
PY
LAN_VIDEO_ENABLED=false docker compose -f compose.yaml -f compose.https.lan.yaml config --format json > "$bundle/lan-disabled.json"
python3 - "$bundle/lan-disabled.json" <<'PY'
import json, sys
assert json.load(open(sys.argv[1]))['services']['web']['environment']['AppointmentVideo__Enabled'] == 'false'
print('Compose HTTPS LAN: desativação explícita do vídeo OK')
PY
LAN_GROUP_VIDEO_ENABLED=false docker compose -f compose.yaml -f compose.https.lan.yaml config --format json > "$bundle/lan-pair.json"
python3 - "$bundle/lan-pair.json" <<'PYTEST'
import json, sys
env = json.load(open(sys.argv[1]))['services']['web']['environment']
assert env['AppointmentVideo__Enabled'] == 'true'
assert env['AppointmentVideo__GroupEnabled'] == 'false'
print('Compose HTTPS LAN: retorno ao vídeo individual OK')
PYTEST
# Keep real service networks and startup ordering. Replace only the application process
# with a tiny HTTP upstream, so the test does not require a database or application build.
cat > "$bundle/upstream.Caddyfile" <<'EOF'
:8080 {
    respond "LAN upstream OK"
}
EOF
cat > "$bundle/lan-smoke.yaml" <<EOF
services:
  web:
    image: caddy:2.11.9-alpine
    build: !reset null
    entrypoint: ["caddy", "run", "--config", "/etc/caddy/upstream.Caddyfile", "--adapter", "caddyfile"]
    command: []
    depends_on: !reset {}
    volumes: !override
      - $bundle/upstream.Caddyfile:/etc/caddy/upstream.Caddyfile:ro
    healthcheck:
      test: ["CMD", "wget", "-q", "-O", "/dev/null", "http://127.0.0.1:8080/health/ready"]
      interval: 1s
      timeout: 2s
      retries: 20
      start_period: 1s
  lan_https:
    ports: !override
      - "127.0.0.1::8443"
EOF
"${lan_compose[@]}" up --no-build -d --wait web lan_https
lan_container=$("${lan_compose[@]}" ps -q lan_https)
for attempt in $(seq 1 40); do
    if docker cp "$lan_container:/data/caddy/pki/authorities/local/root.crt" "$bundle/lan-root.crt" >/dev/null 2>&1; then break; fi
    sleep .25
done
mapping=$(docker port "$lan_container" 8443/tcp)
# Verify the real Compose proxy reaches the upstream after web becomes healthy.
for attempt in $(seq 1 40); do
    if status=$(curl --silent --show-error --cacert "$bundle/lan-root.crt" --output /dev/null --write-out '%{http_code}' "https://127.0.0.1:${mapping##*:}"); then break; fi
    sleep .25
done
test "$status" = 200
test "$(curl --fail --silent --cacert "$bundle/lan-root.crt" "https://127.0.0.1:${mapping##*:}")" = "LAN upstream OK"
# The same TLS endpoint must fail verification without the exported CA.
if curl --silent --output /dev/null "https://127.0.0.1:${mapping##*:}"; then
    echo 'A CA local foi aceita sem confiança explícita no cliente isolado.' >&2
    exit 1
fi
echo 'Compose LAN real: inicialização, IPs distintos, certificado IP e resposta HTTPS do upstream OK'
