'''Current native owned-pet controls with scene and native-slot confirmation.

Only the original pet attack/rest toggle and original adjacent-tile recall are
executed. Fifteen slots work through the already verified summon lifecycle.
This module does not manufacture or persist pet attributes.
'''

from __future__ import annotations
import struct
from game_navigation import read_server_monsters, resolve_server_scene
PET_ACTIONS = {'set_pet_mode': 20, 'recall_pets': 21}
PET_SIGNATURES = {4827133: bytes.fromhex('8b4df464890d'), 4827629: bytes.fromhex('8b45e483c004')}
PET_DATA = 15872

def read_pets(memory, base, hero, map_id):
    snapshot = read_server_monsters(memory, base, hero, map_id)
    rows = [row for row in snapshot['monsters'] if row['master_ptr'] == hero]
    if len(rows) > 15:
        raise OSError('当前角色拥有超过已核准的15只宠物')
    return {'scene_ptr': snapshot['scene_ptr'], 'pets': rows, 'verified': True}

def prepare_pet_feature(action, params, hero, before, memory, base):
    if before['hp'] <= 0 or before['actor_state'] == 5:
        raise ValueError('死亡状态不能控制宠物')
    snapshot = read_pets(memory, base, hero, before['map_id'])
    pets = snapshot['pets']
    if not pets:
        raise ValueError('当前地图没有本角色的召唤宠物')
    if any((not row['alive'] or row['state'] not in (0, 2) for row in pets)):
        raise ValueError('部分宠物尚未进入稳定的攻击/休息状态，请稍后重新读取')
    desired = params.get('value', 2)
    if action == 'set_pet_mode':
        if type(desired) is not int or desired not in (0, 2):
            raise ValueError('原版宠物模式只能选择0（休息）或2（攻击）')
    header = {176: before['map_id'], 180: snapshot['scene_ptr'], 184: len(pets), 188: desired if action == 'set_pet_mode' else 0, 192: before['x'] | before['y'] << 16, 196: 0, 200: 0, 204: 0}
    payload = b''.join((struct.pack('<8I', r['id'], r['ptr'], r['template_id'], r['state'], r['x'] | r['y'] << 16, r['hp'], r['master_ptr'], 0) for r in pets))
    return {'action': PET_ACTIONS[action], 'name': action, 'before': before, 'value': 0, 'hero': hero, 'pets_before': snapshot, 'desired': desired, 'extra_header': header, 'extra_payload': {PET_DATA: payload}}

def post_confirm_pet_feature(before, after, n, result, memory, base):
    snapshot = read_pets(memory, base, n['hero'], after['map_id'])
    by_id = {row['id']: row for row in snapshot['pets']}
    expected = n['pets_before']['pets']
    same = after['map_id'] == before['map_id'] and len(by_id) == len(expected) and all((row['id'] in by_id and by_id[row['id']]['ptr'] == row['ptr'] and by_id[row['id']]['template_id'] == row['template_id'] for row in expected))
    if n['name'] == 'set_pet_mode':
        ok = same and all((row['state'] == n['desired'] for row in by_id.values()))
        message = f'已确认{len(expected)}只宠物切换为{'攻击' if n['desired'] == 2 else '休息'}模式。'
    else:
        ok = same and all((max(abs(row['x'] - after['x']), abs(row['y'] - after['y'])) <= 1 for row in by_id.values()))
        message = f'已按原版可通行相邻位置召回{len(expected)}只宠物。'
    ok = ok and result.get('status') == 1
    if ok:
        return {**result, 'confirmed': ok, 'action': n['name'], 'before': before, 'after': after, 'pets_after': snapshot, 'message': message if ok else '', 'warning': ''}
    return {'confirmed': None, 'action': None, 'before': None, 'after': None, 'pets_after': None, 'message': None, 'warning': '宠物身份、模式或召回位置尚未完整确认；已停止，不会自动重复切换。'}

