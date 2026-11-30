"""Tests for the Crystal admin-socket client and the unified backend.

Uses a mock admin server that speaks exactly what Server/Utils/GmSocketService.cs speaks.
Run: python test_crystal_socket.py -v
"""
from __future__ import annotations

import hashlib
import hmac
import json
import socket
import socketserver
import struct
import threading
import unittest

from crystal_backend import CrystalBackend, GMError, SERVER_ACTIONS, UNSUPPORTED
from crystal_client import CrystalClient, GmApiUnavailable

KEY = "0123456789abcdef-test-key"


def proof(key: str, material: str) -> str:
    return hmac.new(key.encode(), material.encode(), hashlib.sha256).hexdigest().upper()


class MockAdminServer(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True

    def __init__(self, key: str):
        self.key = key
        self.calls: list[tuple[str, dict]] = []
        super().__init__(("127.0.0.1", 0), _Handler)
        self.port = self.server_address[1]
        threading.Thread(target=self.serve_forever, daemon=True).start()

    def stop(self):
        self.shutdown()
        self.server_close()


class _Handler(socketserver.BaseRequestHandler):
    def handle(self):
        server: MockAdminServer = self.server
        sock = self.request
        sock.settimeout(5)

        def read_frame():
            head = self._exact(sock, 4)
            if not head:
                return None
            size = struct.unpack("<I", head)[0]
            return json.loads(self._exact(sock, size).decode())

        def write_frame(payload):
            raw = json.dumps(payload, ensure_ascii=False).encode()
            sock.sendall(struct.pack("<I", len(raw)) + raw)

        hello = read_frame()
        if not hello or hello.get("t") != "hello":
            return
        client_nonce = hello["nonce"]
        server_nonce = "feedfacecafebeef"
        write_frame({"t": "challenge", "nonce": server_nonce,
                     "proof": proof(server.key, "S|" + client_nonce + "|" + server_nonce)})
        auth = read_frame()
        if not auth or auth.get("proof", "").lower() != proof(server.key, "C|" + client_nonce + "|" + server_nonce).lower():
            return
        write_frame({"t": "ready", "ops": ["snapshot", "catalog", "execute"]})

        while True:
            request = read_frame()
            if request is None:
                return
            op = request.get("op")
            args = request.get("args") or {}
            server.calls.append((op, args))
            try:
                data = self._dispatch(server, op, args)
                write_frame({"t": "reply", "id": request.get("id"), "ok": True, "data": data})
            except ValueError as exc:
                write_frame({"t": "reply", "id": request.get("id"), "ok": False,
                             "error": {"message": str(exc)}})

    @staticmethod
    def _exact(sock, size):
        buf = b""
        while len(buf) < size:
            chunk = sock.recv(size - len(buf))
            if not chunk:
                return None
            buf += chunk
        return buf

    def _dispatch(self, server, op, args):
        if op == "snapshot":
            return {"connected": True, "player": {"name": "测试角色", "level": 40, "hp": 120,
                                                  "mp": 60, "gold": 5000, "map_id": 3,
                                                  "map_title": "比奇省", "x": 100, "y": 200,
                                                  "bag_free": 12}}
        if op == "catalog":
            return {"items": [{"id": 1, "name": "屠龙"}], "monsters": [{"id": 2, "name": "鸡"}],
                    "maps": [{"id": 3, "name": "比奇省"}], "skills": [], "fireworks": [], "events": []}
        if op == "execute":
            action = (args.get("action") or "").lower()
            if action == "set_level" and args.get("params", {}).get("level") == 0:
                raise ValueError("level 超出范围")
            return {"message": f"已执行 {args.get('action')}", "echo": args.get("params")}
        raise ValueError("未知操作：" + str(op))


class SocketClientTest(unittest.TestCase):
    def setUp(self):
        self.server = MockAdminServer(KEY)

    def tearDown(self):
        self.server.stop()

    def test_handshake_and_snapshot(self):
        with CrystalClient("127.0.0.1", self.server.port, KEY) as client:
            data = client.snapshot()
            self.assertEqual(data["player"]["name"], "测试角色")
            self.assertEqual(data["player"]["level"], 40)

    def test_bad_key_is_rejected(self):
        with self.assertRaises(GmApiUnavailable):
            CrystalClient("127.0.0.1", self.server.port, "wrong-key-0000000000").connect()

    def test_execute_roundtrip(self):
        with CrystalClient("127.0.0.1", self.server.port, KEY) as client:
            result = client.execute("set_level", level=60)
            self.assertEqual(result["message"], "已执行 set_level")
        self.assertEqual(self.server.calls[-1][1]["params"], {"level": 60})

    def test_server_error_is_surfaced(self):
        from crystal_client import GmApiError
        with CrystalClient("127.0.0.1", self.server.port, KEY) as client:
            with self.assertRaises(GmApiError):
                client.execute("set_level", level=0)


class SocketBackendTest(unittest.TestCase):
    def setUp(self):
        self.server = MockAdminServer(KEY)
        self.backend = CrystalBackend(root=".", listen=("127.0.0.1", 0), upstream=("127.0.0.1", 1),
                                      gm_socket=("127.0.0.1", self.server.port), gm_key=KEY)

    def tearDown(self):
        self.server.stop()

    def test_snapshot_prefers_socket(self):
        snap = self.backend.refresh()
        self.assertTrue(snap["connected"])
        self.assertEqual(snap["mode"], "socket")
        self.assertEqual(snap["player"]["level"], 40)
        self.assertTrue(snap["gm_enabled"])

    def _last_execute(self):
        for op, args in reversed(self.server.calls):
            if op == "execute":
                return args
        return None

    def test_execute_uses_server_action(self):
        res = self.backend.execute("set_level", level=55)
        self.assertTrue(res["confirmed"])
        self.assertEqual(res["command"], "set_level")
        self.assertEqual(self._last_execute()["params"], {"level": 55})

    def test_catalog_is_loaded_from_server(self):
        self.backend.refresh()
        self.assertEqual(self.backend.catalogs["items"][0]["name"], "屠龙")

    def test_capabilities_unlock_server_actions(self):
        caps = self.backend.capabilities()
        self.assertTrue(caps["modes"]["socket"])
        self.assertIn("read_equipment", caps["supported"])
        self.assertNotIn("read_equipment", caps["unsupported"])
        self.assertIn("read_all_storage", caps["supported"])

    def test_read_actions_map_to_server_ops(self):
        self.backend.execute("read_all_storage")
        self.assertEqual(self._last_execute()["action"], "read_storage")

    def test_without_socket_server_action_explains_itself(self):
        plain = CrystalBackend(root=".", listen=("127.0.0.1", 0), upstream=("127.0.0.1", 1))
        with self.assertRaises(GMError) as ctx:
            plain.execute("read_equipment")          # server-only action, no chat fallback
        self.assertIn("StartGMService", str(ctx.exception))

    def test_chat_fallback_still_works_without_socket(self):
        plain = CrystalBackend(root=".", listen=("127.0.0.1", 0), upstream=("127.0.0.1", 1))
        with self.assertRaises(GMError) as ctx:
            plain.execute("set_level", level=10)     # falls back to @LEVEL via the proxy
        self.assertIn("代理", str(ctx.exception))

    def test_server_action_registry_is_sane(self):
        SAMPLE_PARAMS = {"level": 3, "amount": 5, "name": "x", "map": "m", "message": "hi",
                         "x": 1, "y": 2, "multiplier": 2, "items": [{"name": "x"}],
                         "mode": 1, "range": 3, "ms": 100, "value": 1}
        self.assertGreaterEqual(len(SERVER_ACTIONS), 15)
        for name, (builder, hint) in SERVER_ACTIONS.items():
            with self.subTest(action=name):
                self.assertTrue(hint)
                op, args = builder(SAMPLE_PARAMS)
                self.assertIsInstance(op, str)
                self.assertIsInstance(args, dict)


if __name__ == "__main__":
    unittest.main(verbosity=2)
