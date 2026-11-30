"""Read-only navigation data for the verified BackMir 3.11.01 client.

Native calls listed here must run on the client's UI thread. This module only
reads memory, and never invokes a native function or changes game state.
"""

from __future__ import annotations
from collections import OrderedDict
import struct
CLIENT_PROFILE = {'self_player_global_rva': 3707488, 'scene_global_rva': 8992332, 'map_manager_global_rva': 3707492, 'data_center_global_rva': 3707480, 'set_attack_target_rva': 678768, 'set_magic_target_rva': 678864, 'attack_monster_rva': 1526672, 'stop_targets_rva': 1587120, 'set_destination_rva': 1039920, 'has_destination_rva': 1303776, 'auto_path_update_rva': 1561456, 'move_destination_rva': 656288, 'can_through_rva': 1272720, 'is_moving_rva': 655696, 'is_locked_rva': 1587888, 'can_move_rva': 1533728, 'get_x_rva': 1603184, 'get_y_rva': 568976, 'get_master_id_rva': 678048, 'find_object_rva': 1970496, 'find_object_return_adjust': -40, 'scene_objects_offset': 72, 'scene_object_count_offset': 76, 'object_id_offset': 44, 'object_type_offset': 84, 'object_status_offset': 96, 'monster_owner_id_offset': 636, 'monster_owner_name_offset': 472, 'dead_statuses': (12, 13, 14), 'directions': ((0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1))}

class TileGrid:
    '''Lazy static tile flags; rectangles are cached, never read per-cell by default.'''

    def __init__(self, navigation):
        self.navigation = navigation

    def read_rect(self, minx, miny, maxx, maxy):
        return self.navigation.read_rect(minx, miny, maxx, maxy)

    def is_blocked(self, x, y):
        meta = self.navigation._map_metadata()
        if 0 <= x < meta['width']:
            if 0 <= y:
                if not y < meta['height']:
                    return True
                    x
                    return True
        return (x, y) in self.read_rect(x, y, x, y)

    def __contains__(self, coordinate):
        return self.is_blocked(*coordinate)


