#!/usr/bin/env python3
"""Prepare a private opt-in video environment or explicitly probe an existing deployment."""
import argparse
import ipaddress
import json
import os
from pathlib import Path
import re
import secrets
import socket
import ssl
import stat
import subprocess
import sys
import urllib.error
import urllib.request

from turn_probe import ProbeError, probe

KEYS = {"VIDEO_WEB_HOST", "VIDEO_TURN_HOST", "VIDEO_TURN_PUBLIC_IP", "VIDEO_PROXY_IP", "VIDEO_PROXY_SUBNET",
        "APPOINTMENT_VIDEO_ENABLED", "APPOINTMENT_VIDEO_TURN_SECRET"}


def hostname(value):
    if len(value) > 253 or "." not in value or value != value.lower():
        raise ValueError("Use domínio DNS completo em letras minúsculas, sem protocolo ou caminho.")
    for label in value.split("."):
        if not re.fullmatch(r"[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?", label):
            raise ValueError("Domínio inválido para o perfil de vídeo.")
    try:
        ipaddress.ip_address(value)
    except ValueError:
        return value
    raise ValueError("Informe um domínio DNS, não um endereço IP.")


def validate(values):
    if set(values) != KEYS:
        raise ValueError("O arquivo do perfil está incompleto ou contém chaves não reconhecidas.")
    hostname(values["VIDEO_WEB_HOST"]); hostname(values["VIDEO_TURN_HOST"])
    try:
        public = ipaddress.IPv4Address(values["VIDEO_TURN_PUBLIC_IP"])
        subnet = ipaddress.IPv4Network(values["VIDEO_PROXY_SUBNET"], strict=True)
        proxy = ipaddress.IPv4Address(values["VIDEO_PROXY_IP"])
    except ValueError:
        raise ValueError("Endereço IPv4 ou sub-rede inválidos na configuração do vídeo.") from None
    if not public.is_global or public.is_multicast:
        raise ValueError("Informe o IPv4 público do servidor TURN.")
    if not subnet.is_private or subnet.is_loopback or not 16 <= subnet.prefixlen <= 29:
        raise ValueError("Use uma sub-rede privada de /16 a /29 para o proxy.")
    if proxy not in subnet or int(proxy) <= int(subnet.network_address) + 1 or proxy == subnet.broadcast_address:
        raise ValueError("O IP do proxy deve pertencer à sub-rede e deixar o gateway reservado.")
    if values["APPOINTMENT_VIDEO_ENABLED"] not in {"true", "false"}:
        raise ValueError("APPOINTMENT_VIDEO_ENABLED deve ser true ou false.")
    if not re.fullmatch(r"[A-Za-z0-9_-]{32,128}", values["APPOINTMENT_VIDEO_TURN_SECRET"]):
        raise ValueError("O segredo TURN do perfil deve ter entre 32 e 128 caracteres seguros.")
    return values


def prepare(path, web, turn, public, proxy="172.30.43.2", subnet="172.30.43.0/24"):
    if os.name != "posix":
        raise ValueError("Prepare o perfil no servidor Linux, com suporte a permissões 600.")
    values = validate({"VIDEO_WEB_HOST": web, "VIDEO_TURN_HOST": turn, "VIDEO_TURN_PUBLIC_IP": public,
        "VIDEO_PROXY_IP": proxy, "VIDEO_PROXY_SUBNET": subnet, "APPOINTMENT_VIDEO_ENABLED": "false",
        "APPOINTMENT_VIDEO_TURN_SECRET": secrets.token_hex(32)})
    descriptor = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    if stat.S_IMODE(os.fstat(descriptor).st_mode) & 0o077:
        os.close(descriptor); path.unlink()
        raise ValueError("O sistema de arquivos não preservou as permissões privadas exigidas.")
    with os.fdopen(descriptor, "w", encoding="utf-8") as output:
        output.write("# Configuração privada. Não versionar nem publicar o conteúdo.\n")
        for key, value in values.items():
            output.write(f"{key}={value}\n")
    return values


def read(path):
    if os.name != "posix":
        raise ValueError("Valide o arquivo protegido no servidor Linux.")
    if path.is_symlink() or not path.is_file() or path.stat().st_size > 16384:
        raise ValueError("Use um arquivo regular protegido para a configuração do vídeo.")
    if os.name == "posix" and stat.S_IMODE(path.stat().st_mode) & 0o077:
        raise ValueError("Proteja a configuração com chmod 600 antes de continuar.")
    values = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.startswith("#"):
            continue
        key, separator, value = line.partition("=")
        if not separator or key in values:
            raise ValueError("Linha inválida ou chave duplicada na configuração do vídeo.")
        values[key] = value
    return validate(values)


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, response, code, message, headers, new_url):
        return None


