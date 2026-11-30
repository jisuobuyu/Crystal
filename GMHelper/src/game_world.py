'''Read-only world snapshots for the verified BackMir 3.11.01 client.

Addresses are rebased from image base 0x400000. Callers must verify the
client executable fingerprint before constructing this reader. No function
in this module writes memory, sends packets, or operates the game UI.
'''

from __future__ import annotations
import hashlib
import struct
EQUIPMENT_TYPES = frozenset((2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17))
TYPE_NAMES = {0: '金币/空槽', 1: '技能书', 2: '衣服', 3: '项链', 4: '手镯', 5: '戒指', 6: '勋章', 7: '头盔', 8: '材料', 9: '武器', 10: '材料/杂物', 11: '消耗品', 12: '药包', 14: '鞋', 15: '腰带', 16: '宝石', 17: '护符'}
_GOLD_IDS = frozenset(range(112, 117))
_POTION_IDS = frozenset((9, 10, 11, 12, 15, 16, 17, 28, 29, 260, 312, 394, 396, 398, 400, 813, 814, 1231, 1232, 1233))
_BOOK_SKILLS_BY_JOB = {291: 2, 294: 4, 295: 3, 299: 5, 300: 6, 319: 7, 321: 8, 322: 9, 325: 10, 330: 11, 333: 12, 335: 3, 343: 13, 1470: 14, 1471: 14, 1472: 14, 1473: 13, 1474: 13, 1475: 15}, {292: 29, 301: 30, 302: 31, 303: 33, 304: 34, 305: 35, 306: 36, 307: 37, 318: 38, 324: 39, 327: 40, 329: 41, 332: 42, 337: 35, 345: 37, 347: 43, 1464: 44, 1465: 44, 1466: 44, 1476: 45}, {293: 56, 308: 57, 309: 58, 310: 60, 311: 61, 315: 62, 316: 63, 317: 64, 323: 65, 326: 66, 331: 67, 334: 68, 338: 63, 339: 69, 340: 68, 341: 70, 342: 57, 346: 71, 348: 67, 1467: 72, 1468: 72, 1469: 72}, {1767: 83, 1768: 84, 1769: 85, 1770: 86, 1771: 87, 1774: 90, 1777: 93}
_BOOK_SKILLS = {item: (skill, job) for job, rows in enumerate(_BOOK_SKILLS_BY_JOB) for item, skill in rows.items()}
_ADVANCED_BOOKS = frozenset((335, 337, 338, 340, 342, 345, 348))
_TIERED_BOOK_LEVELS = {1464: (0, 1), 1465: (2, 3), 1466: (4, 5), 1467: (0, 1), 1468: (2, 3), 1469: (4, 5), 1470: (0, 1), 1471: (2, 3), 1472: (4, 5), 1473: (3, 4), 1474: (5,)}

def decode_quality(encoded_level: int) -> int:
    '''Exact current-client GetItemUpgrade (0x473760) result, 0 through 8.'''

    encoded_level &= 65535
    if not encoded_level:
        return 0
    high = encoded_level >> 8 & 122
    if not high & 64:
        high ^= 16
    if not high & 2:
        high ^= 8
    weights = (9, 2, 1, 3, 4, 7, 8, 5)
    masks = (128, 64, 32, 16, 8, 4, 2, 1)
    value = (encoded_level & 255) - sum((w for w, mask in zip(weights, masks) if high & mask))
    if 0 <= value:
        if value <= 8:
            return value
    return 0