class GameNavigation:
    """Bounded reads of current scene objects and map rectangles.

    ``read()['map_blocked']`` is a lazy TileGrid, not a complete set of tiles.
    ``read_rect`` uses inclusive coordinates and returns a static blocked set.
    The final step should still use native CanThrough(x, y, false), since live
    occupants can move after the read. Object pointers also require UI-thread
    ID lookup/validation before they are passed to a native target setter.
    """

    profile = CLIENT_PROFILE
    def __init__(self, memory, client_base=4194304):
        self.memory = memory
        self.client_base = int(client_base)
        self.grid = TileGrid(self)
        self._map_key = None
        self._rect_cache = OrderedDict()

    def _global(self, rva):
        return self.memory.u32(self.client_base + rva)

    def _map_metadata(self):
        mem = self.memory
        scene = self._global(CLIENT_PROFILE['scene_global_rva'])
        player = self._global(CLIENT_PROFILE['self_player_global_rva'])
        manager = self._global(CLIENT_PROFILE['map_manager_global_rva'])
        if not scene or not player or not manager:
            raise RuntimeError('当前游戏没有活动地图或角色')
        tile = manager + 40
        raw = mem.read(tile, 8)
        rows, width, height = struct.unpack('<IHH', raw)
        if rows:
            if 1 <= width <= 8192:
                if not 1 <= height <= 8192:
                    raise RuntimeError('当前地图网格尚未就绪')
        map_id = mem.i32(player + 2180)
        key = scene, manager, rows, width, height, map_id
        if key != self._map_key:
            self._map_key = key
            self._rect_cache.clear()
        return {'map_id': map_id, 'scene_ptr': scene, 'player_ptr': player, 'map_ptr': manager, 'rows_ptr': rows, 'width': width, 'height': height, 'map_key': key}

    def read_rect(self, minx, miny, maxx, maxy):
        '''Return static blocked cells in an inclusive, clipped rectangle.'''

        meta = self._map_metadata()
        minx, miny = max(0, int(minx)), max(0, int(miny))
        maxx, maxy = min(meta['width'] - 1, int(maxx)), min(meta['height'] - 1, int(maxy))
        if maxx < minx or maxy < miny:
            return set()
        if (maxx - minx + 1) * (maxy - miny + 1) > 262144:
            raise ValueError('一次只读取局部路径网格，最多262144格')
        key = minx, miny, maxx, maxy
        cached = self._rect_cache.get(key)
        if cached is not None:
            self._rect_cache.move_to_end(key)
            return set(cached)
        mem = self.memory
        row_addresses = struct.unpack('<' + 'I' * (maxy - miny + 1), mem.read(meta['rows_ptr'] + miny * 4, (maxy - miny + 1) * 4))
        blocked = set()
        count = maxx - minx + 1
        for y, address in enumerate(row_addresses, miny):
            if not address:
                raise RuntimeError('地图行数据尚未就绪')
            cells = mem.read(address + minx * 28, count * 28)
            for index in range(count):
                offset = index * 28
                bk = struct.unpack_from('<H', cells, offset)[0]
                fr = struct.unpack_from('<H', cells, offset + 4)[0]
                if (bk | fr) & 32768:
                    blocked.add((minx + index, y))
        if self._map_metadata()['map_key'] != meta['map_key']:
            raise RuntimeError('读取网格时地图发生变化，请重试')
        self._rect_cache[key] = frozenset(blocked)
        while len(self._rect_cache) > 16:
            self._rect_cache.popitem(last=False)
        return blocked

    def _objects(self, meta):
        mem = self.memory
        head, count = struct.unpack('<II', mem.read(meta['scene_ptr'] + 72, 8))
        if not head or count > 16384:
            raise RuntimeError('当前场景对象列表尚未就绪')
        node = mem.u32(head)
        seen = set()
        objects = []
        while node != head and node not in seen and len(seen) < min(count + 32, 16384):
            seen.add(node)
            next_node, _, ptr = struct.unpack('<III', mem.read(node, 12))
            if ptr:
                try:
                    raw = mem.read(ptr, 192)
                    u32 = lambda offset: struct.unpack_from('<I', raw, offset)[0]
                    i32 = lambda offset: struct.unpack_from('<i', raw, offset)[0]
                    kind = u32(84)
                    if kind in (0, 1, 2, 3):
                        owner = mem.i32(ptr + 636) if kind == 1 else None
                        status, hp = u32(96), u32(168)
                        objects.append({'id': u32(44), 'ptr': ptr, 'type': kind, 'status': status, 'x': i32(76), 'y': i32(80), 'name': raw[108:127].split(b'\x00', 1)[0].decode('gbk', 'replace'), 'hp': hp, 'max_hp': u32(164), 'level': struct.unpack_from('<H', raw, 188)[0], 'owner_id': owner, 'attackable': kind == 1 and owner == 0 and hp > 0 and status not in CLIENT_PROFILE['dead_statuses']})
                except OSError:
                    pass
            node = next_node
        if node != head:
            raise RuntimeError('读取过程中场景对象列表发生变化，请重试')
        return objects

    def read(self):
        meta = self._map_metadata()
        objects = self._objects(meta)
        player = self.memory.read(meta['player_ptr'], 2848)
        u32 = lambda offset: struct.unpack_from('<I', player, offset)[0]
        x, y = struct.unpack_from('<ii', player, 76)
        pix_x, pix_y = struct.unpack_from('<ff', player, 48)
        out = dict(meta)
        out.update({'map_blocked': self.grid, 'monsters': [o for o in objects if o['type'] == 1], 'data_center_ptr': self._global(CLIENT_PROFILE['data_center_global_rva']), 'objects': objects, 'player': {'id': u32(44), 'ptr': meta['player_ptr'], 'x': x, 'y': y, 'status': u32(96), 'hp': u32(168), 'max_hp': u32(164), 'moving': pix_x != x * 48 or pix_y != y * 32, 'locked': bool(player[2600]), 'attack_target_ptr': u32(2176), 'magic_target_ptr': u32(2620), 'destination_x': u32(2812), 'destination_y': u32(2816), 'path_index': u32(2836), 'native_auto_enabled': bool(player[2840]), 'pending_target_id': u32(2844)}})
        if self._map_metadata()['map_key'] != meta['map_key']:
            raise RuntimeError('读取场景时地图发生变化，请重试')
        return out

    def find_object(self, object_id):
        '''Read-only snapshot lookup; native usage must resolve again on UI thread.'''

        meta = self._map_metadata()
        return next((obj for obj in self._objects(meta) if obj['id'] == int(object_id)), None)


