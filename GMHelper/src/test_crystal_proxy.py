"""End-to-end test for the Crystal proxy using a fake server and fake client.

Run:  python test_crystal_proxy.py -v
"""
from __future__ import annotations

import socket
import struct
import sys
import threading
import time
import unittest

import crystal_wire as wire
from crystal_proxy import CrystalProxy, ProxyError


def free_port() -> int:
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


class FakeServer:
    """Minimal Crystal server: records client frames, replays a canned session."""

    def __init__(self):
        self.port = free_port()
        self.received: list[tuple[int, bytes]] = []
        self._sock = socket.socket()
        self._sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self._sock.bind(("127.0.0.1", self.port))
        self._sock.listen(1)
        self._conn: socket.socket | None = None
        self._thread = threading.Thread(target=self._run, daemon=True)
        self._thread.start()

    def _run(self):
        conn, _ = self._sock.accept()
        conn.settimeout(0.1)
        self._conn = conn
        buffer = bytearray()
        while True:
            try:
                chunk = conn.recv(65536)
            except socket.timeout:
                continue
            except OSError:
                return
            if not chunk:
                return
            buffer.extend(chunk)
            for packet_id, _raw, body in wire.split_frames(buffer):
                self.received.append((packet_id, body))

    def send(self, packet_id: int, body: bytes):
        assert self._conn is not None
        self._conn.sendall(wire.frame(packet_id, body))

    def chats(self) -> list[str]:
        out = []
        for packet_id, body in list(self.received):
            if packet_id == wire.C_CHAT:
                out.append(wire.Reader(body).string())
        return out

    def close(self):
        for sock in (self._conn, self._sock):
            if sock is None:
                continue
            try:
                sock.close()
            except OSError:
                pass


def wait_for(predicate, timeout=5.0, interval=0.02):
    deadline = time.time() + timeout
    while time.time() < deadline:
        if predicate():
            return True
        time.sleep(interval)
    return False


class ProxyTest(unittest.TestCase):
    def setUp(self):
        self.server = FakeServer()
        self.proxy_port = free_port()
        self.proxy = CrystalProxy(listen=("127.0.0.1", self.proxy_port),
                                  upstream=("127.0.0.1", self.server.port),
                                  gm_password="secret-gm")
        self.proxy.start()
        self.client = socket.create_connection(("127.0.0.1", self.proxy_port), timeout=5)
        self.client.settimeout(0.1)
        self.client_buffer = bytearray()
        self.client_frames: list[int] = []
        self._client_thread = threading.Thread(target=self._drain_client, daemon=True)
        self._client_thread.start()
        self.assertIsNotNone(self.server._conn or wait_for(lambda: self.server._conn is not None))

    def tearDown(self):
        for sock in (self.client,):
            try:
                sock.close()
            except OSError:
                pass
        self.proxy.stop()
        self.server.close()

    def _drain_client(self):
        while True:
            try:
                chunk = self.client.recv(65536)
            except socket.timeout:
                continue
            except OSError:
                return
            if not chunk:
                return
            self.client_buffer.extend(chunk)
            for packet_id, _raw, _body in wire.split_frames(self.client_buffer):
                self.client_frames.append(packet_id)

    def _enter_game(self):
        self.server.send(wire.S_CLIENT_VERSION, b"\x01")
        self.server.send(wire.S_LOGIN_SUCCESS, struct.pack("<i", 0))
        self.server.send(wire.S_START_GAME, struct.pack("<Bi", 1, 1024))
        body = struct.pack("<i", 3) + wire.encode_str("0.map") + wire.encode_str("比奇省")
        body += struct.pack("<HHB", 0, 0, 0) + struct.pack("<ii", 120, 340) + struct.pack("<BBHH", 0, 0, 0, 0)
        self.server.send(wire.S_MAP_CHANGED, body)
        self.assertTrue(wait_for(lambda: self.proxy.status()["stage"] == "game"),
                        f"stage not game: {self.proxy.status()}")

    def test_forwards_client_frames_byte_exact(self):
        payload = wire.frame(wire.C_CLIENT_VERSION, struct.pack("<i", 4) + b"\xaa\xbb\xcc\xdd")
        self.client.sendall(payload)
        self.assertTrue(wait_for(lambda: len(self.server.received) == 1))
        packet_id, body = self.server.received[0]
        self.assertEqual(packet_id, wire.C_CLIENT_VERSION)
        self.assertEqual(body, struct.pack("<i", 4) + b"\xaa\xbb\xcc\xdd")

    def test_split_frame_is_reassembled(self):
        frame = wire.frame(wire.C_KEEP_ALIVE, struct.pack("<q", 42))
        self.client.sendall(frame[:3])
        time.sleep(0.15)
        self.client.sendall(frame[3:])
        self.assertTrue(wait_for(lambda: len(self.server.received) == 1))
        self.assertEqual(self.server.received[0][1], struct.pack("<q", 42))

    def test_state_tracks_map_and_stats(self):
        self._enter_game()
        self.server.send(wire.S_HEALTH_CHANGED, struct.pack("<ii", 88, 44))
        self.server.send(wire.S_LEVEL_CHANGED, struct.pack("<Hqq", 33, 1200, 5000))
        self.server.send(wire.S_OBJECT_GOLD, struct.pack("<IIii", 1, 7777, 10, 20))
        self.assertTrue(wait_for(lambda: self.proxy.status()["level"] == 33))
        status = self.proxy.status()
        self.assertEqual(status["hp"], 88)
        self.assertEqual(status["mp"], 44)
        self.assertEqual(status["gold"], 7777)
        self.assertEqual(status["map_title"], "比奇省")
        self.assertEqual(status["x"], 120)
        self.assertEqual(status["y"], 340)

    def test_auto_gm_login_injects_login_and_password(self):
        self._enter_game()
        self.assertTrue(wait_for(lambda: "@LOGIN" in self.server.chats()),
                        f"chats: {self.server.chats()}")
        self.assertTrue(wait_for(lambda: "secret-gm" in self.server.chats()))
        self.assertTrue(wait_for(lambda: self.proxy.status()["gm_enabled"] is True, timeout=6))

    def test_inject_chat_before_game_is_refused(self):
        with self.assertRaises(ProxyError):
            self.proxy.inject_chat("@LEVEL 10")

    def test_manual_inject_reaches_server(self):
        self._enter_game()
        self.proxy.inject_chat("@LEVEL 60")
        self.assertTrue(wait_for(lambda: "@LEVEL 60" in self.server.chats()))


if __name__ == "__main__":
    unittest.main(verbosity=2)