def item_metadata(raw: bytes, name: str) -> dict:
    '''Decode verified ItemAttrib fields; avoid guessing item subtypes.'''

    if len(raw) < 96:
        raise ValueError('ItemAttrib snapshot is incomplete')
    if raw[86] & 1:
        raise OSError('客户端物品属性尚未解码，不能确认拾取规则')
    item_id = struct.unpack_from('<I', raw)[0]
    item_type = raw[36]
    packed_require = raw[33]
    require_type = packed_require & 15
    role_bits = packed_require >> 4 & 15
    role_mask = 7 if role_bits == 0 else 15 if role_bits & 8 else 8 if role_bits & 1 else 15
    jobs = [job for job in range(4) if role_mask & 1 << job]
    hp, mp = (struct.unpack_from('<I', raw, offset)[0] for offset in (64, 72))
    pack_item = struct.unpack_from('<H', raw, 38)[0] if item_type == 12 else None
    potion = item_type == 11 and raw[25] == 0 and raw[24] in (0, 1, 2) and bool(hp or mp)
    if item_type == 0 and item_id in _GOLD_IDS:
        kind = 'gold'
    elif item_type in EQUIPMENT_TYPES:
        kind = 'equipment'
    elif item_type == 1:
        kind = 'skill_book'
    elif potion or item_type == 12 and pack_item in _POTION_IDS:
        kind = 'potion'
    elif item_type in (8, 10):
        kind = 'material'
    else:
        kind = 'unknown'
    skill, skill_job = _BOOK_SKILLS.get(item_id, (None, None)) if item_type == 1 else (None, None)
    if skill_job == 3 and raw[24] != 4:
        skill, skill_job = None, None
    book_levels = _TIERED_BOOK_LEVELS.get(item_id, (3, 4, 5) if item_id in _ADVANCED_BOOKS else (0, 1, 2)) if skill is not None else None
    return {'type': item_type, 'subtype': raw[25], 'look': raw[24], 'typeName': TYPE_NAMES.get(item_type, '未知'), 'isEquipment': item_type in EQUIPMENT_TYPES, 'requirePacked': packed_require, 'requireType': require_type, 'requireValue': raw[34], 'requiredLevel': raw[34] if require_type == 1 else 0, 'sex': raw[35] if raw[35] in (0, 1, 2) else None, 'roleMask': role_mask, 'jobs': jobs, 'kind': kind, 'skill_book_skill_id': skill, 'skill_book_job': skill_job, 'skill_book_eligible_levels': list(book_levels) if book_levels is not None else None, 'skill_book_level': max(book_levels) + 1 if book_levels is not None else None, 'skill_book_progression_verified': book_levels is not None, 'locked': bool(raw[30] & 4), 'locked_verified': True, 'pack_item_id': pack_item, 'stackable': item_type == 11}

def item_count(raw: bytes):
    '''Native CountItem units: type11 byte stacks; every other item is one.'''

    if len(raw) < 96 or raw[86] & 1:
        return
    if not raw[36]:
        return 0
    if raw[36] == 11 and raw[28]:
        return raw[28]
    return None if raw[36] == 11 else 1

def ground_item_count(raw: bytes):
    """Current pickup grants one consumable per tag, ignoring ground +1C.

    Server 0x4985EE calls 0x490B50: empty slot +1C is set to1 at0x49102B;
    an existing stack increments by1 at0x4911A0. This is distinct from the
    owned inventory's stack count. Other non-gold records are individual items.
    """

    if len(raw) < 96 or raw[86] & 1:
        return
    item_id = struct.unpack_from('<I', raw)[0]
    if raw[36] or item_id in _GOLD_IDS:
        return 1

def read_inventory_counts(bag_raw: bytes, assist_raw: bytes=b'') -> dict:
    '''Count owned records once; shortcut slots mirror bag totals (0x577020).'''

    if len(bag_raw) % 96 or len(assist_raw) % 96:
        raise OSError('背包数量快照长度无效')
    counts = {}
    for offset in range(0, len(bag_raw), 96):
        raw = bag_raw[offset:offset + 96]
        if raw[86] & 1:
            raise OSError('客户端背包尚未解码，不能确认库存')
        if raw[36]:
            item_id = struct.unpack_from('<I', raw)[0]
            count = item_count(raw)
            before = counts.get(item_id, 0)
            counts[item_id] = None if count is None or before is None else before + count
    for offset in range(0, len(assist_raw), 96):
        raw = assist_raw[offset:offset + 96]
        if raw[86] & 1:
            raise OSError('快捷槽尚未解码，不能确认库存')
        if raw[36]:
            item_id = struct.unpack_from('<I', raw)[0]
            if item_id in counts:
                continue
            if item_count(raw):
                counts[item_id] = None
    return counts

