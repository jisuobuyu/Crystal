"""Transparent Crystal proxy: forward client<->server traffic and inject GM chat frames.

Why a proxy instead of a fake client: injected C.Chat frames travel inside the
player's *own* session, so GM commands act on the character the player is
actually playing, and the game client keeps running normally.

The game client must be pointed at this listener (Client Settings [Network]
IPAddress/Port) instead of the real server.
"""
from __future__ import annotations

import logging
import socket
import threading
import time

import crystal_wire as wire

log = logging.getLogger("crystal.proxy")

READ_TIMEOUT = 0.1
RECV_SIZE = 65536


class ProxyError(Exception):
    """Proxy is not able to accept commands right now."""


class _Session:
    def __init__(self, client: socket.socket, server: socket.socket, address):
        self.client = client
        self.server = server
        self.address = address
        self.alive = True


class CrystalProxy:
    def __init__(self, listen=("127.0.0.1", 7500), upstream=("127.0.0.1", 7000),
                 gm_password: str | None = None, on_event=None):
        self.listen = listen
        self.upstream = upstream
        self.gm_password = gm_password
        self.on_event = on_event

        self.state = wire.ProxyState()
        self._lock = threading.Lock()
        self._send_lock = threading.Lock()   # frame-atomic writes to the upstream socket
        self._session: _Session | None = None
        self._listener: socket.socket | None = None
        self._running = False
        self._threads: list[threading.Thread] = []
        self._gm_sent_at = 0.0
        self._gm_attempts = 0

    # ---------------------------------------------------------------- lifecycle
    def start(self) -> None:
        if self._running:
            return
        listener = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        listener.bind(self.listen)
        listener.listen(4)
        listener.settimeout(READ_TIMEOUT)
        self._listener = listener
        self._running = True
        thread = threading.Thread(target=self._accept_loop, name="proxy-accept", daemon=True)
        thread.start()
        log.info("代理已启动：%s -> %s", self._fmt(self.listen), self._fmt(self.upstream))

    def stop(self) -> None:
        self._running = False
        if self._listener is not None:
            try:
                self._listener.close()
            except OSError:
                pass
            self._listener = None
        with self._lock:
            session = self._session
            self._session = None
        if session is not None:
            self._close(session)
        self.state.reset()
        log.info("代理已停止")

    def _close(self, session: _Session) -> None:
        session.alive = False
        for sock in (session.client, session.server):
            try:
                sock.close()
            except OSError:
                pass

    @staticmethod
    def _fmt(address) -> str:
        return f"{address[0]}:{address[1]}"

    # ------------------------------------------------------------------ accept
    def _accept_loop(self) -> None:
        while self._running:
            try:
                client, address = self._listener.accept()
            except socket.timeout:
                continue
            except OSError:
                break
            try:
                server = socket.create_connection(self.upstream, timeout=5)
            except OSError as exc:
                log.warning("连接上游服务器失败：%s", exc)
                try:
                    client.close()
                except OSError:
                    pass
                continue

            for sock in (client, server):
                sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                sock.settimeout(READ_TIMEOUT)

            with self._lock:
                previous = self._session
                self._session = _Session(client, server, address)
                self.state.reset()
                self.state.connected = True
                self._gm_sent_at = 0.0
                session = self._session
            if previous is not None:
                self._close(previous)

            log.info("游戏客户端已接入：%s", self._fmt(address))
            self._emit("client_connected", address=self._fmt(address))
            for target, name in ((self._pump_client, "proxy-up"), (self._pump_server, "proxy-down")):
                thread = threading.Thread(target=target, args=(session,), name=name, daemon=True)
                thread.start()

    # ------------------------------------------------------------------ pumps
    def _pump_client(self, session: _Session) -> None:
        buffer = bytearray()
        while self._running and session.alive:
            try:
                chunk = session.client.recv(RECV_SIZE)
            except socket.timeout:
                continue
            except OSError:
                break
            if not chunk:
                break
            buffer.extend(chunk)
            try:
                for _packet_id, raw, _body in wire.split_frames(buffer):
                    with self._send_lock:
                        session.server.sendall(raw)
            except wire.WireError as exc:
                log.warning("客户端帧异常：%s", exc)
                break
            self._touch()
        self._end(session, "客户端断开")

    def _pump_server(self, session: _Session) -> None:
        buffer = bytearray()
        while self._running and session.alive:
            try:
                chunk = session.server.recv(RECV_SIZE)
            except socket.timeout:
                continue
            except OSError:
                break
            if not chunk:
                break
            buffer.extend(chunk)
            try:
                for packet_id, raw, body in wire.split_frames(buffer):
                    session.client.sendall(raw)
                    event = wire.parse_server_packet(packet_id, body, self.state)
                    if event:
                        self._after_server_event(session, event, body)
            except wire.WireError as exc:
                log.warning("服务端帧异常：%s", exc)
                break
            self._touch()
        self._end(session, "服务端断开")

    def _end(self, session: _Session, reason: str) -> None:
        if not session.alive:
            return
        session.alive = False
        with self._lock:
            if self._session is session:
                self._session = None
                self.state.connected = False
        self._close(session)
        log.info("%s，代理连接结束", reason)
        self._emit("client_disconnected", reason=reason)

    # --------------------------------------------------------------- injection
    def inject_chat(self, text: str) -> None:
        """Write one C.Chat frame between client frames (frame-atomic under the send lock)."""
        if not text:
            raise ProxyError("指令为空")
        with self._lock:
            session = self._session
            stage = self.state.stage
        if session is None:
            raise ProxyError("游戏客户端尚未接入代理，请先启动游戏并连接")
        if stage != "game":
            raise ProxyError("角色尚未进入游戏画面，无法发送指令")
        try:
            with self._send_lock:
                if not session.alive:
                    raise ProxyError("会话已断开")
                session.server.sendall(wire.chat_frame(text))
        except OSError as exc:
            raise ProxyError(f"写入游戏连接失败：{exc}")
        log.info("注入指令：%s", text)

    def _after_server_event(self, session: _Session, event: str, body: bytes) -> None:
        if event == "map_changed":
            self._emit("entered_game")
            self._auto_gm_login()
        elif event == "chat":
            text = self.state.chats[-1] if self.state.chats else ""
            lowered = text.lower()
            if any(token in lowered for token in ("password", "密码")) or "密码" in text:
                if self.state.gm_enabled is None:
                    self.state.gm_enabled = False
                    log.warning("GM 授权疑似失败：%s", text)
            self._emit("chat", text=text)
        elif event == "login_success":
            self.state.gm_enabled = None

    def _auto_gm_login(self) -> None:
        if not self.gm_password or self._gm_sent_at:
            return
        with self._lock:
            self._gm_sent_at = time.monotonic()
            self._gm_attempts += 1
            self.state.gm_enabled = True          # optimistic: a failure chat flips it back
            self.state.gm_checked_at = self._gm_sent_at
        try:
            self.inject_chat("@LOGIN")
            self.inject_chat(self.gm_password)
        except ProxyError as exc:
            log.warning("自动 GM 登录失败：%s", exc)
            return
        log.info("已注入 @LOGIN 与口令")
        self._emit("gm_login_sent")

    # ------------------------------------------------------------------ status
    def status(self) -> dict:
        with self._lock:
            state = self.state
            session = self._session
            return {
                "listening": self._running,
                "listen": self._fmt(self.listen),
                "upstream": self._fmt(self.upstream),
                "client": self._fmt(session.address) if session else None,
                "stage": state.stage,
                "connected": bool(session) and state.connected,
                "gm_enabled": state.gm_enabled,
                "map_id": state.map_id,
                "map_title": state.map_title,
                "x": state.x,
                "y": state.y,
                "hp": state.hp,
                "mp": state.mp,
                "level": state.level,
                "exp": state.exp,
                "max_exp": state.max_exp,
                "gold": state.gold,
                "chats": list(state.chats[-8:]),
            }

    def _touch(self) -> None:
        self.state.updated_at = time.monotonic()

    def _emit(self, name: str, **payload) -> None:
        if self.on_event:
            try:
                self.on_event(name, payload)
            except Exception:
                log.debug("事件回调失败", exc_info=True)
