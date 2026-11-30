"""Crystal (Legend of Mir 2) client/server wire format.

Frame:  <u16 length><i16 packet id><body>        length counts the 4-byte header
String: LEB128 length (bytes) followed by UTF-8  (.NET BinaryWriter.Write(string))

Verified against the local Crystal source:
  Shared/Packet.cs:17-22          framing
  Shared/Enums.cs:1717            ClientPacketIds (implicit, from 0)
  Shared/Enums.cs (ServerPacketIds, implicit, from 0)
"""
from __future__ import annotations

import struct
from dataclasses import dataclass, field

MAX_FRAME = 1 << 20

# ClientPacketIds — Shared/Enums.cs:1717 (implicit values, first member is 0)
C_CLIENT_VERSION = 0
C_KEEP_ALIVE = 2
C_LOGIN = 5
C_START_GAME = 8
C_CHAT = 13

# ServerPacketIds — Shared/Enums.cs (implicit values, first member Connected = 0)
S_CLIENT_VERSION = 1
S_LOGIN_SUCCESS = 9
S_START_GAME = 14
S_CHAT = 30
S_OBJECT_GOLD = 65
S_HEALTH_CHANGED = 77
S_LEVEL_CHANGED = 87
S_MAP_CHANGED = 98


class WireError(Exception):
    """Malformed frame or packet body."""


def encode_str(text: str) -> bytes:
    raw = text.encode("utf-8")
    size = len(raw)
    prefix = bytearray()
    while True:
        if size < 0x80:
            prefix.append(size)
            break
        prefix.append((size & 0x7F) | 0x80)
        size >>= 7
    return bytes(prefix) + raw


class Reader:
    """Minimal binary reader matching System.IO.BinaryReader on the wire."""

    __slots__ = ("data", "pos")

    def __init__(self, data: bytes, pos: int = 0):
        self.data = data
        self.pos = pos

    def _take(self, size: int) -> bytes:
        end = self.pos + size
        if size < 0 or end > len(self.data):
            raise WireError("packet body is too short")
        chunk = self.data[self.pos:end]
        self.pos = end
        return chunk

    def u8(self) -> int:
        return self._take(1)[0]

    def i16(self) -> int:
        return struct.unpack("<h", self._take(2))[0]

    def u16(self) -> int:
        return struct.unpack("<H", self._take(2))[0]

    def i32(self) -> int:
        return struct.unpack("<i", self._take(4))[0]

    def u32(self) -> int:
        return struct.unpack("<I", self._take(4))[0]

    def i64(self) -> int:
        return struct.unpack("<q", self._take(8))[0]

    def string(self) -> str:
        size = 0
        shift = 0
        while True:
            byte = self.u8()
            size |= (byte & 0x7F) << shift
            if not byte & 0x80:
                break
            shift += 7
            if shift > 28:
                raise WireError("string length prefix is invalid")
        return self._take(size).decode("utf-8", "replace")


def frame(packet_id: int, body: bytes = b"") -> bytes:
    total = 4 + len(body)
    if total > MAX_FRAME:
        raise WireError(f"frame too large: {total}")
    return struct.pack("<Hh", total, packet_id) + body


def chat_frame(message: str) -> bytes:
    """ClientPackets.Chat { string Message; int LinkedItems.Count }"""
    return frame(C_CHAT, encode_str(message) + struct.pack("<i", 0))


def split_frames(buffer: bytearray):
    """Yield (packet_id, raw_frame, body) for every complete frame; keep the rest."""
    while True:
        if len(buffer) < 4:
            return
        length, packet_id = struct.unpack_from("<Hh", buffer)
        if length < 4 or length > MAX_FRAME:
            raise WireError(f"invalid frame length {length}")
        if len(buffer) < length:
            return
        raw = bytes(buffer[:length])
        body = raw[4:]
        del buffer[:length]
        yield packet_id, raw, body


@dataclass
class ProxyState:
    """Everything the panel knows about the live session, filled from server packets."""

    stage: str = "idle"          # idle | login | select | game
    connected: bool = False
    map_id: int | None = None
    map_title: str = ""
    x: int | None = None
    y: int | None = None
    hp: int | None = None
    mp: int | None = None
    level: int | None = None
    exp: int = 0
    max_exp: int = 0
    gold: int | None = None
    gm_enabled: bool | None = None
    gm_checked_at: float = 0.0
    chats: list = field(default_factory=list)
    updated_at: float = 0.0

    def reset(self) -> None:
        self.stage = "idle"
        self.connected = False
        self.map_id = self.x = self.y = None
        self.hp = self.mp = self.level = self.gold = None
        self.exp = self.max_exp = 0
        self.map_title = ""
        self.gm_enabled = None
        self.chats.clear()


def parse_server_packet(packet_id: int, body: bytes, state: ProxyState) -> str | None:
    """Update state from a server packet; return a short event name when notable."""
    try:
        if packet_id == S_CLIENT_VERSION:
            state.stage = "login"
            return "client_version"
        if packet_id == S_LOGIN_SUCCESS:
            state.stage = "select"
            return "login_success"
        if packet_id == S_START_GAME:
            reader = Reader(body)
            result = reader.u8()
            return f"start_game:{result}"
        if packet_id == S_CHAT:
            reader = Reader(body)
            state.chats.append(reader.string())
            del state.chats[:-40]
            return "chat"
        if packet_id == S_MAP_CHANGED:
            reader = Reader(body)
            state.map_id = reader.i32()
            reader.string()                       # FileName
            state.map_title = reader.string()
            reader.u16()                          # MiniMap
            reader.u16()                          # BigMap
            reader.u8()                           # Lights
            state.x = reader.i32()
            state.y = reader.i32()
            state.stage = "game"
            return "map_changed"
        if packet_id == S_HEALTH_CHANGED:
            reader = Reader(body)
            state.hp = reader.i32()
            state.mp = reader.i32()
            return None
        if packet_id == S_LEVEL_CHANGED:
            reader = Reader(body)
            state.level = reader.u16()
            state.exp = reader.i64()
            state.max_exp = reader.i64()
            return None
        if packet_id == S_OBJECT_GOLD:
            reader = Reader(body)
            reader.u32()                          # ObjectID
            state.gold = reader.u32()
            return None
    except WireError:
        return None
    return None