def wearability_view(raw, attributes):
    '''Original client attributes and server 4987F0 weapon-weight qualification.

    This does not equip the item or bypass the original slot/swap operation.
    '''

    metadata = item_metadata(raw, '')
    if metadata['kind'] != 'equipment':
        return {'wearable_verified': False}
    if not isinstance(attributes, dict):
        return {'wearable_verified': False}
    job = attributes.get('job')
    sex = attributes.get('sex')
    if type(job) is not int or job not in range(4) or type(sex) is not int or sex not in (1, 2):
        return {'wearable_verified': False}
    reason = ''
    if job not in metadata['jobs']:
        reason = '职业不符'
    elif metadata['sex'] not in (0, sex):
        reason = '性别不符'
    else:
        required = metadata['requireType']
        field = {1: 'level', 2: 'dc_max', 3: 'mc_max', 4: 'sc_max'}.get(required)
        if required not in range(5):
            return {'wearable_verified': False}
        if field:
            value = attributes.get(field)
            if type(value) is int:
                if 0 <= value:
                    if not value <= 65535:
                        return {'wearable_verified': False}
                        return {'wearable_verified': False}
            if value < metadata['requireValue']:
                reason = {1: '等级不足', 2: '攻击不足', 3: '魔法不足', 4: '道术不足'}[required]
    if not reason:
        if metadata['type'] == 9:
            limit = attributes.get('weapon_weight_limit')
            if attributes.get('weapon_weight_limit_verified') is True and type(limit) is int:
                if not 0 <= limit <= 4294967295:
                    return {'wearable_verified': False, 'wearable_reason': '原版武器负重尚未确认'}
            if raw[32] > limit:
                reason = '武器重量超过当前腕力'
    return {'wearable_verified': True, 'wearable': not reason, 'wearable_reason': reason, 'wearable_scope': '职业、性别、原版当前属性要求与武器腕力'}

def client_context_view(memory, player, context_id, item_type):
    '''Read an existing stable GamePlayer+7EC Context binding without mutation.'''

    from equipment_affixes import decode_context_records, _records
    if type(context_id) is int:
        if 0 <= context_id:
            if not context_id <= 65535:
                return {'affixes_verified': False}
                return {'affixes_verified': False}
    if context_id == 0:
        return {'affixes_verified': True, 'affix_count': 0, 'active_count': 0, 'affixes': []}
    if 65536 <= player <= 2147483647:
        if player & 3:
            return {'affixes_verified': False}
    address = player + 2028
    header = memory.read(address, 8)
    head, count = struct.unpack('<II', header)
    if 65536 <= head <= 2147483647:
        if head & 3 or count > 512:
            raise OSError('客户端词缀表布局异常')
    sentinel = memory.read(head, 16)
    if sentinel[13] != 1:
        raise OSError('客户端词缀表哨兵异常')
    node = struct.unpack_from('<I', sentinel, 4)[0]
    seen = set()
    snapshots = []
    found = 0
    lower = upper = None
    while node != head:
        if 65536 <= node <= 2147483647:
            if node & 3 or node in seen or len(seen) >= count:
                raise OSError('客户端词缀表正在变化')
        seen.add(node)
        raw = memory.read(node, 20)
        snapshots.append((node, raw))
        key = struct.unpack_from('<H', raw, 16)[0]
        if not raw[13] and (lower is None or not key <= lower):
            if upper is not None and key >= upper:
                raise OSError('客户端词缀表键顺序异常')
        if key == context_id:
            found = node + 20
            break
        if context_id < key:
            upper = key
            node = struct.unpack_from('<I', raw, 0)[0]
        else:
            lower = key
            node = struct.unpack_from('<I', raw, 8)[0]
    if found and memory.u32(found + 32) != context_id:
        raise OSError('客户端词缀上下文标识不符')
    records = _records(memory, found) if found else None
    if memory.read(address, 8) != header or memory.read(head, 16) != sentinel:
        raise OSError('读取期间客户端词缀表发生变化')
    if any((memory.read(node, len(raw)) != raw for node, raw in snapshots)):
        raise OSError('读取期间客户端词缀绑定发生变化')
    if found and memory.u32(found + 32) != context_id:
        raise OSError('读取期间客户端词缀上下文标识变化')
    if records is None:
        return {'affixes_verified': False}
    try:
        view = decode_context_records(records, item_type)
    except ValueError as exc:
        return {'affixes_verified': False, 'affix_warning': str(exc)}
    return {**view, 'affixes_verified': view.get('verified') is True}

