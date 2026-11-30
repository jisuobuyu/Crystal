'''Actor-bound native monster settlement and original trial room creation.

Pure preparation/readback and fixed x86 broker emitters. This module never
opens a process, submits native addresses in packets, or writes game objects.
'''

from __future__ import annotations
import math
import struct
from game_navigation import read_server_monsters, resolve_server_scene
MONSTER_ACTIONS = {'clear_monsters': 17, 'create_challenge_room': 18, 'remote_pickup': 19}
MONSTER_SIGNATURES = {4490320: bytes.fromhex('f6417a01740e'), 4490624: bytes.fromhex('8bc1f6407a01'), 5017840: bytes.fromhex('558bec83e4f8'), 4566640: bytes.fromhex('558bec6aff68'), 4549552: bytes.fromhex('558bec6aff68'), 5060832: bytes.fromhex('558bec6aff68'), 4519232: bytes.fromhex('558bec568b75'), 4818202: bytes.fromhex('80bf7e01000000')}
TARGETS = 16384
DAMAGE = 18432
GROUND = 18688
MAX_TARGETS = 128
MAX_HITS = 16
TRIAL_ROOM = {'base_map': 64, 'challenge_id': 11, 'name': '原版试炼房'}

def _integer(value, minimum, maximum, name):
    if type(value) is int:
        if not minimum <= value <= maximum:
            raise ValueError(f'{name}须为 {minimum}–{maximum} 的整数')
    return value

def _multiplier(value, name):
    if type(value) in (int, float):
        if math.isfinite(value):
            if not 0.1 <= value <= 100:
                raise ValueError(f'{name}须为 0.1–100 倍')
    raw = struct.pack('<f', value)
    return struct.unpack('<f', raw)[0], struct.unpack('<I', raw)[0]

def prepare_monster_feature(action, params, hero, before, memory, base):
    if action not in MONSTER_ACTIONS:
        raise ValueError('未支持的怪物服务')
    if not isinstance(params, dict):
        raise ValueError('怪物服务参数无效')
    if before.get('hp', 0) <= 0 or before.get('actor_state') == 5:
        raise ValueError('当前角色已死亡，不能执行怪物服务')
    if params.get('expected_map_id', before['map_id']) != before['map_id']:
        raise ValueError('地图已经变化，请重新读取目标列表')
    scene = resolve_server_scene(memory, base, hero, before['map_id'])
    header = {128: before['map_id'], 132: scene, 136: 0, 140: 0, 144: before['x'] | before['y'] << 16, 148: 0, 152: 0, 156: 0, 160: 0, 164: 0}
    n = {'action': MONSTER_ACTIONS[action], 'name': action, 'before': before, 'value': 0, 'hero': hero, 'extra_header': header, 'extra_payload': {}}
    if action == 'remote_pickup':
        from game_world import _tree_binding
        from game_services import _decode
        tag = _integer(params.get('tag'), 1, 4294967295, '地面物品标识')
        binding = _tree_binding(memory, scene + 68, tag, maximum=65536)
        if not binding:
            raise ValueError('所选物品已不在当前地图')
        ground = memory.u32(binding + 20)
        if 65536 <= ground <= 2147483647:
            if ground & 3:
                raise OSError('地面物品绑定未确认')
        raw = memory.read(ground, 148)
        if struct.unpack_from('<I', raw, 92)[0] != tag:
            raise OSError('地面物品标识不符')
        item_id = struct.unpack_from('<I', raw)[0]
        kind = raw[36]
        if raw[86] & 1:
            item_id = _decode(item_id, memory.u32(base + 1894996))
            kind = _decode(kind, memory.read(base + 1894931, 1)[0])
        if type(params.get('item_id', item_id)) is not int or params.get('item_id', item_id) != item_id:
            raise ValueError('地面物品已经变化，请重新选择')
        if kind not in range(1, 18):
            raise ValueError('地面物品类型尚未核准')
        if memory.read(ground, 148) != raw or _tree_binding(memory, scene + 68, tag, maximum=65536) != binding:
            raise OSError('读取时地面物品发生变化')
        header.update({136: tag, 140: ground})
        n['extra_payload'][GROUND] = raw
        n.update(ground_tag=tag, ground_ptr=ground, ground_item_id=item_id, ground_type=kind)
        return n
    if action == 'create_challenge_room':
        base_map = params.get('base_map', 64)
        challenge = params.get('challenge_id', 11)
        if base_map != 64 or challenge != 11:
            raise ValueError('当前已核准原脚本的试炼房：模板 64、挑战 11')
        x = _integer(params.get('x', 100), 0, 8191, '进入横坐标')
        y = _integer(params.get('y', 100), 0, 8191, '进入纵坐标')
        attack, attack_bits = _multiplier(params.get('attack_multiplier', 1), '后续野怪攻击倍率')
        defence, defence_bits = _multiplier(params.get('defence_multiplier', 1), '后续野怪防御倍率')
        header.update({136: base_map, 140: challenge, 144: x, 148: y, 168: attack_bits, 172: defence_bits})
        n.update(base_map=base_map, challenge_id=challenge, x=x, y=y, attack_multiplier=attack, defence_multiplier=defence)
        return n
    radius = _integer(params.get('radius', 0), 0, 128, '秒杀范围（0 为当前全图）')
    snapshot = read_server_monsters(memory, base, hero, before['map_id'])
    handlers = params.get('monster_ids')
    if handlers is not None:
        if isinstance(handlers, list) and not len(handlers) > MAX_TARGETS and len(set(handlers)) == len(handlers):
            if any((type(value) is not int or not 0 < value <= 4294967295 for value in handlers)):
                raise ValueError('所选怪物必须是本次场景中至多 128 个互不重复的怪物 ID')
        selected = set(handlers)
    else:
        selected = None
    targets = [row for row in snapshot['monsters'] if row['hostile'] if selected is not None if row['id'] in selected if not radius if max(abs(row['x'] - before['x']), abs(row['y'] - before['y'])) <= radius]
    if selected is not None:
        if selected - {row['id'] for row in targets}:
            raise ValueError('所选怪物已移动、死亡、变成宠物或不在指定范围，请重新读取')
    expected = params.get('expected_monsters')
    if expected is not None:
        if not isinstance(expected, list) or selected is None or len(expected) != len(targets):
            raise ValueError('所选怪物预览信息不完整，请重新读取')
        actual = {row['id']: row for row in targets}
        if not any((not isinstance(row, dict) or row.get('id') not in actual or any((row.get(key) != actual[row['id']][key] for key in ('ptr', 'template_id'))) for row in expected)):
            if {row['id'] for row in expected} != selected:
                raise ValueError('所选怪物对象已被替换，请重新读取')
    if len(targets) > MAX_TARGETS:
        raise ValueError('一次最多结算 128 只怪物；请缩小范围或分批选择')
    for row in targets:
        vtable = memory.u32(row['ptr'])
        if base <= vtable < base + 3145728:
            if not memory.u32(vtable + 60) != base + 823536:
                continue
        raise ValueError('所选怪物使用尚未核准的独立伤害结算方法，请取消选择该怪物')
    header.update({136: len(targets), 140: radius})
    n['extra_payload'][TARGETS] = b''.join((struct.pack('<4I', row['id'], row['ptr'], row['template_id'], row['x'] | row['y'] << 16) for row in targets))
    n.update(targets=targets, monster_before=snapshot, radius=radius)
    return n

