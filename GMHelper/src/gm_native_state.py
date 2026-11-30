'''Bounded readers for the verified 3.11.01 GM records.'''

from __future__ import annotations
import struct

def _pointer(value):
    if type(value) is int:
        if 65536 <= value <= 2147483647:
            if value & 3:
                raise OSError('原版数据指针尚未确认')
    return value

def read_weight_table(memory, address):
    header = memory.read(address, 16)
    total, first, last, capacity = struct.unpack('<4I', header)
    if first == last == capacity == 0:
        return {'verified': True, 'initialized': False, 'weights': None}
    _pointer(first)
    if last < first or capacity < last or (last - first) % 12 or last - first > 1536:
        raise OSError('极品点数权重表范围未确认')
    raw = memory.read(first, last - first)
    entries = {}
    for offset in range(0, len(raw), 12):
        value, index, token = struct.unpack_from('<3I', raw, offset)
        if token:
            if 1 <= index <= 8:
                if index in entries:
                    raise OSError('极品点数权重包含未知或重复档位')
            entries[index] = value
    if not entries:
        if total == 0:
            if memory.read(address, 16) != header or memory.read(first, len(raw)) != raw:
                raise OSError('读取过程中极品点数权重发生变化')
            return {'verified': True, 'initialized': False, 'weights': None}
    if set(entries) != set(range(1, 9)) or sum(entries.values()) != total:
        raise OSError('极品点数权重总数尚未确认')
    if memory.read(address, 16) != header or memory.read(first, len(raw)) != raw:
        raise OSError('读取过程中极品点数权重发生变化')
    return {'verified': True, 'initialized': True, 'weights': [entries[i] for i in range(1, 9)]}

def read_point_weights(memory, server_base, hero, scope):
    if scope not in ('world', 'scene'):
        raise ValueError('权重范围无效')
    if scope == 'world':
        world = _pointer(memory.u32(server_base + 1894916))
        result = read_weight_table(memory, world + 360)
        if memory.u32(server_base + 1894916) != world:
            raise OSError('世界正在切换')
    else:
        from game_navigation import resolve_server_scene
        scene = resolve_server_scene(memory, server_base, hero)
        result = read_weight_table(memory, scene + 376)
        if resolve_server_scene(memory, server_base, hero) != scene:
            raise OSError('场景正在切换')
    if scope == 'world':
        return {**result, 'scope': scope, 'record_ptr': world}
    return {'scope': None, 'record_ptr': scene}

def read_online_shop(memory, server_base):
    flag_address = server_base + 1961676
    flag = memory.u32(flag_address)
    if not flag & 1:
        return {'verified': True, 'initialized': False, 'items': [], 'mode': memory.u32(server_base + 1960804)}
    manager = server_base + 1961696
    header = memory.read(manager + 12, 8)
    head, count = struct.unpack('<2I', header)
    _pointer(head)
    if count > 4096:
        raise OSError('商城条目数量超出读取范围')
    sentinel = memory.read(head, 8)
    node = struct.unpack_from('<I', sentinel)[0]
    rows, records, ids, previous = [], [], set(), head
    while node != head:
        _pointer(node)
        if len(records) >= count:
            raise OSError('商城列表正在变化')
        raw = memory.read(node, 16)
        following, predecessor, item_id, value = struct.unpack('<4I', raw)
        if predecessor == previous and item_id not in ids:
            if not 1 <= item_id <= 65535:
                raise OSError('商城条目链路未确认')
        ids.add(item_id)
        records.append((node, raw))
        rows.append({'item_id': item_id, 'value': value})
        previous, node = node, following
    if len(rows) != count or struct.unpack_from('<I', sentinel, 4)[0] != previous:
        raise OSError('商城条目计数未确认')
    if memory.u32(flag_address) == flag and memory.read(manager + 12, 8) == header and memory.read(head, 8) == sentinel:
        if any((memory.read(address, len(raw)) != raw for address, raw in records)):
            raise OSError('读取过程中商城列表发生变化')
    return {'verified': True, 'initialized': True, 'items': rows, 'mode': memory.u32(server_base + 1960804)}

APPEARANCE_FIELDS = {'wing': (17233, 1), 'weapon': (17264, 4), 'hair': (17232, 1), 'clothes': (17260, 4)}

def read_appearance(memory, hero):
    return {key: int.from_bytes(memory.read(hero + offset, size), 'little') for key, (offset, size) in APPEARANCE_FIELDS.items()}

# WARNING: Decompyle incomplete