def ground_property_view(raw, item_type, context_view=None):
    '''Plain current-client equipment fields plus independently read Context.

    Old identify counters and the new affix activation map are separate gates.
    A missing nonzero Context is unknown. Empty Context with zero old counters
    means no remaining attributes to identify, rather than invented affixes.
    '''

    from equipment_native import decode_item_properties
    if item_type not in EQUIPMENT_TYPES:
        return {'potential_verified': False, 'identified_verified': False}
    properties = decode_item_properties(raw[:96], item_type)
    result = {key: properties[key] for key in ('potential_verified', 'potential_id', 'potential_level', 'potential_change_count') if key in properties}
    result.setdefault('potential_verified', False)
    count, active = properties.get('legacy_identify_count'), properties.get('legacy_identify_active')
    legacy_valid = properties.get('legacy_identify_verified') is True and type(count) is int and type(active) is int and 0 <= active <= count <= 3
    view = context_view or {}
    total, activated = view.get('affix_count'), view.get('active_count')
    context_valid = view.get('affixes_verified') is True and type(total) is int and type(activated) is int and 0 <= activated <= total <= 6
    result['identified_verified'] = legacy_valid and context_valid
    result['identified'] = active == count and activated == total if result['identified_verified'] else None
    result['identification_scope'] = '旧鉴定属性与新词缀均无待激活属性'
    return result

def _tree_binding(memory, address, wanted, *, maximum=1024):
    '''Stable original MSVC integer-key lookup, returning a value-node or 0.'''

    header = memory.read(address, 8)
    head, count = struct.unpack('<II', header)
    if 65536 <= head <= 2147483647:
        if head & 3 or count > maximum:
            raise OSError('原版效果目录布局异常')
    sentinel = memory.read(head, 16)
    if sentinel[13] != 1:
        raise OSError('原版效果目录哨兵异常')
    node = struct.unpack_from('<I', sentinel, 4)[0]
    snapshots = []
    seen = set()
    found = 0
    lower = upper = None
    while node != head:
        if 65536 <= node <= 2147483647:
            if node & 3 or node in seen or len(seen) >= count:
                raise OSError('原版效果目录正在变化')
        seen.add(node)
        raw = memory.read(node, 20)
        snapshots.append((node, raw))
        key = struct.unpack_from('<I', raw, 16)[0]
        if not raw[13] and (lower is None or not key <= lower):
            if upper is not None and key >= upper:
                raise OSError('原版效果目录排序异常')
        if key == wanted:
            found = node
            break
        if wanted < key:
            upper = key
            node = struct.unpack_from('<I', raw, 0)[0]
        else:
            lower = key
            node = struct.unpack_from('<I', raw, 8)[0]
    if memory.read(address, 8) != header or memory.read(head, 16) != sentinel:
        raise OSError('读取时原版效果目录发生变化')
    if any((memory.read(node, len(raw)) != raw for node, raw in snapshots)):
        raise OSError('读取时原版效果绑定发生变化')
    return found