def resolve_server_scene(memory, server_base, hero, map_id=None):
    '''Read the original 45AE10 current Scene with stable owner/map guards.'''

    base, hero = int(server_base), int(hero)
    identity = memory.read(hero, 24)
    if struct.unpack_from('<I', identity, 12)[0] != 1:
        raise OSError('怪物阶级读取角色身份未确认')
    hero_map = struct.unpack_from('<H', identity, 22)[0]
    if map_id is not None and hero_map != map_id:
        raise OSError('怪物阶级读取时地图发生变化')
    manager = memory.u32(base + 1890780)
    if 65536 <= manager <= 2147483647:
        if manager & 3:
            raise OSError('原版地图管理器尚未就绪')
    manager_records = []
    scene = 0
    if hero_map < 100:
        scene = memory.u32(manager + hero_map * 4)
    elif hero_map >= 1000:
        header = memory.read(manager + 444, 8)
        head = struct.unpack_from('<I', header)[0]
        if 65536 <= head <= 2147483647:
            if head & 3:
                raise OSError('原版动态地图列表未就绪')
        sentinel = memory.read(head, 8)
        node = struct.unpack_from('<I', sentinel)[0]
        seen = set()
        while node != head:
            if 65536 <= node <= 2147483647:
                if node & 3 or node in seen or len(seen) >= 4096:
                    raise OSError('原版动态地图列表正在变化')
            seen.add(node)
            raw = memory.read(node, 12)
            manager_records.append((node, raw))
            pointer = struct.unpack_from('<I', raw, 8)[0]
            if 65536 <= pointer <= 2147483647:
                if pointer & 3:
                    raise OSError('原版动态地图记录正在变化')
            map_raw = memory.read(pointer + 84, 2)
            manager_records.append((pointer + 84, map_raw))
            if struct.unpack('<H', map_raw)[0] == hero_map:
                scene = pointer
                break
            node = struct.unpack_from('<I', raw)[0]
        if memory.read(manager + 444, 8) != header or memory.read(head, 8) != sentinel:
            raise OSError('读取时原版动态地图列表发生变化')
    if 65536 <= scene <= 2147483647:
        if scene & 3 or memory.read(scene + 84, 2) != identity[22:24]:
            raise OSError('原版当前地图未确认')
    if memory.read(hero, 24) == identity and memory.u32(base + 1890780) == manager and memory.read(scene + 84, 2) == identity[22:24] and (not hero_map < 100 or not memory.u32(manager + hero_map * 4) != scene):
        if any((memory.read(address, len(raw)) != raw for address, raw in manager_records)):
            raise OSError('读取过程中当前地图或角色发生变化')
    return scene

def read_weapon_weight_limit(memory, server_base, hero):
    '''Original 48D4C0/4466B0 hand-weight table, with stable actor/codec guards.

    The current equip handler 4987F0 checks this limit only for type9 weapons.
    Ordinary armour has no corresponding total-weight gate in that handler.
    Invalid levels/jobs/tables remain unknown rather than an invented capacity.
    '''

    from game_services import _decode
    base, hero = int(server_base), int(hero)
    identity = memory.read(hero, 24)
    if struct.unpack_from('<I', identity, 12)[0] != 1:
        raise OSError('武器负重读取角色身份未确认')
    actor = memory.read(hero + 120, 3)
    job = identity[16]
    secret_raw = memory.read(base + 1894928, 2)
    level = struct.unpack_from('<H', actor)[0]
    if actor[2] & 1:
        level = _decode(level, struct.unpack('<H', secret_raw)[0])
    if 1 <= level <= 85:
        if job not in range(4):
            return {'weapon_weight_limit_verified': False}
    table_raw = memory.read(base + 1898396, 4)
    table = struct.unpack('<I', table_raw)[0]
    if 65536 <= table <= 2147483647:
        if table & 3:
            raise OSError('原版等级负重表尚未就绪')
    address = table + (level - 1) * 52 + 36 + job * 4
    value_raw = memory.read(address, 4)
    limit = struct.unpack('<I', value_raw)[0]
    if memory.read(hero, 24) != identity or memory.read(hero + 120, 3) != actor or memory.read(base + 1894928, 2) != secret_raw or memory.read(base + 1898396, 4) != table_raw or memory.read(address, 4) != value_raw:
        raise OSError('读取时角色或武器负重表发生变化')
    return {'weapon_weight_limit_verified': True, 'weapon_weight_limit': limit, 'weapon_weight_level': level, 'weapon_weight_job': job}