def post_confirm_monster_feature(before, after, n, result, memory, base):
    hero = n.get('hero')
    if hero is None:
        raise ValueError('怪物服务读回缺少当前角色身份')
    if n['name'] == 'create_challenge_room':
        try:
            scene = resolve_server_scene(memory, base, hero, after['map_id'])
            raw = memory.read(scene + 84, 8)
            challenge = memory.u32(scene + 232)
            actual_id, base_map = struct.unpack('<II', raw)
            ok = result.get('status') == 1 and after['map_id'] >= 1000 and actual_id & 65535 == after['map_id'] and base_map & 65535 == n['base_map'] and challenge == n['challenge_id'] and scene == result.get('monster_scene_ptr') and memory.u32(scene + 32) == 1 and memory.u32(scene + 228) == n['extra_header'][168] and memory.u32(scene + 224) == n['extra_header'][172]
        except (OSError, ValueError):
            ok = False
        if ok:
            return {**result, 'confirmed': ok, 'action': n['name'], 'before': before, 'after': after, 'message': f'原版试炼房已建立并进入（实例 {after['map_id']}）；后续野怪攻击 {n['attack_multiplier']:g} 倍、防御 {n['defence_multiplier']:g} 倍。' if ok else '', 'warning': ''}
        return {'confirmed': None, 'action': None, 'before': None, 'after': None, 'message': None, 'warning': '动态场景创建、初始化或进入未完整读回；请确认地图后重新读取，不能自动重复创建。'}
    if n['name'] == 'remote_pickup':
        from game_world import _tree_binding
        scene = resolve_server_scene(memory, base, hero, before['map_id'])
        removed = not _tree_binding(memory, scene + 68, n['ground_tag'], maximum=65536)
        if n['ground_type'] == 8:
            gained = after['gold'] + after['bound_gold'] - before['gold'] - before['bound_gold']
            changed = gained > 0
        else:
            count = lambda state: sum((row['count'] for row in state.get('inventory', []) if row['id'] == n['ground_item_id']))
            gained = count(after) - count(before)
            changed = gained == 1
        ok = result.get('status') == 1 and removed and changed
        if ok:
            return {**result, 'confirmed': ok, 'action': n['name'], 'before': before, 'after': after, 'tag': n['ground_tag'], 'item_id': n['ground_item_id'], 'quantity': gained, 'message': '远程拾取已按原版资格、容量和归属结算，并读回实际所得。' if ok else '', 'warning': ''}
        return {'confirmed': None, 'action': None, 'before': None, 'after': None, 'tag': None, 'item_id': None, 'quantity': None, 'message': None, 'warning': '物品归属、资格或库存未确认成功；未自动重复拾取。'}
    current = read_server_monsters(memory, base, hero, before['map_id'])
    by_id = {row['id']: row for row in current['monsters']}
    killed = []
    remaining = []
    for row in n['targets']:
        actual = by_id.get(row['id'])
        if actual is None or actual['ptr'] == row['ptr'] and actual['template_id'] == row['template_id'] and actual['hp'] == 0 and actual['state'] == 5:
            killed.append(row['id'])
        else:
            remaining.append(row['id'])
    ok = result.get('status') == 1 and not remaining
    if ok:
        return {**result, 'confirmed': ok, 'action': n['name'], 'before': before, 'after': after, 'monster_after': current, 'killed_ids': killed, 'remaining_ids': remaining, 'message': f'原版结算已读回击杀 {len(killed)}/{len(n['targets'])} 只怪物。', 'warning': ''}
    return {'confirmed': None, 'action': None, 'before': None, 'after': None, 'monster_after': None, 'killed_ids': None, 'remaining_ids': None, 'message': None, 'warning': '部分目标结算未确认（可能已移动、存在复活或特殊机制）；已停止，不会自动重复秒杀。'}

