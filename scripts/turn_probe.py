"""Short authenticated IPv4 TURN allocation probe; no media or credentials are printed."""
import hashlib
import hmac
import ipaddress
import secrets
import socket
import struct
import time

COOKIE = 0x2112A442
INTEGRITY = 0x0008


class ProbeError(Exception):
    pass


def attribute(kind, value):
    return struct.pack("!HH", kind, len(value)) + value + b"\0" * (-len(value) % 4)


def request(kind, attributes, key=None):
    transaction = secrets.token_bytes(12)
    payload = b"".join(attribute(k, v) for k, v in attributes)
    header = struct.pack("!HHI12s", kind, len(payload) + (24 if key else 0), COOKIE, transaction)
    if key:
        payload += attribute(INTEGRITY, hmac.new(key, header + payload, hashlib.sha1).digest())
    return header + payload, transaction


def parse(data, transaction):
    if len(data) < 20:
        raise ProbeError("Resposta TURN incompleta.")
    kind, size, cookie, received = struct.unpack("!HHI12s", data[:20])
    if cookie != COOKIE or received != transaction or size % 4 or len(data) != size + 20:
        raise ProbeError("Resposta TURN não corresponde à solicitação.")
    attributes = []
    offset = 20
    while offset < len(data):
        if offset + 4 > len(data):
            raise ProbeError("Atributo TURN incompleto.")
        name, length = struct.unpack("!HH", data[offset:offset + 4])
        end = offset + 4 + length
        padded = end + (-length % 4)
        if end > len(data) or padded > len(data):
            raise ProbeError("Atributo TURN excede a resposta.")
        attributes.append((name, data[offset + 4:end], offset))
        offset = padded
    return kind, attributes


def integrity_attributes(data, attributes, key):
    for kind, value, offset in attributes:
        if kind != INTEGRITY:
            continue
        header = data[:2] + struct.pack("!H", offset + 24 - 20) + data[4:20]
        expected = hmac.new(key, header + data[20:offset], hashlib.sha1).digest()
        if len(value) != 20 or not hmac.compare_digest(expected, value):
            raise ProbeError("A integridade da resposta TURN não foi confirmada.")
        return {name: raw for name, raw, position in attributes if position < offset}
    raise ProbeError("Resposta TURN sem autenticação de integridade.")


def probe(host, port, shared_secret, expected_relay_ip, timeout=3):
    """Allocate, verify the advertised relay IP, then explicitly release the allocation."""
    username = f"{int(time.time()) + 60}:preflight-{secrets.token_hex(8)}".encode()
    password = hmac.new(shared_secret.encode(), username, hashlib.sha1).digest()
    import base64
    password = base64.b64encode(password)
    try:
        address = socket.getaddrinfo(host, port, socket.AF_INET, socket.SOCK_DGRAM)[0][4]
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as connection:
            connection.settimeout(timeout)
            connection.connect(address)

            def exchange(kind, attributes, key=None):
                packet, transaction = request(kind, attributes, key)
                connection.send(packet)
                response = connection.recv(65535)
                response_kind, decoded = parse(response, transaction)
                return response_kind, decoded, response

            transport = [(0x0019, b"\x11\0\0\0"), (0x0017, b"\x01\0\0\0")]
            kind, decoded, _ = exchange(0x0003, transport)
            challenge = {name: value for name, value, _ in decoded}
            error = challenge.get(0x0009, b"")
            if kind != 0x0113 or len(error) < 4 or (error[2] & 7) * 100 + error[3] != 401:
                raise ProbeError("TURN não exigiu a autenticação esperada.")
            realm, nonce = challenge.get(0x0014), challenge.get(0x0015)
            if not realm or not nonce:
                raise ProbeError("TURN não forneceu desafio de autenticação válido.")
            # TURN long-term keying and MESSAGE-INTEGRITY are defined by the protocol.
            key = hashlib.md5(username + b":" + realm + b":" + password).digest()
            identity = [(0x0006, username), (0x0014, realm), (0x0015, nonce)]
            kind, decoded, response = exchange(0x0003, transport + identity + [(0x000D, struct.pack("!I", 60))], key)
            if kind != 0x0103:
                raise ProbeError("TURN recusou a alocação autenticada. Confira o segredo e o relógio.")
            try:
                authenticated = integrity_attributes(response, decoded, key)
                relay = authenticated.get(0x0016, b"")
                if len(relay) != 8 or relay[1] != 1:
                    raise ProbeError("TURN não anunciou relay IPv4 válido.")
                ip = str(ipaddress.IPv4Address(struct.unpack("!I", relay[4:])[0] ^ COOKIE))
                if ip != expected_relay_ip:
                    raise ProbeError("O IP anunciado pelo relay difere do IP público configurado.")
            finally:
                kind, decoded, response = exchange(0x0004, identity + [(0x000D, struct.pack("!I", 0))], key)
                authenticated = integrity_attributes(response, decoded, key)
                if kind != 0x0104 or authenticated.get(0x000D) != b"\0\0\0\0":
                    raise ProbeError("Não foi possível confirmar a liberação da alocação TURN.")
    except (OSError, socket.timeout) as error:
        raise ProbeError("TURN UDP sem resposta válida. Confira DNS, porta 3478 e firewall.") from error
