"""Client for the Crystal server-side GM admin socket (Server/Utils/GmSocketService.cs).

Wire: [u32 LE length][UTF-8 JSON], HMAC-SHA256 challenge/response handshake.
Mirrors the C# implementation exactly, including the "S|"/"C|" proof prefixes.
"""
from __future__ import annotations

import hashlib
import hmac
import itertools
import json
import socket
import struct
import threading

MAX_FRAME = 1 << 20


class GmApiError(Exception):
    """The server refused the call (message is user-facing)."""


class GmApiUnavailable(Exception):
    """Transport/handshake failure: the admin socket is not usable."""


class CrystalClient:
    def __init__(self, host: str = "127.0.0.1", port: int = 6850, key: str = "", timeout: float = 25.0):
        if len(key.encode("utf-8")) < 16:
            raise GmApiUnavailable("GMServiceKey 至少 16 字节")
        self.host = host
        self.port = port
        self._key = key.encode("utf-8")
        self._timeout = timeout
        self._ids = itertools.count(1)
        self._lock = threading.Lock()
        self._sock: socket.socket | None = None
        self.server_info: dict = {}

    # ---------------------------------------------------------------- transport
    def connect(self) -> "CrystalClient":
        try:
            sock = socket.create_connection((self.host, self.port), timeout=self._timeout)
        except OSError as exc:
            raise GmApiUnavailable(f"无法连接服务端管理接口 {self.host}:{self.port}：{exc}")
        sock.settimeout(self._timeout)
        sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        self._sock = sock
        try:
            self._handshake()
        except Exception:
            self.close()
            raise
        return self

    def close(self) -> None:
        if self._sock is not None:
            try:
                self._sock.close()
            except OSError:
                pass
            self._sock = None

    def __enter__(self):
        return self.connect()

    def __exit__(self, *exc):
        self.close()

    def _send(self, payload: dict) -> None:
        raw = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        if len(raw) > MAX_FRAME:
            raise GmApiError("请求过大")
        self._sock.sendall(struct.pack("<I", len(raw)) + raw)

    def _recv(self) -> dict:
        header = self._read_exact(4)
        length = struct.unpack("<I", header)[0]
        if length == 0 or length > MAX_FRAME:
            raise GmApiUnavailable(f"服务端帧长度异常：{length}")
        return json.loads(self._read_exact(length).decode("utf-8"))

    def _read_exact(self, size: int) -> bytes:
        chunks = bytearray()
        while len(chunks) < size:
            chunk = self._sock.recv(size - len(chunks))
            if not chunk:
                raise GmApiUnavailable("服务端关闭了连接")
            chunks.extend(chunk)
        return bytes(chunks)

    def _proof(self, material: str) -> str:
        # C# uses Convert.ToHexString (uppercase); keep both sides identical.
        return hmac.new(self._key, material.encode("utf-8"), hashlib.sha256).hexdigest().upper()

    def _handshake(self) -> None:
        client_nonce = hashlib.sha256(str(id(self)).encode()).hexdigest()[:32]
        self._send({"t": "hello", "v": 1, "client": "crystal-gm-panel", "nonce": client_nonce})

        challenge = self._recv()
        if challenge.get("t") != "challenge":
            raise GmApiUnavailable(f"握手失败：{challenge}")
        server_nonce = challenge.get("nonce") or ""
        expected = self._proof("S|" + client_nonce + "|" + server_nonce)
        if not hmac.compare_digest(expected.upper(), str(challenge.get("proof", "")).upper()):
            raise GmApiUnavailable("服务端校验失败：GMServiceKey 不匹配")

        self._send({"t": "auth", "proof": self._proof("C|" + client_nonce + "|" + server_nonce)})
        ready = self._recv()
        if ready.get("t") != "ready":
            raise GmApiUnavailable(f"认证被拒绝：{ready}")
        self.server_info = ready

    # ------------------------------------------------------------------- calls
    def call(self, op: str, **args):
        with self._lock:
            if self._sock is None:
                raise GmApiUnavailable("尚未连接管理接口")
            call_id = next(self._ids)
            self._send({"id": call_id, "op": op, "args": args})
            while True:
                reply = self._recv()
                if reply.get("t") != "reply" or reply.get("id") != call_id:
                    continue
                if not reply.get("ok"):
                    raise GmApiError((reply.get("error") or {}).get("message") or "服务端返回失败")
                return reply.get("data")

    def snapshot(self, player: str | None = None) -> dict:
        return self.call("snapshot", **({"player": player} if player else {}))

    def catalog(self) -> dict:
        return self.call("catalog")

    def execute(self, action: str, **params) -> dict:
        return self.call("execute", action=action, params=params)