def emit_monster_features(c, page, base):
    '''Append fixed labels mf_clear/mf_challenge after the common broker gate.

    ESI=current authenticated Hero, EDI=HEADER; broker owns save/stale/finish.
    Four frame DWORDs at EBP-4..-10 are private to each operation.
    '''

    va = lambda address: base + address - 4194304
    def scene_guard():
        c.emit(b'\x0f\xb7F\x16;\x87')
        c.u32(128)
        c.branch(b'\x0f\x85', 'stale')
        c.emit(b'\x8b\r')
        c.u32(va(6085084))
        c.emit(b'\x85\xc9')
        c.branch(b'\x0f\x84', 'finish')
        c.emit(b'P')
        c.call(va(4566544))
        c.emit(b';\x87')
        c.u32(132)
        c.branch(b'\x0f\x85', 'stale')
        c.emit(b'\x89E\xf0')

    c.mark('mf_clear')
    scene_guard()
    c.emit(b'\x81\xbf')
    c.u32(136)
    c.u32(MAX_TARGETS)
    c.branch(b'\x0f\x87', 'finish')
    c.emit(b'\x81\xbf')
    c.u32(140)
    c.u32(128)
    c.branch(b'\x0f\x87', 'finish')
    c.emit(b'\x8bF\x12;\x87')
    c.u32(144)
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\xc7E\xfc\x00\x00\x00\x00')
    for offset in (0, 4, 8, 12, 16, 20, 24):
        c.emit(b'\xc7\x05')
        c.u32(page + DAMAGE + offset)
        c.u32(0)
    c.emit(b'\x8bF\x04\xa3')
    c.u32(page + DAMAGE + 8)
    c.mark('mf_next_target')
    c.emit(b'\x8bE\xfc;\x87')
    c.u32(136)
    c.branch(b'\x0f\x83', 'save')
    c.emit(b'\xc7E\xf8\x00\x00\x00\x00')
    c.mark('mf_hit')
    c.emit(b'\x8bE\xfc\xc1\xe0\x04\x05')
    c.u32(page + TARGETS)
    c.emit(b'\x8b\xd8')
    c.emit(b'\xff3\x8bM\xf0')
    c.call(va(4525120))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'mf_dead')
    c.emit(b';C\x04')
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x83x\x0c\x03')
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x8bP\x04;\x13')
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x0f\xb7P\x16;\x97')
    c.u32(128)
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x83\xb8')
    c.u32(400)
    c.emit(b'\x00')
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x89E\xf4\x8b\xc8')
    c.call(va(4490320))
    c.emit(b';C\x08')
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x8b]\xf4\x83{\x1c\x05')
    c.branch(b'\x0f\x84', 'mf_dead')
    c.emit(b'\x8bE\xfc\xc1\xe0\x04\x05')
    c.u32(page + TARGETS)
    c.emit(b'\x8bS\x12;P\x0c')
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x8b\x03\x81x<')
    c.u32(va(5017840))
    c.branch(b'\x0f\x85', 'mf_skipped')
    c.emit(b'\x8b\xcb')
    c.call(va(4490624))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'mf_skipped')
    c.emit(b'\x83}\xf8\x00')
    c.branch(b'\x0f\x84', 'mf_damage')
    c.emit(b';\x87')
    c.u32(148)
    c.branch(b'\x0f\x83', 'mf_skipped')
    c.mark('mf_damage')
    c.emit(b'\x89\x87')
    c.u32(148)
    c.emit(b'\x83}\xf8' + bytes([MAX_HITS]))
    c.branch(b'\x0f\x83', 'mf_skipped')
    c.emit(b'=\xff\xff\x00\x00')
    c.branch(b'\x0f\x86', 'mf_damage_ready')
    c.emit(b'\xb8\xff\xff\x00\x00')
    c.mark('mf_damage_ready')
    c.emit(b'f\xa3')
    c.u32(page + DAMAGE)
    c.push(page + DAMAGE)
    c.emit(b'\x8b\xcb')
    c.call(va(5017840))
    c.emit(b'\xffE\xf8\xff\x87')
    c.u32(160)
    c.branch(b'\xe9', 'mf_hit')
    c.mark('mf_dead')
    c.emit(b'\xff\x87')
    c.u32(156)
    c.branch(b'\xe9', 'mf_advance')
    c.mark('mf_skipped')
    c.emit(b'\xff\x87')
    c.u32(164)
    c.mark('mf_advance')
    c.emit(b'\xffE\xfc')
    c.branch(b'\xe9', 'mf_next_target')
    c.mark('mf_challenge')
    scene_guard()
    c.emit(b'\x83\xbf')
    c.u32(136)
    c.emit(b'@')
    c.branch(b'\x0f\x85', 'finish')
    c.emit(b'\x83\xbf')
    c.u32(140)
    c.emit(b'\x0b')
    c.branch(b'\x0f\x85', 'finish')
    for offset in (168, 172):
        c.emit(b'\x81\xbf')
        c.u32(offset)
        c.u32(1036831949)
        c.branch(b'\x0f\x82', 'finish')
        c.emit(b'\x81\xbf')
        c.u32(offset)
        c.u32(1120403456)
        c.branch(b'\x0f\x87', 'finish')
    c.emit(b'\x8b\r')
    c.u32(va(6085084))
    c.push(64)
    c.call(va(4566640))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'finish')
    c.emit(b'\x89\x87')
    c.u32(152)
    c.emit(b'\x8b\xd8\x83{ \x00')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x0f\xb7CX\x83\xf8@')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x0f\xb7CT=\xe8\x03\x00\x00')
    c.branch(b'\x0f\x82', 'stale')
    c.push(11)
    c.emit(b'\x8b\xcb')
    c.call(va(4549552))
    c.emit(b'\x83\xbb')
    c.u32(232)
    c.emit(b'\x0b')
    c.branch(b'\x0f\x85', 'stale')
    for source, destination in ((168, 228), (172, 224)):
        c.emit(b'\x8b\x87')
        c.u32(source)
        c.emit(b'\x89\x83')
        c.u32(destination)
    c.emit(b'\x0f\xb7CTP\xff\xb7')
    c.u32(148)
    c.emit(b'\xff\xb7')
    c.u32(144)
    c.native(va(5060832))
    c.branch(b'\xe9', 'save')
    c.mark('mf_remote_pickup')
    scene_guard()
    c.emit(b'\x80\xbe')
    c.u32(17572)
    c.emit(b'\x00')
    c.branch(b'\x0f\x85', 'finish')
    c.emit(b'\xff\xb7')
    c.u32(136)
    c.emit(b'\x8bM\xf0')
    c.call(va(4519232))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b';\x87')
    c.u32(140)
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\xd8VW\x8b\xf0\xbf')
    c.u32(page + GROUND)
    c.emit(b'\xb9%\x00\x00\x00\xfc\xf3\xa7_^')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\x87')
    c.u32(136)
    c.emit(b'\xa3')
    c.u32(page + 4624)
    c.push(page + 4608)
    c.emit(b'\x8b\xce')
    c.branch(b'\xe8', 'mf_remote_native')
    c.branch(b'\xe9', 'save')
    c.mark('mf_remote_native')
    c.emit(b'U\x8b\xecj\xff')
    c.push(va(5754748))
    c.emit(b'd\xa1\x00\x00\x00\x00P\x83\xec SVW\xa1')
    c.u32(va(6053888))
    c.emit(b'3\xc5P\x8dE\xf4d\xa3\x00\x00\x00\x00\x8b\xf9\x0f\xb7w\x16')
    c.emit(b'\xe9')
    c.u32(va(4818202) - (page + len(c.data) + 4))
    return ('mf_clear', 'mf_challenge', 'mf_remote_pickup'), dict(MONSTER_SIGNATURES)

# WARNING: Decompyle incomplete