def read_monster_ranks(memory, server_base, hero, monsters, map_id=None):
    '''Original Scene handler lookup and Context key1 affix rank.

    Scene+3C is the 450C40 lookup; 410080 reads Monster+1AC Context key1.
    Stock elite/leader factories request 1–2 / 3–4 affixes respectively.
    A naturally named boss with zero affixes stays ordinary in this filter.
    Unknown or random key1 metadata is never treated as zero.
    '''

    from game_world import _tree_binding
    if not isinstance(monsters, list) or len(monsters) > 16384:
        raise ValueError('当前怪物快照超过读取范围')
    base, hero = int(server_base), int(hero)
    scene = resolve_server_scene(memory, base, hero, map_id)
    identity = memory.read(hero, 24)
    result = []
    for item in monsters:
        row['rank_verified'], row = False, dict(item)
        object_id = item.get('id')
        if type(object_id) is int:
            if not 0 < object_id <= 4294967295:
                result.append(row)
                continue
        binding = _tree_binding(memory, scene + 60, object_id, maximum=65536)
        if not binding:
            result.append(row)
            continue
        actor = memory.u32(binding + 20)
        if 65536 <= actor <= 2147483647:
            if actor & 3:
                raise OSError('原版怪物绑定未确认')
        actor_identity = memory.read(actor, 24)
        if struct.unpack_from('<I', actor_identity, 4)[0] != object_id or actor_identity[22:24] != identity[22:24]:
            raise OSError('原版怪物身份或地图未确认')
        x, y = struct.unpack_from('<HH', actor_identity, 18)
        if item.get('x') != x or item.get('y') != y:
            row['rank_warning'] = '怪物位置正在变化，稍后重读阶级'
            result.append(row)
            continue
        context = actor + 428
        rank_binding = _tree_binding(memory, context, 1, maximum=128)
        value = 0
        raw = None
        if rank_binding:
            raw = memory.read(rank_binding + 20, 12)
            value = struct.unpack_from('<I', raw)[0]
            if raw[6] or value > 4:
                row['rank_warning'] = '怪物词条阶级不是本版核准的固定值'
                result.append(row)
                continue
        if memory.read(actor, 24) == actor_identity and memory.u32(binding + 20) == actor and _tree_binding(memory, scene + 60, object_id, maximum=65536) == binding and _tree_binding(memory, context, 1, maximum=128) == rank_binding:
            if raw is not None and memory.read(rank_binding + 20, 12) != raw:
                raise OSError('读取过程中怪物或阶级发生变化')
        row.update(rank_verified=True, rank=0 if not value else 1 if value <= 2 else 2, rank_scope='原版词条阶级', monster_affix_count=value)
        result.append(row)
        continue
    if memory.read(hero, 24) != identity or resolve_server_scene(memory, base, hero, map_id) != scene:
        raise OSError('读取过程中当前地图或角色发生变化')
    return result

