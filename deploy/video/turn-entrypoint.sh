#!/bin/sh
set -eu
umask 077

fail() { echo 'Configuração TURN inválida. Revise o arquivo protegido do perfil de vídeo.' >&2; exit 1; }
case "${VIDEO_TURN_HOST:-}" in ''|*[!a-z0-9.-]*) fail;; esac
case "${VIDEO_TURN_PUBLIC_IP:-}" in ''|*[!0-9.]*) fail;; esac
case "${APPOINTMENT_VIDEO_TURN_SECRET:-}" in ''|*[!a-zA-Z0-9_-]*) fail;; esac
[ "${#APPOINTMENT_VIDEO_TURN_SECRET}" -ge 32 ] || fail
[ "${#APPOINTMENT_VIDEO_TURN_SECRET}" -le 128 ] || fail

config=/tmp/accounting-office-turn.conf
cat > "$config" <<EOF
listening-port=3478
listening-ip=0.0.0.0
external-ip=${VIDEO_TURN_PUBLIC_IP}
realm=${VIDEO_TURN_HOST}
use-auth-secret
static-auth-secret=${APPOINTMENT_VIDEO_TURN_SECRET}
fingerprint
no-tls
no-tcp-relay
no-multicast-peers
min-port=49160
max-port=49259
user-quota=8
total-quota=96
stale-nonce=600
pidfile=/tmp/accounting-office-turn.pid
log-file=stdout
no-software-attribute
denied-peer-ip=0.0.0.0-0.255.255.255
denied-peer-ip=10.0.0.0-10.255.255.255
denied-peer-ip=100.64.0.0-100.127.255.255
denied-peer-ip=127.0.0.0-127.255.255.255
denied-peer-ip=169.254.0.0-169.254.255.255
denied-peer-ip=172.16.0.0-172.31.255.255
denied-peer-ip=192.168.0.0-192.168.255.255
denied-peer-ip=224.0.0.0-255.255.255.255
denied-peer-ip=::1
denied-peer-ip=fc00::-fdff:ffff:ffff:ffff:ffff:ffff:ffff:ffff
denied-peer-ip=fe80::-febf:ffff:ffff:ffff:ffff:ffff:ffff:ffff
EOF
exec turnserver -c "$config"