def check_compose(values, profile, base_env, project):
    if not project or not re.fullmatch(r"[a-z0-9][a-z0-9_-]*", project):
        raise ValueError("Informe --project-name com o mesmo nome do projeto Compose existente.")
    root = Path(__file__).resolve().parents[1]
    result = subprocess.run(["docker", "compose", "--project-name", project,
        "--env-file", str(base_env.resolve()), "--env-file", str(profile.resolve()),
        "-f", "compose.yaml", "-f", "compose.video.yaml", "config", "--format", "json"],
        cwd=root, capture_output=True, text=True, timeout=20)
    if result.returncode:
        raise ValueError("O Compose não foi validado. Confira versão >= 2.24.4, arquivos e configuração base.")
    try:
        config = json.loads(result.stdout); services = config["services"]
        web = services["web"]; actual = web["environment"]; turn = services["video_turn"]["environment"]
        expected = {"AllowedHosts": values["VIDEO_WEB_HOST"], "Realtime__PublicOrigin": "https://" + values["VIDEO_WEB_HOST"],
            "ReverseProxy__Enabled": "true", "ReverseProxy__KnownProxy": values["VIDEO_PROXY_IP"],
            "AppointmentVideo__Enabled": values["APPOINTMENT_VIDEO_ENABLED"],
            "AppointmentVideo__TurnSharedSecret": values["APPOINTMENT_VIDEO_TURN_SECRET"],
            "AppointmentVideo__TurnUrls__0": "turn:" + values["VIDEO_TURN_HOST"] + ":3478?transport=udp",
            "AppointmentVideo__TurnUrls__1": "turn:" + values["VIDEO_TURN_HOST"] + ":3478?transport=tcp",
            "ASPNETCORE_ENVIRONMENT": "Production"}
        valid = all(str(actual.get(key, "")) == value for key, value in expected.items())
        valid &= not bool(web.get("ports"))
        valid &= services["video_proxy"]["networks"]["video_proxy"]["ipv4_address"] == values["VIDEO_PROXY_IP"]
        valid &= config["networks"]["video_proxy"]["ipam"]["config"][0]["subnet"] == values["VIDEO_PROXY_SUBNET"]
        valid &= all(turn.get(key) == values[key] for key in ("VIDEO_TURN_HOST", "VIDEO_TURN_PUBLIC_IP", "APPOINTMENT_VIDEO_TURN_SECRET"))
        if not valid:
            raise ValueError("O Compose efetivo difere do perfil. Revise variáveis exportadas e sobreposições antes de iniciar serviços.")
    except (KeyError, TypeError, json.JSONDecodeError):
        raise ValueError("Não foi possível confirmar a configuração efetiva do perfil Compose.") from None
    print("Compose efetivo, proxy, segredo e estado do vídeo: OK (sem exibir valores protegidos).")


def check_network(values):
    for key in ("VIDEO_WEB_HOST", "VIDEO_TURN_HOST"):
        answers = socket.getaddrinfo(values[key], None, socket.AF_UNSPEC, socket.SOCK_STREAM)
        ipv4 = {entry[4][0] for entry in answers if entry[0] == socket.AF_INET}
        if ipv4 != {values["VIDEO_TURN_PUBLIC_IP"]} or any(entry[0] == socket.AF_INET6 for entry in answers):
            raise ValueError("Este perfil exige DNS IPv4 direto para o IP público informado, sem proxy/CDN ou AAAA.")
    print("DNS IPv4: OK")
    origin = "https://" + values["VIDEO_WEB_HOST"]
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect(),
        urllib.request.HTTPSHandler(context=ssl.create_default_context()))
    with opener.open(origin + "/health/ready", timeout=5) as response:
        if response.status != 200:
            raise ValueError("A aplicação ainda não está pronta por HTTPS.")
    print("HTTPS e prontidão: OK")
    try:
        opener.open(urllib.request.Request(origin + "/api/video/hub/negotiate?negotiateVersion=1", data=b"", headers={"Origin": origin}), timeout=5)
    except urllib.error.HTTPError as error:
        if error.code != 401:
            raise ValueError("O endpoint de vídeo não respondeu com a proteção esperada.") from error
    else:
        raise ValueError("O endpoint de vídeo não exigiu autenticação.")
    print("Proteção da sinalização: OK")
    probe(values["VIDEO_TURN_HOST"], 3478, values["APPOINTMENT_VIDEO_TURN_SECRET"], values["VIDEO_TURN_PUBLIC_IP"])
    print("TURN UDP autenticado e liberação do relay: OK")
    print("O teste de câmera/áudio entre duas redes ainda precisa ser feito no navegador.")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    create = commands.add_parser("prepare", help="Criar configuração privada, com vídeo desligado.")
    create.add_argument("--web-host", required=True); create.add_argument("--turn-host", required=True)
    create.add_argument("--public-ip", required=True); create.add_argument("--output", type=Path, default=Path(".env.video"))
    create.add_argument("--proxy-ip", default="172.30.43.2"); create.add_argument("--proxy-subnet", default="172.30.43.0/24")
    check = commands.add_parser("check", help="Validar configuração; rede somente com --network.")
    check.add_argument("--env-file", type=Path, default=Path(".env.video")); check.add_argument("--network", action="store_true")
    check.add_argument("--compose", action="store_true"); check.add_argument("--base-env", type=Path, default=Path(".env"))
    check.add_argument("--project-name")
    args = parser.parse_args(argv)
    try:
        if args.command == "prepare":
            prepare(args.output, args.web_host, args.turn_host, args.public_ip, args.proxy_ip, args.proxy_subnet)
            print(f"Configuração protegida criada em {args.output}. Vídeo permanece desativado.")
        else:
            values = read(args.env_file)
            print("Configuração local: OK (vídeo " + ("ativado" if values["APPOINTMENT_VIDEO_ENABLED"] == "true" else "desativado") + ").")
            if args.compose:
                check_compose(values, args.env_file, args.base_env, args.project_name)
            if args.network:
                check_network(values)
        return 0
    except FileExistsError:
        print("Arquivo já existe. A configuração e o segredo existentes foram preservados.", file=sys.stderr)
    except (ValueError, ProbeError) as error:
        print(str(error), file=sys.stderr)
    except (OSError, urllib.error.URLError, subprocess.TimeoutExpired):
        print("Não foi possível concluir a operação. Confira arquivo, DNS, HTTPS e conectividade.", file=sys.stderr)
    return 1


if __name__ == "__main__":
    sys.exit(main())