def read_fireworks_state(memory, base, hero):
    '''Original non-mode2 World+13C world-firework records (4D7090).

    Records are selected in native list order with the original account-ID
    exclusion set. Expiry is node+30, written by 4D6273 as now+3600000.
    A just-expired record still blocks reuse until the native world removes it.
    Mode2 additionally has personal records, and stays explicitly unsupported.
    '''

    base = int(base)
    hero = int(hero)
    identity = memory.read(hero, 16)
    if struct.unpack_from('<I', identity, 12)[0] != 1:
        raise OSError('礼花读取对象不是当前角色')
    mode = memory.u32(base + 1960804)
    if mode == 2:
        return {'verified': False, 'groups': [], 'warning': '模式2的个人礼花期限尚未核准'}
    if mode not in (0, 1):
        raise OSError('礼花原版模式未确认')
    world = memory.u32(base + 1894916)
    if 65536 <= world <= 2147483647:
        if world & 3:
            raise OSError('礼花原版世界尚未就绪')
    now = memory.u32(world + 392)
    user_id = memory.u32(hero + 17140)
    groups = []
    for kind, item_ids in (1, [1676, 1688]), (2, [1665, 1679]), (3, [1677]):
        binding = _tree_binding(memory, world + 316, kind, maximum=64)
        chosen = None
        if binding:
            header = memory.read(binding + 20, 8)
            head, count = struct.unpack('<II', header)
            if 65536 <= head <= 2147483647:
                if head & 3 or count > 1024:
                    raise OSError('礼花原版记录列表异常')
            sentinel = memory.read(head, 8)
            node = struct.unpack_from('<I', sentinel)[0]
            seen = set()
            snapshots = []
            exclusions = []
            while node != head:
                if 65536 <= node <= 2147483647:
                    if node & 3 or node in seen or len(seen) >= count:
                        raise OSError('礼花原版记录正在变化')
                seen.add(node)
                raw = memory.read(node, 60)
                snapshots.append((node, raw))
                if struct.unpack_from('<I', raw, 8)[0] != kind:
                    raise OSError('礼花分组与记录类型不符')
                blocked = _tree_binding(memory, node + 52, user_id, maximum=1024)
                exclusions.append((node, bool(blocked)))
                if chosen is None and not blocked:
                    value, start, expiry = struct.unpack_from('<III', raw, 40)
                    if expiry != start + 3600000 & 4294967295:
                        raise OSError('礼花记录时限与本版原生时长不符')
                    chosen = {'value': value, 'start_tick': start, 'expiry_tick': expiry}
                node = struct.unpack_from('<I', raw)[0]
            if len(seen) != count or memory.read(binding + 20, 8) != header or memory.read(head, 8) != sentinel:
                raise OSError('读取时礼花原版记录列表变化')
            if any((memory.read(node, len(raw)) != raw for node, raw in snapshots)):
                raise OSError('读取时礼花原版记录变化')
            if any((bool(_tree_binding(memory, node + 52, user_id, maximum=1024)) != blocked for node, blocked in exclusions)):
                raise OSError('读取时礼花适用角色集合变化')
        if _tree_binding(memory, world + 316, kind, maximum=64) != binding:
            raise OSError('读取时礼花原版分组变化')
        remaining = max(0, chosen['expiry_tick'] - now) if chosen else 0
        groups.append({'verified': True, 'type': kind, 'item_ids': item_ids, 'active_record': chosen is not None, 'remaining_seconds': (remaining + 999) // 1000, **(chosen or {})})
        continue
    if memory.read(hero, 16) != identity or memory.u32(hero + 17140) != user_id or memory.u32(base + 1894916) != world or memory.u32(base + 1960804) != mode:
        raise OSError('读取礼花时角色或世界发生变化')
    return {'verified': True, 'mode': mode, 'groups': groups, 'warning': ''}

class GameWorld:
    '''Bounded, consistent-enough snapshots; mutations raise instead of stale reuse.'''

    def __init__(self, memory, client_base: int, catalog_items):
        self.memory = memory
        self.base = int(client_base)
        values = catalog_items.values() if isinstance(catalog_items, dict) else catalog_items
        self.catalog = {int(row['id']): row for row in values}

    def _static(self, address: int) -> int:
        return self.base + address - 4194304

    def _pointer(self, address: int) -> int:
        value = self.memory.u32(address)
        if value < 65536 or value > 2147483647 or value & 3:
            raise OSError('游戏对象尚未就绪，或正在切换场景')
        return value

    def _vector(self, address: int, maximum: int=500):
        header = self.memory.read(address, 12)
        start, end, capacity = struct.unpack('<III', header)
        if start < 65536 or start > end or end > capacity or (end - start) % 96:
            raise OSError('背包向量正在变化')
        count = (end - start) // 96
        if count > maximum:
            raise OSError('背包格数超出本版已知范围')
        return header, self.memory.read(start, end - start), count

    def read(self, *, config=None, player_attributes=None) -> dict:
        memory = self.memory
        scene_slot = self._static(13186636)
        player_slot = self._static(7901792)
        scene = self._pointer(scene_slot)
        player = self._pointer(player_slot)
        if memory.u32(scene + 48) != player:
            raise OSError('游戏角色或场景正在变化')
        handler = memory.u32(player + 44)
        sex = memory.u8(player + 139)
        sex = sex if sex in (1, 2) else None
        x, y = struct.unpack('<II', memory.read(player + 76, 8))
        map_id = memory.u32(player + 2180)
        if not handler or max(x, y) > 65535 or map_id > 65535:
            raise OSError('角色尚未进入地图')
        bag_header, bag_raw, bag_slots = self._vector(player + 2128)
        assist_header, assist_raw, _ = self._vector(player + 2140, 32)
        bag_counts = read_inventory_counts(bag_raw, assist_raw)
        features = config or {}
        attributes = None
        game = 0
        if features.get('only_currently_wearable'):
            stats_raw = memory.read(player + 128, 64)
            attributes = {'level': struct.unpack_from('<H', stats_raw, 60)[0], 'dc_max': struct.unpack_from('<H', stats_raw, 14)[0], 'mc_max': struct.unpack_from('<H', stats_raw, 30)[0], 'sc_max': struct.unpack_from('<H', stats_raw, 26)[0], 'sex': sex, 'job': memory.u8(player + 1886)}
            external = player_attributes if isinstance(player_attributes, dict) else {}
            if external.get('weapon_weight_limit_verified') is True and external.get('weapon_weight_level') == attributes['level'] and external.get('weapon_weight_job') == attributes['job']:
                attributes.update({key: external[key] for key in ('weapon_weight_limit_verified', 'weapon_weight_limit', 'weapon_weight_level', 'weapon_weight_job') if key in external})
        needs_identification = features.get('identification_filter', 'any') != 'any'
        needs_properties = bool(features.get('potential_ids')) or needs_identification
        needs_affixes = bool(features.get('min_affix_count') or features.get('affix_requirements') or needs_identification)
        inventory = []
        for offset in range(0, len(bag_raw), 96):
            raw_item = bag_raw[offset:offset + 96]
            if not raw_item[36]:
                continue
            item_id = struct.unpack_from('<I', raw_item)[0]
            entry = self.catalog.get(item_id, {})
            name = raw_item[4:24].split(b'\x00', 1)[0].decode('gbk', errors='strict') or entry.get('name', str(item_id))
            metadata = item_metadata(raw_item, name)
            inventory.append({'tag': struct.unpack_from('<I', raw_item, 92)[0], 'id': item_id, 'name': name, 'type': metadata['type'], 'kind': metadata['kind'], 'count': item_count(raw_item), 'count_verified': item_count(raw_item) is not None, 'locked': metadata['locked'], 'locked_verified': True, 'bag_index': offset // 96, 'raw_item_snapshot': raw_item.hex(), 'context_id': struct.unpack_from('<I', raw_item, 76)[0] & 65535, 'task_item': entry.get('task_item'), 'task_item_verified': entry.get('task_item_verified') is True})
            if attributes is not None:
                inventory[-1].update(wearability_view(raw_item, attributes))
            if needs_affixes and metadata['kind'] == 'equipment':
                inventory[-1].update(client_context_view(memory, player, inventory[-1]['context_id'], metadata['type']))
            if not needs_properties:
                continue
            if metadata['kind'] != 'equipment':
                continue
            inventory[-1].update(ground_property_view(raw_item, metadata['type'], inventory[-1]))
            continue
        bag_free = sum((bag_raw[offset + 36] == 0 for offset in range(0, len(bag_raw), 96)))
        bag_signature = hashlib.blake2s(bag_raw + assist_raw, digest_size=16).hexdigest()
        list_address = scene + 80
        list_header = memory.read(list_address, 8)
        head, count = struct.unpack('<II', list_header)
        if head < 65536 or head & 3 or count > 5000:
            raise OSError('地面物品列表超出本版已知范围')
        node = self._pointer(head)
        seen = set()
        result = []
        while node != head:
            if node in seen or len(seen) >= 5000:
                raise OSError('地面物品列表正在变化')
            seen.add(node)
            node_raw = memory.read(node, 12)
            next_node, _, item_pointer = struct.unpack('<III', node_raw)
            if next_node < 65536 or item_pointer < 65536 or (next_node | item_pointer) & 3:
                raise OSError('地面物品节点正在变化')
            raw = memory.read(item_pointer, 144)
            item_id = struct.unpack_from('<I', raw)[0]
            catalog = self.catalog.get(item_id, {})
            name = raw[4:24].split(b'\x00', 1)[0].decode('gbk', errors='strict') or catalog.get('name', str(item_id))
            metadata = item_metadata(raw, name)
            item_x, item_y = struct.unpack_from('<HH', raw, 132)
            tag = struct.unpack_from('<I', raw, 92)[0]
            if tag:
                result.append({'tag': tag, 'id': item_id, 'name': name, 'x': item_x, 'y': item_y, 'distance': max(abs(item_x - x), abs(item_y - y)), 'required_level': metadata['requiredLevel'], 'require_type': metadata['requireType'], 'require_value': metadata['requireValue'], 'quality': decode_quality(struct.unpack_from('<H', raw, 84)[0]), 'kind': metadata['kind'], 'jobs': metadata['jobs'], 'sex': metadata['sex'], 'role_mask': metadata['roleMask'], 'skill_book_job': metadata['skill_book_job'], 'skill_book_skill_id': metadata['skill_book_skill_id'], 'skill_book_eligible_levels': metadata['skill_book_eligible_levels'], 'skill_book_level': metadata['skill_book_level'], 'skill_book_progression_verified': metadata['skill_book_progression_verified'], 'locked': metadata['locked'], 'locked_verified': True, 'type': metadata['type'], 'subtype': metadata['subtype'], 'count': ground_item_count(raw), 'count_verified': ground_item_count(raw) is not None, 'raw_stack_count': raw[28], 'visible': bool(raw[140])})
                if attributes is not None:
                    result[-1].update(wearability_view(raw, attributes))
                if needs_affixes and metadata['kind'] == 'equipment':
                    result[-1].update(client_context_view(memory, player, struct.unpack_from('<I', raw, 76)[0] & 65535, metadata['type']))
                if needs_properties and metadata['kind'] == 'equipment':
                    result[-1].update(ground_property_view(raw, metadata['type'], result[-1]))
            node = next_node
        if len(seen) != count or memory.read(list_address, 8) != list_header:
            raise OSError('地面物品列表正在变化，请重新读取')
        if memory.u32(scene_slot) != scene or memory.u32(player_slot) != player or memory.u32(player + 2180) != map_id or memory.read(player + 2128, 12) != bag_header or memory.read(player + 2140, 12) != assist_header:
            raise OSError('游戏正在切换地图或背包正在变化，请重新读取')
        bag_start = struct.unpack_from('<I', bag_header)[0]
        assist_start = struct.unpack_from('<I', assist_header)[0]
        if memory.read(bag_start, len(bag_raw)) != bag_raw or memory.read(assist_start, len(assist_raw)) != assist_raw:
            raise OSError('库存正在变化，请重新读取数量后再拾取')
        return {'scene_ptr': scene, 'player_ptr': player, 'handler': handler, 'x': x, 'y': y, 'map_id': map_id, 'bag_free': bag_free, 'bag_slots': bag_slots, 'sex': sex, 'player_attributes': attributes or {}, 'bag_counts': bag_counts, 'inventory': inventory, 'bag_signature': bag_signature, 'items': result}