def read_server_monsters(memory, server_base, hero, map_id=None, *, maximum=65536):
    '''Read stable native Scene monster bindings, including decoded template IDs.

    The native 450C40 map owns these actors; a visible name is never an identity.
    Template IDs follow 448450, max HP 448530, current HP 448580. This does not write or
    take ownership of actors. Callers must resolve the handler again on the
    authenticated server thread before a native action.
    '''

    from game_services import _decode
    base, hero = int(server_base), int(hero)
    if type(maximum) is int:
        if not 1 <= maximum <= 65536:
            raise ValueError('怪物快照读取上限无效')
    scene = resolve_server_scene(memory, base, hero, map_id)
    identity = memory.read(hero, 24)
    current_map = struct.unpack_from('<H', identity, 22)[0]
    header = memory.read(scene + 60, 8)
    head, count = struct.unpack('<II', header)
    if 65536 <= head <= 2147483647:
        if head & 3 or count > maximum:
            raise OSError('原版怪物列表尚未就绪或超过读取上限')
    sentinel = memory.read(head, 16)
    if not sentinel[13]:
        raise OSError('原版怪物列表哨兵未确认')
    root = struct.unpack_from('<I', sentinel, 4)[0]
    secret = memory.u32(base + 1894996)
    hp_secret = struct.unpack('<H', memory.read(base + 1894932, 2))[0]
    max_hp_secret = struct.unpack('<H', memory.read(base + 1894936, 2))[0]
    records, actors, seen = [], [], set()
    stack = [(root, head, None, None)] if count else []
    if not count:
        if struct.unpack_from('<III', sentinel) != (head, head, head):
            raise OSError('原版空怪物列表发生变化')
    while stack:
        node, parent, low, high = stack.pop()
        if node == head:
            continue
        if 65536 <= node <= 2147483647:
            if node & 3 or node in seen or len(seen) >= count:
                raise OSError('原版怪物列表正在变化')
        seen.add(node)
        raw = memory.read(node, 24)
        left, node_parent, right = struct.unpack_from('<III', raw)
        handler, actor = struct.unpack_from('<II', raw, 16)
        if not raw[13] and node_parent == parent and handler and (low is None or not handler <= low) and (high is None or not handler >= high):
            if 65536 <= actor <= 2147483647:
                if actor & 3:
                    raise OSError('原版怪物绑定未确认')
        records.append((node, raw))
        actor_raw = memory.read(actor, 404)
        actual_handler = struct.unpack_from('<I', actor_raw, 4)[0]
        actor_map = struct.unpack_from('<H', actor_raw, 22)[0]
        if actual_handler != handler or actor_map != current_map:
            raise OSError('原版怪物身份或地图发生变化')
        actor_type = struct.unpack_from('<I', actor_raw, 12)[0]
        template_id = struct.unpack_from('<I', actor_raw, 36)[0]
        hp = struct.unpack_from('<I', actor_raw, 100)[0]
        max_hp = struct.unpack_from('<I', actor_raw, 96)[0]
        encoded = bool(actor_raw[122] & 1)
        if encoded:
            template_id, hp = _decode(template_id, secret), _decode(hp, hp_secret)
            max_hp = _decode(max_hp, max_hp_secret)
        state = struct.unpack_from('<I', actor_raw, 28)[0]
        master = struct.unpack_from('<I', actor_raw, 400)[0]
        row = {'id': handler, 'ptr': actor, 'scene_ptr': scene, 'map_id': current_map, 'x': struct.unpack_from('<H', actor_raw, 18)[0], 'y': struct.unpack_from('<H', actor_raw, 20)[0], 'type': actor_type, 'template_id': template_id, 'template_verified': actor_type == 3, 'hp': hp, 'max_hp': max_hp, 'hp_verified': True, 'state': state, 'master_ptr': master, 'owned_pet': bool(master), 'alive': state != 5 and hp > 0, 'hostile': actor_type == 3 and not master and state != 5 and hp > 0, 'binding_verified': True}
        guards = [(actor, actor_raw[:40]), (actor + 96, actor_raw[96:104]), (actor + 122, actor_raw[122:123]), (actor + 400, actor_raw[400:404])]
        actors.append((row, guards))
        stack.append((right, node, handler, high))
        stack.append((left, node, low, handler))
    if len(seen) != count:
        raise OSError('原版怪物列表数量正在变化')
    if memory.read(scene + 60, 8) == header and memory.read(head, 16) == sentinel and memory.u32(base + 1894996) == secret and struct.unpack('<H', memory.read(base + 1894932, 2))[0] == hp_secret and struct.unpack('<H', memory.read(base + 1894936, 2))[0] == max_hp_secret:
        if not any((memory.read(address, len(raw)) != raw for address, raw in records)):
            if any((memory.read(address, len(raw)) != raw for _, guards in actors for address, raw in guards)) or memory.read(hero, 24) != identity or resolve_server_scene(memory, base, hero, current_map) != scene:
                raise OSError('读取过程中当前地图或怪物发生变化')
    return {'verified': True, 'map_id': current_map, 'scene_ptr': scene, 'monsters': sorted((row for row, _ in actors if row['type'] == 3), key=(lambda row: row['id'])), 'scene_object_count': count, 'count': sum((row['type'] == 3 for row, _ in actors)), 'hostile_count': sum((row['hostile'] for row, _ in actors))}

