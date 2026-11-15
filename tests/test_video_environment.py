import contextlib
import copy
import hashlib
import hmac
import io
import json
import os
from pathlib import Path
import socket
import struct
import sys
import tempfile
import threading
from types import SimpleNamespace
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import video_environment as environment
import turn_probe as turn


class VideoEnvironmentTests(unittest.TestCase):
    def config(self, path):
        return environment.prepare(path, "office.example.com", "turn.example.com", "8.8.8.8")

    def test_preparation_protects_secrets_preserves_existing_files_and_defaults_off(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "profile.env"
            values = self.config(path)
            self.assertEqual("false", values["APPOINTMENT_VIDEO_ENABLED"])
            if os.name == "posix":
                self.assertEqual(0o600, path.stat().st_mode & 0o777)
            original = path.read_bytes()
            with self.assertRaises(FileExistsError):
                self.config(path)
            self.assertEqual(original, path.read_bytes())
            output = io.StringIO()
            with contextlib.redirect_stdout(output), patch("socket.getaddrinfo", side_effect=AssertionError("unexpected network")):
                self.assertEqual(0, environment.main(["check", "--env-file", str(path)]))
            self.assertNotIn(values["APPOINTMENT_VIDEO_TURN_SECRET"], output.getvalue())
            self.assertEqual(values, environment.read(path))
            unsupported = Path(folder) / "unsupported.env"
            with patch.object(environment.os, "name", "nt"):
                with self.assertRaises(ValueError): self.config(unsupported)
                with self.assertRaises(ValueError): environment.read(path)

    def test_validation_rejects_injection_private_public_ip_and_invalid_proxy_ranges(self):
        with tempfile.TemporaryDirectory() as folder:
            original = self.config(Path(folder) / "profile.env")
            for name, value in [("VIDEO_WEB_HOST", "office.example.com\nextra"), ("VIDEO_TURN_HOST", "https://turn.example.com"),
                ("VIDEO_WEB_HOST", "127.0.0.1"), ("VIDEO_TURN_PUBLIC_IP", "127.0.0.1"),
                ("VIDEO_PROXY_IP", "172.30.43.1"), ("VIDEO_PROXY_IP", "172.31.43.2"),
                ("VIDEO_PROXY_SUBNET", "0.0.0.0/0"), ("APPOINTMENT_VIDEO_ENABLED", "yes"),
                ("APPOINTMENT_VIDEO_TURN_SECRET", "invalid\nsecret")]:
                values = copy.copy(original); values[name] = value
                with self.subTest(name=name, value=value), self.assertRaises(ValueError):
                    environment.validate(values)

    def test_parser_rejects_exposed_files_symlinks_duplicates_and_redacts_invalid_values(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "profile.env"; values = self.config(path)
            if os.name == "posix":
                path.chmod(0o644)
                with self.assertRaises(ValueError): environment.read(path)
                path.chmod(0o600)
                alias = Path(folder) / "alias"; alias.symlink_to(path)
                with self.assertRaises(ValueError): environment.read(alias)
            original = path.read_text()
            path.write_text(original + "VIDEO_WEB_HOST=duplicate.example.com\n")
            with self.assertRaises(ValueError): environment.read(path)
            path.write_text(original.replace("8.8.8.8", values["APPOINTMENT_VIDEO_TURN_SECRET"]))
            errors = io.StringIO()
            with contextlib.redirect_stderr(errors):
                self.assertEqual(1, environment.main(["check", "--env-file", str(path)]))
            self.assertNotIn(values["APPOINTMENT_VIDEO_TURN_SECRET"], errors.getvalue())

    def test_effective_compose_check_rejects_accidental_activation_without_printing_config_or_secrets(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'profile.env'; values = self.config(path)
            actual = {"AllowedHosts": values["VIDEO_WEB_HOST"], "Realtime__PublicOrigin": "https://" + values["VIDEO_WEB_HOST"],
                "ReverseProxy__Enabled": "true", "ReverseProxy__KnownProxy": values["VIDEO_PROXY_IP"],
                "AppointmentVideo__Enabled": "true", "ASPNETCORE_ENVIRONMENT": "Production",
                "AppointmentVideo__TurnSharedSecret": values["APPOINTMENT_VIDEO_TURN_SECRET"],
                "AppointmentVideo__TurnUrls__0": "turn:" + values["VIDEO_TURN_HOST"] + ":3478?transport=udp",
                "AppointmentVideo__TurnUrls__1": "turn:" + values["VIDEO_TURN_HOST"] + ":3478?transport=tcp"}
            config = {"services": {"web": {"environment": actual}, "video_turn": {"environment": values},
                "video_proxy": {"networks": {"video_proxy": {"ipv4_address": values["VIDEO_PROXY_IP"]}}}},
                "networks": {"video_proxy": {"ipam": {"config": [{"subnet": values["VIDEO_PROXY_SUBNET"]}]}}}}
            output = io.StringIO()
            with patch("subprocess.run", return_value=SimpleNamespace(returncode=0, stdout=json.dumps(config))), contextlib.redirect_stdout(output):
                with self.assertRaises(ValueError): environment.check_compose(values, path, path, 'office-test')
            self.assertNotIn(values["APPOINTMENT_VIDEO_TURN_SECRET"], output.getvalue())


class TurnProbeTests(unittest.TestCase):
    def test_integrity_rejects_modified_payloads_and_unmatched_transactions(self):
        key = b"disposable-key"
        packet, transaction = turn.request(0x0103, [(0x0016, b"\0\x01\0\0\0\0\0\0")], key)
        _, decoded = turn.parse(packet, transaction)
        self.assertIn(0x0016, turn.integrity_attributes(packet, decoded, key))
        corrupt = bytearray(packet); corrupt[25] ^= 1
        _, decoded = turn.parse(bytes(corrupt), transaction)
        with self.assertRaises(turn.ProbeError): turn.integrity_attributes(bytes(corrupt), decoded, key)
        with self.assertRaises(turn.ProbeError): turn.parse(packet, b"x" * 12)
        with self.assertRaises(turn.ProbeError): turn.parse(packet[:-1], transaction)

    def test_udp_probe_authenticates_and_releases_an_allocation_even_when_public_ip_is_wrong(self):
        for expected, should_fail in [("203.0.113.10", False), ("203.0.113.11", True)]:
            with self.subTest(expected=expected), socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as server:
                server.bind(("127.0.0.1", 0)); server.settimeout(3)
                secret = "disposable-local-turn-secret"; realm = b"turn.test"; nonce = b"nonce"
                released = []; failures = []
                def answer(kind, attributes, transaction, key=None):
                    # Build the server response independently of the request builder.
                    body = b"".join(turn.attribute(k, v) for k, v in attributes)
                    header = struct.pack("!HHI12s", kind, len(body) + (24 if key else 0), turn.COOKIE, transaction)
                    if key: body += turn.attribute(turn.INTEGRITY, hmac.new(key, header + body, hashlib.sha1).digest())
                    return header + body
                def serve():
                    try:
                        raw, remote = server.recvfrom(65535); transaction = raw[8:20]
                        server.sendto(answer(0x0113, [(9, b"\0\0\x04\x01"), (0x0014, realm), (0x0015, nonce)], transaction), remote)
                        raw, remote = server.recvfrom(65535); transaction = raw[8:20]
                        _, attrs = turn.parse(raw, transaction)
                        username = next(value for kind, value, _ in attrs if kind == 6)
                        import base64
                        password = base64.b64encode(hmac.new(secret.encode(), username, hashlib.sha1).digest())
                        key = hashlib.md5(username + b":" + realm + b":" + password).digest()
                        self.assertIn(0x0019, turn.integrity_attributes(raw, attrs, key))
                        ip = struct.unpack("!I", socket.inet_aton("203.0.113.10"))[0] ^ turn.COOKIE
                        relay = b"\0\x01" + struct.pack("!HI", 49160 ^ (turn.COOKIE >> 16), ip)
                        server.sendto(answer(0x0103, [(0x0016, relay)], transaction, key), remote)
                        raw, remote = server.recvfrom(65535); transaction = raw[8:20]
                        method, attrs = turn.parse(raw, transaction)
                        self.assertEqual(4, method); self.assertEqual(b"\0\0\0\0", turn.integrity_attributes(raw, attrs, key)[0x000D])
                        released.append(True)
                        server.sendto(answer(0x0104, [(0x000D, b"\0\0\0\0")], transaction, key), remote)
                    except BaseException as error: failures.append(error)
                worker = threading.Thread(target=serve, daemon=True); worker.start()
                if should_fail:
                    with self.assertRaises(turn.ProbeError): turn.probe("127.0.0.1", server.getsockname()[1], secret, expected)
                else: turn.probe("127.0.0.1", server.getsockname()[1], secret, expected)
                worker.join(4)
                self.assertFalse(worker.is_alive()); self.assertFalse(failures); self.assertEqual([True], released)


if __name__ == "__main__":
    unittest.main()