def emit_pet_features(c, page, base):
    va = lambda p: base + p - 4194304
    c.mark('pf_guard')
    c.emit(b'\x0f\xb7F\x16;\x87')
    c.u32(176)
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bF\x12;\x87')
    c.u32(192)
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x83\xbf')
    c.u32(184)
    c.emit(b'\x01')
    c.branch(b'\x0f\x82', 'finish')
    c.emit(b'\x83\xbf')
    c.u32(184)
    c.emit(b'\x0f')
    c.branch(b'\x0f\x87', 'finish')
    c.emit(b'\x8b\r')
    c.u32(va(6085084))
    c.emit(b'\x85\xc9')
    c.branch(b'\x0f\x84', 'finish')
    c.emit(b'\xff\xb7')
    c.u32(176)
    c.call(va(4566544))
    c.emit(b';\x87')
    c.u32(180)
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x89E\xf0\xc7E\xfc\x00\x00\x00\x00')
    c.mark('pf_scene_loop')
    c.emit(b'\x8bE\xfc;\x87')
    c.u32(184)
    c.branch(b'\x0f\x83', 'pf_slots')
    c.emit(b'\xc1\xe0\x05\x05')
    c.u32(page + PET_DATA)
    c.emit(b'\x8b\xd8')
    c.emit(b'\xff3\x8bM\xf0')
    c.call(va(4525120))
    c.emit(b';C\x04')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b'\x83x\x0c\x03')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'9\xb0')
    c.u32(400)
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bP\x1c;S\x0c')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bP\x12;S\x10')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\xc8')
    c.call(va(4490320))
    c.emit(b';C\x08')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\xffE\xfc')
    c.branch(b'\xe9', 'pf_scene_loop')
    c.mark('pf_slots')
    c.emit(b'\xc7E\xfc\x00\x00\x00\x00')
    c.emit(b'\xc7\x87')
    c.u32(196)
    c.u32(0)
    c.emit(b'\xc7\x87')
    c.u32(200)
    c.u32(4294967295)
    c.mark('pf_slot_loop')
    c.emit(b'\x83}\xfc\x0f')
    c.branch(b'\x0f\x83', 'pf_ready')
    c.emit(b'\xffu\xfc')
    c.native(va(4608080))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'pf_slot_next')
    c.emit(b'3\xc9\xba')
    c.u32(page + PET_DATA)
    c.mark('pf_match')
    c.emit(b';\x8f')
    c.u32(184)
    c.branch(b'\x0f\x83', 'stale')
    c.emit(b';B\x04')
    c.branch(b'\x0f\x84', 'pf_found')
    c.emit(b'A\x83\xc2 ')
    c.branch(b'\xe9', 'pf_match')
    c.mark('pf_found')
    c.emit(b'\x0f\xab\x8f')
    c.u32(196)
    c.branch(b'\x0f\x82', 'stale')
    c.emit(b'\x83\xbf')
    c.u32(200)
    c.emit(b'\xff')
    c.branch(b'\x0f\x85', 'pf_slot_next')
    c.emit(b'\x8b@\x1c\x89\x87')
    c.u32(200)
    c.mark('pf_slot_next')
    c.emit(b'\xffE\xfc')
    c.branch(b'\xe9', 'pf_slot_loop')
    c.mark('pf_ready')
    c.emit(b'\x8b\x8f')
    c.u32(184)
    c.emit(b'\xb8\x01\x00\x00\x00\xd3\xe0H;\x87')
    c.u32(196)
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x83\x7f\x14\x15')
    c.branch(b'\x0f\x84', 'pf_recall')
    c.emit(b'\x8b\x87')
    c.u32(188)
    c.emit(b'\x83\xf8\x00')
    c.branch(b'\x0f\x84', 'pf_mode')
    c.emit(b'\x83\xf8\x02')
    c.branch(b'\x0f\x85', 'finish')
    c.mark('pf_mode')
    c.emit(b';\x87')
    c.u32(200)
    c.branch(b'\x0f\x85', 'pf_toggle_once')
    c.push(page + 4608)
    c.native(va(4826880))
    c.mark('pf_toggle_once')
    c.push(page + 4608)
    c.native(va(4826880))
    c.branch(b'\xe9', 'save')
    c.mark('pf_recall')
    c.push(page + 4608)
    c.native(va(4827168))
    c.branch(b'\xe9', 'save')
    return 'pf_guard', dict(PET_SIGNATURES)

# WARNING: Decompyle incomplete
