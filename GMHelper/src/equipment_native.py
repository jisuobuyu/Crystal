'''Audited 3.11.01 ItemAttrib workbench, private Hero request-thread broker.

No function opens a process. Host callers supply their fingerprint-verified
memory and authenticated dispatcher. Every mutation checks the full immutable
0x60 item snapshot before native decode, staging and ItemUpdate/save requests.
'''

from __future__ import annotations
import copy
import secrets
import struct
from game_services import _decode
from game_world import decode_quality
from affix_extensions import (AffixBroker, _Code, HEADER, ITEM_SNAPSHOT, COMMANDS, ITEM_CODE, IDENTIFY_CODE, TRANSFER_CODE, CLONE_CODE, STOCK_CODE, STORAGE_CODE, EXPECTED, _meta, PAGE_SIZE, k32, _check)
ITEM_STAGE = 15616
TRANSFER_ITEM_SNAPSHOT = 14848
POTENTIAL_RULES = 14336
STOCK_ITEMS = 40960
STOCK_PACKET = 37888
STOCK_VECTOR = 38144
STOCK_OBJECTS = 38400
STOCK_RECORD_SIZE = 104
STOCK_BAG_SNAPSHOT = 49408
STOCK_OPERATIONS = {'decompose': {'id': 1, 'entry': 4840224, 'min': 1, 'max': 1, 'label': '原版分解'}, 'reroll': {'id': 2, 'entry': 4841904, 'min': 2, 'max': 2, 'label': '乾坤原版洗炼'}, 'strengthen': {'id': 3, 'entry': 4841904, 'min': 2, 'max': 2, 'label': '精华原版强化'}, 'combine_essence': {'id': 4, 'entry': 4841904, 'min': 1, 'max': 1, 'label': '20 精华合成'}, 'refine': {'id': 5, 'entry': 4856992, 'min': 1, 'max': 5, 'label': '原版炼化'}, 'cube': {'id': 6, 'entry': 4825856, 'min': 1, 'max': 8, 'label': '原版制作 / 合成'}, 'craft': {'id': 7, 'entry': 4862624, 'min': 1, 'max': 80, 'label': '原版手工装备制作'}, 'talent_stone': {'id': 8, 'entry': None, 'min': 1, 'max': 80, 'label': '原版匠人天赋石合成（专用配方）'}}
TALENT_STONE_RECIPES = [{'id': 101 + i, 'input_id': item_id, 'output_id': output_id, 'count': 5, 'money': 5000 * 4 ** i, 'input_name': name, 'output_name': output_name} for i, (item_id, output_id, name, output_name) in enumerate([(1521, 1525, '天赋石碎片', '天赋石晶体'), (1525, 1526, '天赋石晶体', '瑕疵的天赋石'), (1526, 1527, '瑕疵的天赋石', '天赋石'), (1527, 1528, '天赋石', '完美的天赋石'), (1528, 1529, '完美的天赋石', '璀璨的天赋石')])]
STOCK_SIGNATURES = {4840224: bytes.fromhex('558bec81ecc0000000'), 4841904: bytes.fromhex('558bec6aff68'), 4856992: bytes.fromhex('558bec83e4f06aff68'), 4825856: bytes.fromhex('558bec6aff68'), 4862624: bytes.fromhex('558bec6aff68'), 4709104: bytes.fromhex('558bec83ec78a100605c00'), 4709632: bytes.fromhex('558bec'), 4729632: bytes.fromhex('558bec8b450883ec2053'), 4717776: bytes.fromhex('558bec6aff6864b95700'), 4644144: bytes.fromhex('558bec83ec08b8abaaaa')}
STORAGE_SIGNATURES = {4821136: bytes.fromhex('558bec6aff68'), 4739664: bytes.fromhex('558bec5356578bb978420000'), 4739440: bytes.fromhex('558bec568bf10fb68682010000')}
POTENTIAL_DEFINITIONS = [{'id': 0, 'name': '坚韧', 'level': 1, 'types': [2, 6, 7, 14, 15], 'attribs': [{'id': 2, 'value': 20}]}, {'id': 1, 'name': '坚毅', 'level': 2, 'types': [2, 6, 7, 14, 15], 'attribs': [{'id': 2, 'value': 40}]}, {'id': 2, 'name': '刚毅', 'level': 3, 'types': [2, 6, 7, 14, 15], 'attribs': [{'id': 2, 'value': 60}]}, {'id': 3, 'name': '锋利', 'level': 1, 'types': [7], 'attribs': [{'id': 1, 'value': 20}]}, {'id': 4, 'name': '磨砻', 'level': 3, 'types': [7], 'attribs': [{'id': 1, 'value': 30}]}, {'id': 5, 'name': '立断', 'level': 5, 'types': [7], 'attribs': [{'id': 1, 'value': 40}]}, {'id': 6, 'name': '专注', 'level': 3, 'types': [6, 17], 'attribs': [{'id': 3, 'value': 5}, {'id': 4, 'value': 1}]}, {'id': 7, 'name': '会心', 'level': 4, 'types': [6, 17], 'attribs': [{'id': 3, 'value': 5}, {'id': 4, 'value': 3}]}, {'id': 8, 'name': '狂暴', 'level': 5, 'types': [6, 17], 'attribs': [{'id': 3, 'value': 5}, {'id': 4, 'value': 5}]}, {'id': 9, 'name': '轻舞', 'level': 5, 'types': [9], 'attribs': [{'id': 1, 'value': 5}, {'id': 5, 'value': 1}]}, {'id': 10, 'name': '飞燕', 'level': 6, 'types': [9], 'attribs': [{'id': 1, 'value': 10}, {'id': 5, 'value': 2}]}, {'id': 11, 'name': '锋利', 'level': 1, 'types': [9], 'attribs': [{'id': 1, 'value': 5}]}, {'id': 12, 'name': '磨砻', 'level': 2, 'types': [9], 'attribs': [{'id': 1, 'value': 7}]}, {'id': 13, 'name': '立断', 'level': 3, 'types': [9], 'attribs': [{'id': 1, 'value': 10}]}, {'id': 14, 'name': '无痕', 'level': 4, 'types': [9], 'attribs': [{'id': 1, 'value': 13}]}, {'id': 15, 'name': '无锋', 'level': 5, 'types': [9], 'attribs': [{'id': 1, 'value': 15}]}, {'id': 16, 'name': '破军', 'level': 5, 'types': [9], 'attribs': [{'id': 1, 'value': 18}]}, {'id': 17, 'name': '碎尘', 'level': 6, 'types': [9], 'attribs': [{'id': 1, 'value': 20}]}, {'id': 18, 'name': '吸星', 'level': 5, 'types': [9], 'attribs': [{'id': 6, 'value': 10}]}, {'id': 19, 'name': '嗜血', 'level': 6, 'types': [9], 'attribs': [{'id': 6, 'value': 12}]}, {'id': 20, 'name': '会心', 'level': 5, 'types': [9], 'attribs': [{'id': 3, 'value': 5}]}, {'id': 21, 'name': '狂暴', 'level': 6, 'types': [9], 'attribs': [{'id': 3, 'value': 5}, {'id': 4, 'value': 7}]}, {'id': 22, 'name': '杀戮', 'level': 6, 'types': [9], 'attribs': [{'id': 3, 'value': 7}, {'id': 4, 'value': 5}]}, {'id': 23, 'name': '麻痹', 'level': 5, 'types': [9], 'attribs': [{'id': 8, 'value': 4}, {'id': 1, 'value': 5}]}, {'id': 24, 'name': '石化', 'level': 6, 'types': [9], 'attribs': [{'id': 8, 'value': 8}, {'id': 1, 'value': 8}]}, {'id': 25, 'name': '磐石', 'level': 5, 'types': [6], 'attribs': [{'id': 9, 'value': 1}]}, {'id': 26, 'name': '泰山', 'level': 6, 'types': [6], 'attribs': [{'id': 9, 'value': 3}]}, {'id': 27, 'name': '朱蟾', 'level': 5, 'types': [7], 'attribs': [{'id': 10, 'value': 2}]}, {'id': 28, 'name': '伏石', 'level': 5, 'types': [7], 'attribs': [{'id': 11, 'value': 2}]}, {'id': 29, 'name': '五毒', 'level': 6, 'types': [7], 'attribs': [{'id': 10, 'value': 4}]}, {'id': 30, 'name': '迁山', 'level': 6, 'types': [7], 'attribs': [{'id': 11, 'value': 4}]}, {'id': 31, 'name': '辰砂', 'level': 4, 'types': [9], 'attribs': [{'id': 6, 'value': 8}]}, {'id': 32, 'name': '锋利', 'level': 1, 'types': [3, 5, 4, 16, 17], 'attribs': [{'id': 1, 'value': 20}]}, {'id': 33, 'name': '磨砻', 'level': 3, 'types': [3, 5, 4, 16, 17], 'attribs': [{'id': 1, 'value': 30}]}, {'id': 34, 'name': '立断', 'level': 5, 'types': [3, 5, 4, 16, 17], 'attribs': [{'id': 1, 'value': 40}]}]
FIELD_NAMES = {1: 'max_dc', 2: 'max_mc', 3: 'max_sc', 4: 'max_ac', 5: 'max_mac', 6: 'lucky', 7: 'accuracy', 8: 'agility', 9: 'quality', 10: 'locked', 11: 'remove_requirements', 12: 'refine_count', 13: 'refine_limit', 14: 'require_packed', 15: 'require_value', 16: 'sex', 17: 'potential_id', 18: 'potential_level', 19: 'potential_change_count', 20: 'weight', 21: 'weapon_growth'}
WEAPON_GROWTH_THRESHOLDS = (50, 250, 600, 1500, 2200, 4000, 8000, 16000, 35000)

def weapon_growth_level(value):
    level = 0
    for threshold in WEAPON_GROWTH_THRESHOLDS:
        if value < threshold:
            break
        level += 1
    return level

FIELDS = {1: (38, 2, 6089296, (2, 3, 4, 5, 6, 7, 9, 14, 15, 16)), 2: (54, 2, 6089284, (2, 3, 4, 5, 6, 7, 9, 14, 15, 16)), 3: (50, 2, 6089252, (2, 3, 4, 5, 6, 7, 9, 14, 15, 16)), 4: (42, 2, 6089256, (2, 4, 6, 7, 14, 15, 16)), 5: (46, 2, 6089268, (2, 4, 6, 7, 14, 15, 16)), 6: (24, 1, 6089238, (3,)), 7: (27, 1, 6089255, (3, 9)), 8: (26, 1, 6089259, (3,)), 20: (32, 1, 6089234, (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17))}
KEYS = {'flags': (30, 1, 6089258), 'quality_code': (84, 2, 6089232), 'require_packed': (33, 1, 6089242), 'require_value': (34, 1, 6089239), 'sex': (35, 1, 6089270), 'refine_packed': (25, 1, 6085059), 'growth_packed': (64, 4, 6089236), 'legacy_identify_packed': (68, 4, 6089288), 'potential_packed': (72, 4, 6089304)}
ITEM_SIGNATURES = {5063424: bytes.fromhex('558bec83ec60568bf1f6465601'), 5064160: bytes.fromhex('568bf1f6465601'), 4410992: bytes.fromhex('558bec5153568bf233db8bd1'), 4772048: bytes.fromhex('558bec83ec30'), 4767952: bytes.fromhex('558bec6aff6829c35700')}
_SIGNATURE_RELOCATIONS = {4767952: 6, 4709104: 7, 4717776: 6}

def _signature_for_base(address, prefix, base):
    offset = _SIGNATURE_RELOCATIONS.get(address)
    if offset is None or base == 4194304:
        return prefix
    expected = bytearray(prefix)
    target = struct.unpack_from('<I', expected, offset)[0] + base - 4194304
    struct.pack_into('<I', expected, offset, target)
    return bytes(expected)

_UPGRADE_POOL = {9: (0, 0, 0, 1, 1, 1, 3, 3, 3, 6, 6, 6, 6, 6, 6, 6), 5: (0, 1, 3), 4: (2, 2, 2, 2, 4, 4, 4, 4, 0, 1, 3), 3: (0, 0, 0, 3, 3, 3, 1, 1, 1, 6, 6, 6, 6, 6, 6, 6, 6, 7, 5), 2: (2, 2, 2, 2, 4, 4, 4, 4, 0, 3, 1), 7: (2, 2, 2, 2, 4, 4, 4, 4, 0, 3, 1), 14: (2, 2, 2, 2, 4, 4, 4, 4, 0, 3, 1), 15: (2, 2, 2, 2, 4, 4, 4, 4, 0, 3, 1), 16: (2, 2, 2, 2, 4, 4, 4, 4, 0, 3, 1), 6: (2, 2, 2, 2, 2, 2, 2, 2, 4, 4, 4, 4, 4, 4, 4, 4, 0, 3, 1)}
_UPGRADE_FIELDS = {0: 'max_dc', 1: 'max_mc', 2: 'max_ac', 3: 'max_sc', 4: 'max_mac', 5: 'lucky', 6: 'accuracy', 7: 'agility'}

def _number(value, low, high, name):
    if type(value) is int:
        if not low <= value <= high:
            raise ValueError(f'{name}需要是 {low}–{high} 的整数')
    return value

def read_codec_keys(memory, base):
    values = {}
    for offset, width, address, *_ in list(FIELDS.values()) + list(KEYS.values()):
        if address in values:
            continue
        values[address] = int.from_bytes(memory.read(base + address - 4194304, 2 if address in (6089236, 6089288, 6089304) else width), 'little')
    values[6089244] = memory.u32(base + 6089244 - 4194304)
    return values

def decode_item_properties(raw, item_type, codec_keys=None):
    if not isinstance(raw, (bytes, bytearray)) or len(raw) != 96:
        raise ValueError('装备属性快照不完整')
    encoded = bool(raw[86] & 1)
    def field(offset, width, address):
        value = int.from_bytes(raw[offset:offset + width], 'little')
        if encoded:
            if not isinstance(codec_keys, dict) or address not in codec_keys:
                raise ValueError('加密装备字段尚未核准')
            value = _decode(value, codec_keys[address])
        return value & (1 << 8 * width) - 1

    result = {'verified': True, 'base_verified': True}
    allowed = []
    for identity, (offset, width, address, kinds) in FIELDS.items():
        if item_type in kinds:
            name = FIELD_NAMES[identity]
            result[name] = field(offset, width, address)
            allowed.append(name)
    for name, arguments in KEYS.items():
        result[name] = field(*arguments)
    growth_val = result['growth_packed'] & 65535
    if item_type == 9:
        result['weapon_growth'] = growth_val
        result['weapon_growth_level'] = weapon_growth_level(growth_val)
        result['weapon_growth_verified'] = True
        allowed.append('weapon_growth')
    result.update(allowed_base_fields=allowed, quality=decode_quality(result['quality_code']), quality_verified=True, locked=bool(result['flags'] & 4), locked_verified=True, requirements_verified=True)
    result.update(refine_count=result['refine_packed'] & 15, refine_limit=result['refine_packed'] >> 4, refine_verified=True, legacy_identify_count=result['legacy_identify_packed'] >> 30, legacy_identify_active=result['legacy_identify_packed'] >> 28 & 3, legacy_identify_verified=True)
    packed = result['potential_packed']
    code = packed & 255
    result.update(potential_verified=code <= len(POTENTIAL_DEFINITIONS), potential_id=code - 1 if code else None, potential_level=packed >> 8 & 255, potential_change_count=packed >> 16 & 15, potential_enabled=bool(packed), identified_verified=False)
    return result

def original_upgrade_changes(row, target_quality, rng=None):
    '''Current module_up mustUpgradeItem allocation, sampled once per plan.

    The original Lua algorithm chooses a weighted attribute, then 1..remaining
    points, repeating until the exact budget is consumed (100-loop cap). This
    function derives values from that current script; actual ItemAttrib codec,
    storage, synchronization and save execute in the native broker.
    '''

    target_quality = _number(target_quality, 0, 8, '品质星数')
    properties = row.get('properties', {})
    if not (properties.get('base_verified') and properties.get('quality_verified')):
        raise ValueError('原版强化需要先确认基础属性与品质')
    current = properties['quality']
    if target_quality <= current:
        raise ValueError('原版随机强化的目标品质需要高于当前品质')
    pool = _UPGRADE_POOL.get(row['item_type'])
    if not pool:
        raise ValueError('这个部位没有原版随机强化规则')
    rng = rng or secrets.SystemRandom()
    remaining = target_quality - current
    changes = {'quality': target_quality}
    allocated = {}
    while remaining:
        name = _UPGRADE_FIELDS[rng.choice(pool)]
        addition = rng.randint(1, remaining)
        value = changes.get(name, properties[name]) + addition
        identity = next((k for k, n in FIELD_NAMES.items() if n == name))
        maximum = (1 << FIELDS[identity][1] * 8) - 1
        if value > maximum:
            raise ValueError('当前基础属性已接近原版字段上限，随机强化不能安全增加')
        changes[name] = value
        allocated[name] = allocated.get(name, 0) + addition
        remaining -= addition
    return changes, allocated

def validate_item_edit(request, equipment):
    if isinstance(request, dict):
        if set(request) - {'tag', 'changes', 'upgrade_mode', 'expected_item'}:
            raise ValueError('装备基础修改参数包含未知字段')
    tag = _number(request.get('tag'), 1, 4294967295, '装备标识')
    rows = equipment.get('items', []) if isinstance(equipment, dict) else []
    selected = [row for row in rows if row.get('tag') == tag]
    if len(selected) != 1:
        raise ValueError('选中的装备已不在本人主背包')
    row = selected[0]
    if request.get('expected_item') != row.get('selector', {}).get('raw_item_snapshot'):
        raise ValueError('装备属性已变化，请重新读取')
    changes = copy.deepcopy(request.get('changes'))
    if not isinstance(changes, dict) or not changes or set(changes) - set(FIELD_NAMES.values()):
        raise ValueError('请选择已核准的装备基础能力')
    upgrade_mode = request.get('upgrade_mode', 'preserve')
    if upgrade_mode not in ('preserve', 'original_random'):
        raise ValueError('请选择保留原基础或原版随机强化')
    allocated = {}
    if upgrade_mode == 'original_random':
        if set(changes) != {'quality'}:
            raise ValueError('原版随机强化不能与手工基础属性同时提交')
        changes, allocated = original_upgrade_changes(row, changes['quality'])
    commands = []
    for name, value in changes.items():
        identity = next((key for key, field_name in FIELD_NAMES.items() if field_name == name))
        if identity in FIELDS:
            _, width, _, kinds = FIELDS[identity]
            if row['item_type'] not in kinds:
                raise ValueError('这个装备部位不能修改该基础字段')
            _number(value, 0, (1 << width * 8) - 1, name)
        elif identity == 9:
            _number(value, 0, 8, '品质星数')
        elif identity in (12, 13):
            _number(value, 0, 15, name)
        elif identity == 14:
            _number(value, 0, 132, name)
            if value & 15 > 4 or value & 240 not in (0, 16, 128):
                raise ValueError('穿戴门槛职业编码尚未核准')
        elif identity == 15:
            _number(value, 0, 255, name)
        elif identity == 16:
            _number(value, 0, 2, name)
        elif identity == 17:
            if value is not None:
                _number(value, 0, len(POTENTIAL_DEFINITIONS) - 1, name)
            value = 0 if value is None else value + 1
        elif identity == 18:
            _number(value, 0, 255, name)
        elif identity == 19:
            _number(value, 0, 15, name)
        elif identity == 21:
            if row['item_type'] != 9:
                raise ValueError('只有武器部位支持修改武器成长值')
            _number(value, 0, 65535, '武器成长值')
        else:
            if type(value) is not bool or identity == 11 and not value:
                raise ValueError('锁定和解除限制参数必须是开关')
            value = int(value)
        commands.append((identity, value))
        continue
    if {'refine_count', 'refine_limit'} & set(changes):
        props = row.get('properties', {})
        if not props.get('refine_verified') or changes.get('refine_count', props['refine_count']) > changes.get('refine_limit', props['refine_limit']):
            raise ValueError('已用潜能改变次数不能超过上限')
    if 'remove_requirements' in changes and {'sex', 'require_value', 'require_packed'} & set(changes):
        raise ValueError('解除要求不能与手工恢复要求同时提交')
    if {'potential_id', 'potential_level', 'potential_change_count'} & set(changes):
        props = row.get('properties', {})
        if not props.get('potential_verified'):
            raise ValueError('装备现有潜能编码未适配，不能改写')
        identity = changes.get('potential_id', props['potential_id'])
        level = changes.get('potential_level', props['potential_level'])
        if identity is not None:
            definition = POTENTIAL_DEFINITIONS[identity]
            if row['item_type'] not in definition['types'] or level < definition['level']:
                raise ValueError('潜能类型不适用这个部位，或潜能等级低于该属性要求')
    commands.sort()
    return {**copy.deepcopy(row['selector']), 'item_changes': copy.deepcopy(changes), 'item_commands': commands, 'expected_before_properties': copy.deepcopy(row.get('properties', {})), 'upgrade_mode': upgrade_mode, 'upgrade_allocated': allocated}

def build_item_mutation(page, base):
    va = lambda value: base + value - 4194304
    c = _Code(page + ITEM_CODE)
    c.emit(b'U\x8b\xec\x83\xec\x0cSVW\x89]\xfc')
    c.emit(b';_X')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'QVW\x8b\xf3\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bG(\x85\xc0')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x83\xf8' + bytes([len(FIELD_NAMES)]))
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x89E\xf8\xc7E\xf4\x00\x00\x00\x00\xbe')
    c.u32(page + COMMANDS)
    c.mark('check')
    c.emit(b'\x8b\x06;E\xf4')
    c.branch(b'\x0f\x86', 'reject')
    c.emit(b'\x89E\xf4')
    for identity in FIELD_NAMES:
        c.emit(b'\x83\xf8' + bytes([identity]))
        c.branch(b'\x0f\x84', 'check_' + str(identity))
    c.branch(b'\xe9', 'reject')
    for identity in FIELD_NAMES:
        c.mark('check_' + str(identity))
        maximum = (1 << 8 * FIELDS[identity][1]) - 1 if identity in FIELDS else {9: 8, 10: 1, 11: 1, 12: 15, 13: 15, 14: 132, 15: 255, 16: 2, 17: 35, 18: 255, 19: 15, 21: 65535}[identity]
        c.emit(b'\x81~\x04')
        c.u32(maximum)
        c.branch(b'\x0f\x87', 'reject')
        if identity in FIELDS:
            c.emit(b'\x8bG ')
            for kind in FIELDS[identity][3]:
                c.emit(b'\x83\xf8' + bytes([kind]))
                c.branch(b'\x0f\x84', 'checked')
            c.branch(b'\xe9', 'reject')
        elif identity == 11:
            c.emit(b'\x83~\x04\x01')
            c.branch(b'\x0f\x85', 'reject')
        elif identity == 14:
            c.emit(b'\x8bF\x04\x8b\xc8\x83\xe1\x0f\x83\xf9\x04')
            c.branch(b'\x0f\x87', 'reject')
            c.emit(b'\x83\xe0\xf0\x85\xc0')
            c.branch(b'\x0f\x84', 'checked')
            c.emit(b'\x83\xf8\x10')
            c.branch(b'\x0f\x84', 'checked')
            c.emit(b'=\x80\x00\x00\x00')
            c.branch(b'\x0f\x85', 'reject')
        elif identity == 21:
            c.emit(b'\x83\x7f \t')
            c.branch(b'\x0f\x85', 'reject')
        c.branch(b'\xe9', 'checked')
        continue
    c.mark('checked')
    c.emit(b'\x83\xc6\x08\xffM\xf8')
    c.branch(b'\x0f\x85', 'check')
    c.emit(b'QVW\x8b\xf3\xbf')
    c.u32(page + ITEM_STAGE)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa5_^Y\xbb')
    c.u32(page + ITEM_STAGE)
    c.emit(b'\x8b\xcb')
    c.call(va(5064160))
    c.emit(b'\x8bG(\x89E\xf8\xc7E\xf4\x00\x00\x00\x00\xbe')
    c.u32(page + COMMANDS)
    c.mark('write')
    c.emit(b'\x8b\x06')
    for identity in FIELD_NAMES:
        c.emit(b'\x83\xf8' + bytes([identity]))
        c.branch(b'\x0f\x84', 'write_' + str(identity))
    c.branch(b'\xe9', 'reject')
    for identity in FIELD_NAMES:
        c.mark('write_' + str(identity))
        if identity in FIELDS:
            offset, width, _, _ = FIELDS[identity]
            c.emit(b'\x8bF\x04' + (b'\x88C' if width == 1 else b'f\x89C') + bytes([offset]))
        elif identity == 9:
            c.emit(b'\x8bV\x043\xc9')
            c.call(va(4410992))
            c.emit(b'f\x89CT')
        elif identity == 10:
            c.emit(b'\x80c\x1e\xfb\x83~\x04\x00')
            c.branch(b'\x0f\x84', 'write_next')
            c.emit(b'\x80K\x1e\x04')
        elif identity == 11:
            c.emit(b'\xc6C!\x80\xc6C"\x00\xc6C#\x00')
        elif identity == 12:
            c.emit(b'\x83M\xf4\x01\x80c\x19\xf0\x8bF\x04\x08C\x19')
        elif identity == 13:
            c.emit(b'\x83M\xf4\x01\x80c\x19\x0f\x8bF\x04\xc0\xe0\x04\x08C\x19')
        elif identity in (14, 15, 16):
            c.emit(b'\x8bF\x04\x88C' + bytes([{14: 33, 15: 34, 16: 35}[identity]]))
        elif identity in (17, 18):
            c.emit(b'\x83M\xf4\x02\x8bF\x04\x88C' + bytes([72 if identity == 17 else 73]))
        elif identity == 21:
            c.emit(b'\x8bF\x04f\x89C@')
        else:
            c.emit(b'\x83M\xf4\x02\x81cH\xff\xff\xf0\xff\x8bF\x04\xc1\xe0\x10\tCH')
        c.branch(b'\xe9', 'write_next')
        continue
    c.mark('write_next')
    c.emit(b'\x83\xc6\x08\xffM\xf8')
    c.branch(b'\x0f\x85', 'write')
    c.emit(b'\xf6E\xf4\x01')
    c.branch(b'\x0f\x84', 'check_potential')
    c.emit(b'\x0f\xb6C\x19\x8b\xc8\x83\xe0\x0f\xc1\xe9\x04;\xc1')
    c.branch(b'\x0f\x87', 'reject')
    c.mark('check_potential')
    c.emit(b'\xf6E\xf4\x02')
    c.branch(b'\x0f\x84', 'stage_done')
    c.emit(b'\x0f\xb6CH\x85\xc0')
    c.branch(b'\x0f\x84', 'stage_done')
    c.emit(b'\xbe')
    c.u32(page + POTENTIAL_RULES)
    c.emit(b'\xb9')
    c.u32(len(POTENTIAL_DEFINITIONS))
    c.mark('potential_lookup')
    c.emit(b';\x06')
    c.branch(b'\x0f\x84', 'potential_found')
    c.emit(b'\x83\xc6\x0cI')
    c.branch(b'\x0f\x85', 'potential_lookup')
    c.branch(b'\xe9', 'reject')
    c.mark('potential_found')
    c.emit(b'\x0f\xb6CI;F\x04')
    c.branch(b'\x0f\x82', 'reject')
    c.emit(b'\x8bO \xba\x01\x00\x00\x00\xd3\xe2\x85V\x08')
    c.branch(b'\x0f\x84', 'reject')
    c.mark('stage_done')
    c.emit(b'\x8bu\xfc\xf6FV\x01')
    c.branch(b'\x0f\x84', 'copy_back')
    c.emit(b'\x8b\xcb')
    c.call(va(5063424))
    c.mark('copy_back')
    c.emit(b'QVW\x8b}\xfc\x8b\xf3\xb9\x18\x00\x00\x00\xfc\xf3\xa5_^Y')
    c.emit(b'\x8bw\x08\xffw\x14\x8b\xce')
    c.call(va(4761392))
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00\xb8\x01\x00\x00\x00')
    c.branch(b'\xe9', 'return')
    c.mark('stale')
    c.emit(b'\xc7G,\x03\x00\x00\x003\xc0')
    c.branch(b'\xe9', 'return')
    c.mark('reject')
    c.emit(b'\xc7G,\x02\x00\x00\x003\xc0')
    c.mark('return')
    c.emit(b'_^[\x8b\xe5]\xc3')
    return c.finish()

def validate_identify(request, equipment):
    if isinstance(request, dict):
        if set(request) - {'tag', 'expected_item', 'expected_context'}:
            raise ValueError('原版鉴定参数包含未知字段')
    tag = _number(request.get('tag'), 1, 4294967295, '装备标识')
    rows = [r for r in equipment.get('items', []) if r.get('tag') == tag]
    if len(rows) != 1:
        raise ValueError('鉴定装备已不在本人主背包')
    row = rows[0]
    if request.get('expected_item') != row['selector']['raw_item_snapshot'] or request.get('expected_context') != row['expected_context']:
        raise ValueError('鉴定装备已经变化，请重新读取')
    if row.get('editable') and row.get('context_id'):
        if 0 <= row['active_count']:
            if not row['active_count'] < row['stars'] <= 6:
                raise ValueError('这件装备没有等待原版鉴定的词缀')
    return {**copy.deepcopy(row['selector']), 'identify_expected_active': row['active_count'], 'identify_after_active': row['active_count'] + 1}

def build_identify(page, base):
    '''Bound full-Context preflight precedes stock fee/scroll identification.'''

    va = lambda value: base + value - 4194304
    c = _Code(page + IDENTIFY_CODE)
    c.emit(b'U\x8b\xec\x83\xec\x08SVW')
    c.emit(b'\x8bGXQVW\x8b\xf0\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\xc6E\xfc\x00\x8dE\xfcPj\x00j\x15\x8b\xcb')
    c.call(va(4260880))
    c.emit(b'\x80}\xfc\x00')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b';GD')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'=\x06\x00\x00\x00')
    c.branch(b'\x0f\x83', 'reject')
    c.emit(b'\x89E\xf8\xffwX\x8b\xce')
    c.call(va(4772048))
    c.emit(b'\xc6E\xfc\x00\x8dE\xfcPj\x00j\x15\x8b\xcb')
    c.call(va(4260880))
    c.emit(b'\x8bU\xf8B;\xc2')
    c.branch(b'\x0f\x85', 'declined')
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00\xb8\x01\x00\x00\x00')
    c.branch(b'\xe9', 'return')
    c.mark('stale')
    c.emit(b'\xc7G,\x03\x00\x00\x003\xc0')
    c.branch(b'\xe9', 'return')
    c.mark('declined')
    c.emit(b'\xc7G,\x05\x00\x00\x003\xc0')
    c.branch(b'\xe9', 'return')
    c.mark('reject')
    c.emit(b'\xc7G,\x02\x00\x00\x003\xc0')
    c.mark('return')
    c.emit(b'_^[\x8b\xe5]\xc3')
    return c.finish()

def validate_transfer(request, equipment):
    if isinstance(request, dict):
        if set(request) - {'count', 'source_tag', 'target_tag', 'source_item', 'target_item'}:
            raise ValueError('原版鉴定属性转移参数包含未知字段')
    tags = [_number(request.get(k), 1, 4294967295, k) for k in ('source_tag', 'target_tag')]
    if tags[0] == tags[1]:
        raise ValueError('请选择两件不同装备')
    rows = []
    for tag, key in zip(tags, ('source_item', 'target_item')):
        selected = [r for r in equipment.get('items', []) if r.get('tag') == tag]
        if len(selected) != 1 or request.get(key) != selected[0]['selector']['raw_item_snapshot']:
            raise ValueError('转移装备已变化或移出本人背包，请重新读取')
        rows.append(selected[0])
    source, target = rows
    if source['item_id'] != target['item_id'] or source['item_type'] != target['item_type']:
        raise ValueError('原版鉴定属性需要转移到同ID、同部位的普通装备')
    sp, tp = source['properties'], target['properties']
    if not sp.get('legacy_identify_verified') or not tp.get('legacy_identify_verified') or sp['legacy_identify_count'] <= 0 or sp['legacy_identify_active'] != sp['legacy_identify_count'] or tp['legacy_identify_count'] != 0:
        raise ValueError('需要一件已完全鉴定的老鉴定装备和一件没有老鉴定属性的同款装备')
    count = _number(request.get('count', sp['legacy_identify_count']), 1, sp['legacy_identify_count'], '转移条数')
    return {**copy.deepcopy(source['selector']), 'transfer_target': copy.deepcopy(target['selector']), 'transfer_count': count, 'transfer_source_packed': sp['legacy_identify_packed'], 'transfer_after_count': count}

def build_transfer(page, base):
    va = lambda value: base + value - 4194304
    c = _Code(page + TRANSFER_CODE)
    c.emit(b'U\x8b\xecSVW')
    c.emit(b'\x8bGXQVW\x8b\xf0\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\xffwh\x8b\xce')
    c.call(va(4629392))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b';Gl')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'QVW\x8b\xf0\xbf')
    c.u32(page + TRANSFER_ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bG|\x85\xc0')
    c.branch(b'\x0f\x84', 'reject')
    c.emit(b'\x83\xf8\x03')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'P\xffwh\xffw\x14\x8b\xce')
    c.call(va(4767952))
    c.emit(b'\x89\x87\x80\x00\x00\x00\x85\xc0')
    c.branch(b'\x0f\x85', 'declined')
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00\xb8\x01\x00\x00\x00')
    c.branch(b'\xe9', 'return')
    c.mark('stale')
    c.emit(b'\xc7G,\x03\x00\x00\x003\xc0')
    c.branch(b'\xe9', 'return')
    c.mark('declined')
    c.emit(b'\xc7G,\x05\x00\x00\x003\xc0')
    c.branch(b'\xe9', 'return')
    c.mark('reject')
    c.emit(b'\xc7G,\x02\x00\x00\x003\xc0')
    c.mark('return')
    c.emit(b'_^[]\xc3')
    return c.finish()

def validate_clone(request, equipment):
    if isinstance(request, dict):
        if set(request) - {'source_tag', 'target_tag', 'source_item', 'target_item'}:
            raise ValueError('装备复制提交包含未知字段')
    rows = []
    for key, snapshot in (('source_tag', 'source_item'), ('target_tag', 'target_item')):
        tag = _number(request.get(key), 1, 4294967295, key)
        found = [r for r in equipment.get('items', []) if r.get('tag') == tag]
        if len(found) != 1 or found[0]['selector']['raw_item_snapshot'] != request.get(snapshot):
            raise ValueError('复制装备已变化或移出本人背包，请重新读取')
        rows.append(found[0])
    source, target = rows
    if source['tag'] == target['tag'] or source['item_id'] != target['item_id'] or source['item_type'] != target['item_type']:
        raise ValueError('复制目标需要是本人背包里同ID、同部位的另一件新装备')
    for row in rows:
        props = row.get('properties', {})
        if not (props.get('potential_verified') and props.get('legacy_identify_verified')):
            raise ValueError('装备潜能或老鉴定数据未适配，不能完全复制')
        if not row['context_id']:
            continue
        if row.get('editable'):
            continue
        raise ValueError('装备Context包含未适配字段，不能复制')
    if source['expected_context'] != target['expected_context']:
        raise ValueError('请先给目标独立创建并复制同样的原版词缀记录')
    if source['context_id'] and source['context_id'] == target['context_id']:
        raise ValueError('装备复制不能共用同一个词缀Context')
    return {**copy.deepcopy(source['selector']), 'clone_target': copy.deepcopy(target['selector']), 'clone_expected_properties': copy.deepcopy(source['properties']), 'clone_expected_context': source['expected_context']}

def build_clone(page, base):
    va = lambda value: base + value - 4194304
    c = _Code(page + CLONE_CODE)
    c.emit(b'U\x8b\xec\x83\xec\x0cSVW')
    c.emit(b'\x8bGXQVW\x8b\xf0\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\xffwh\x8b\xce')
    c.call(va(4629392))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b';Gl')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x89E\xfcQVW\x8b\xf0\xbf')
    c.u32(page + TRANSFER_ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'QVW\x8bwX\xbf')
    c.u32(page + ITEM_STAGE + 128)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa5_^Y\xb9')
    c.u32(page + ITEM_STAGE + 128)
    c.call(va(5064160))
    c.emit(b'\x8bE\xfc\x0f\xb6HV\x83\xe1\x01\x89M\xf4')
    c.emit(b'QVW\x8b\xf0\xbf')
    c.u32(page + ITEM_STAGE)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa5_^Y\xb9')
    c.u32(page + ITEM_STAGE)
    c.call(va(5064160))
    c.emit(b'\xb8')
    c.u32(page + ITEM_STAGE)
    c.emit(b'\x8bPL\x89U\xf8')
    c.emit(b'QVW\xbe')
    c.u32(page + ITEM_STAGE + 128)
    c.emit(b'\xbf')
    c.u32(page + ITEM_STAGE)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa5_^Y\xb8')
    c.u32(page + ITEM_STAGE)
    c.emit(b'\x8bU\xf8\x89PL\x8bWh\x89P\\')
    c.emit(b'\x83}\xf4\x00')
    c.branch(b'\x0f\x84', 'stage_ready')
    c.emit(b'\x8b\xc8')
    c.call(va(5063424))
    c.mark('stage_ready')
    c.emit(b'QVW\xbe')
    c.u32(page + ITEM_STAGE)
    c.emit(b'\x8b}\xfc\xb9\x18\x00\x00\x00\xfc\xf3\xa5_^Y')
    c.emit(b'\xffwh\x8b\xce')
    c.call(va(4761392))
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00\xb8\x01\x00\x00\x00')
    c.branch(b'\xe9', 'return')
    c.mark('stale')
    c.emit(b'\xc7G,\x03\x00\x00\x003\xc0')
    c.mark('return')
    c.emit(b'_^[\x8b\xe5]\xc3')
    return c.finish()

def read_stock_inventory(memory, hero, base):
    '''Real main bag plus immutable current-template transaction metadata.'''

    from native_features import read_items
    rows = read_items(memory, hero, base)
    va = lambda value: base + value - 4194304
    head = memory.u32(va(6092692))
    count = memory.u32(va(6092696))
    keys = read_codec_keys(memory, base)
    if 65536 <= head <= 2147483647:
        if not 1 <= count <= 65536:
            raise OSError('当前原版装备目录未加载或范围异常')
    for row in rows:
        node = memory.u32(head + 4)
        seen = set()
        while node != head and not memory.u8(node + 13):
            if node < 65536 or node in seen or len(seen) >= 64:
                raise OSError('原版装备目录树异常')
            seen.add(node)
            identity = memory.u32(node + 16)
            if identity == row['id']:
                raw = memory.read(node + 20, 96)
                grade = memory.u32(node + 116)
                handcrafted = memory.u8(node + 148)
                refine_cost = memory.u32(node + 164)
                row.update(template_verified=True, template_grade=grade, template_handcrafted=bool(handcrafted), template_refine_material_count=refine_cost or 1, template_raw=raw.hex())
                if 0 <= grade <= 255:
                    if handcrafted not in (0, 1):
                        raise OSError('原版装备目录标记异常')
                break
            node = memory.u32(node + (0 if row['id'] < identity else 8))
        else:
            row['template_verified'] = False
        raw = bytes.fromhex(row['raw_item_snapshot'])
        row['quality'] = decode_item_properties(raw, row['type'], keys)['quality'] if row['type'] in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17) else None
        continue
    if memory.u32(va(6092692)) != head or memory.u32(va(6092696)) != count:
        raise OSError('原版装备目录在读取时发生变化')
    for row in rows:
        if not memory.read(row['pointer'], 96).hex() != row['raw_item_snapshot']:
            continue
        raise OSError('背包在读取装备事务目录时发生变化')
    cfg = memory.u32(va(6155940))
    recipes = []
    if cfg >= 65536:
        recipe_head = memory.u32(cfg + 200)
        recipe_count = memory.u32(cfg + 204)
        if recipe_head >= 65536:
            if 0 <= recipe_count <= 100:
                from native_features import _tree_nodes
                for node in _tree_nodes(memory, recipe_head, 100):
                    value = node + 20
                    material_count = memory.u32(value + 20)
                    if not 1 <= material_count <= 5:
                        raise OSError('原版制作配方材料数量异常')
                    recipe = {'id': memory.u32(node + 16), 'level': memory.u32(value + 4), 'money': memory.u32(value + 8), 'expr': memory.u32(value + 12), 'materials': []}
                    for index in range(material_count):
                        recipe['materials'].append({'id': memory.u32(value + 24 + index * 4), 'count': memory.u32(value + 44 + index * 4)})
                    recipes.append(recipe)
            if len(recipes) != recipe_count:
                raise OSError('原版制作配方数量尚未确认')
    begin, end = memory.u32(hero + 388), memory.u32(hero + 392)
    bag_raw = memory.read(begin, end - begin)
    if any((bag_raw[r['bag_index'] * 96:(r['bag_index'] + 1) * 96].hex() != r['raw_item_snapshot'] for r in rows)):
        raise OSError('制作背包快照发生变化')
    wallet_raw = memory.read(hero + 400, 8)
    wallet_marker = memory.u8(hero + 122)
    wallet = struct.unpack('<2I', wallet_raw)
    if wallet_marker & 1:
        wallet = tuple((_decode(value, 2099287018) for value in wallet))
    if memory.read(hero + 400, 8) != wallet_raw or memory.u8(hero + 122) != wallet_marker:
        raise OSError('读取原版制作钱包时发生变化')
    return {'verified': True, 'items': rows, 'operations': copy.deepcopy(STOCK_OPERATIONS), 'crafting': recipes, 'crafting_level': memory.u8(hero + 17250), 'money_total': sum(wallet), 'talent_stone_recipes': copy.deepcopy(TALENT_STONE_RECIPES), 'wallet_raw': wallet_raw.hex(), 'wallet_marker': wallet_marker, 'bag_begin': begin, 'bag_end': end, 'bag_raw': bag_raw.hex()}

def make_crafting_request(inventory, recipe_id):
    if not isinstance(inventory, dict) or inventory.get('verified') is not True or type(recipe_id) is not int:
        raise ValueError('请先读取当前原版制作配方和本人背包')
    recipe = next((r for r in inventory.get('crafting', []) if r['id'] == recipe_id), None)
    if not recipe:
        raise ValueError('当前原版制作配置没有这个配方')
    if inventory.get('crafting_level', -1) < recipe['level']:
        raise ValueError('当前制作装备技能等级不足；已阻止原版先扣费后拒绝制作')
    if inventory.get('money_total', -1) < recipe['money']:
        raise ValueError('金币不足以支付原版制作费用')
    selected = []
    for material in recipe['materials']:
        rows = sorted((r for r in inventory['items'] if r['id'] == material['id']), key=(lambda r: r['bag_index']))
        if len(rows) < material['count']:
            raise ValueError(f'制作缺少物品 ID{material['id']} ×{material['count'] - len(rows)}')
        chosen = rows[:material['count']]
        if any((r['type'] != 10 for r in chosen)):
            raise ValueError('原版制作材料的独立物品事务未核准')
        if any((r['locked'] for r in chosen)):
            raise ValueError('原版会消耗的材料包含锁定物品，请先解锁或移动')
        selected.extend(chosen)
    if selected:
        if not len(selected) > 80:
            if len({r['tag'] for r in selected}) != len(selected):
                raise ValueError('制作材料身份异常')
    return {'operation': 'craft', 'recipe_id': recipe_id, 'tags': [r['tag'] for r in selected], 'snapshots': [r['raw_item_snapshot'] for r in selected]}

def make_talent_stone_request(inventory, recipe_id):
    '''A single original artisan exchange; parent loops only with fresh reads.'''

    if not isinstance(inventory, dict) or inventory.get('verified') is not True or type(recipe_id) is not int:
        raise ValueError('请先读取本人背包和原版匠人配方')
    recipe = next((r for r in TALENT_STONE_RECIPES if r['id'] == recipe_id), None)
    if recipe is None:
        raise ValueError('只有当前原版匠人的五种天赋石合成配方')
    rows = sorted((r for r in inventory['items'] if r['id'] == recipe['input_id']), key=(lambda r: r['bag_index']))
    if rows:
        if any((r['type'] != 11 or not 1 <= r['count'] <= 99 for r in rows)):
            raise ValueError('原版天赋石材料尚未确认')
    if sum((r['count'] for r in rows)) < 5:
        raise ValueError('原版匠人合成每次需要5个同阶天赋石')
    if any((r.get('locked') is not False for r in inventory['items'] if r['id'] in (recipe['input_id'], recipe['output_id']))):
        raise ValueError('原版可能消耗或追加的天赋石包含锁定物品，请先解锁或移动')
    if inventory.get('money_total', -1) < recipe['money']:
        raise ValueError('金币不足以支付原版匠人费用')
    if (inventory['bag_end'] - inventory['bag_begin']) // 96 - len(inventory['items']) < 1:
        raise ValueError('原版匠人要求主背包至少预留一个空格')
    return {'operation': 'talent_stone', 'recipe_id': recipe_id, 'tags': [r['tag'] for r in rows], 'snapshots': [r['raw_item_snapshot'] for r in rows]}

def validate_stock_operation(request, inventory, codec_keys):
    '''Capture selected own-bag items; recipes/fees stay in original handlers.'''

    if isinstance(request, dict):
        if set(request) - {'tags', 'operation', 'recipe_id', 'snapshots'}:
            raise ValueError('原版装备事务包含未知字段')
    operation = request.get('operation')
    definition = STOCK_OPERATIONS.get(operation)
    if operation not in ('craft', 'talent_stone') and 'recipe_id' in request:
        raise ValueError('这个原版事务不接受制作配方参数')
    if operation == 'craft':
        expected = make_crafting_request(inventory, request.get('recipe_id'))
        if request != expected:
            raise ValueError('原版实际将消耗的材料与选中快照不一致，请重新读取')
    if operation == 'talent_stone':
        expected = make_talent_stone_request(inventory, request.get('recipe_id'))
        if request != expected:
            raise ValueError('原版匠人实际将消耗的材料与选中快照不一致，请重新读取')
    tags = request.get('tags')
    snapshots = request.get('snapshots')
    if definition and isinstance(tags, list):
        if definition['min'] <= len(tags) <= definition['max']:
            if any((type(t) is not int or not 1 <= t <= 4294967295 for t in tags)) or len(set(tags)) != len(tags) or not isinstance(snapshots, list) or len(snapshots) != len(tags):
                raise ValueError('请选择原版事务所需数量的不同背包物品')
    if isinstance(inventory, dict):
        if inventory.get('verified') is not True:
            raise ValueError('本人背包列表尚未确认')
        rows = inventory.get('items', [])
    else:
        rows = inventory
    if not isinstance(rows, list):
        raise ValueError('本人背包列表异常')
    selected = []
    for tag, snapshot in zip(tags, snapshots):
        matches = [r for r in rows if r.get('tag') == tag]
        if len(matches) != 1:
            raise ValueError('物品已经移出本人主背包，请重新读取')
        row = matches[0]
        if row.get('raw_item_snapshot') != snapshot:
            raise ValueError('物品在读取后发生变化，请重新读取')
        if row.get('locked') is not False:
            raise ValueError('锁定物品禁止消耗，请先自行解锁')
        try:
            raw = bytes.fromhex(snapshot)
        except (ValueError, TypeError):
            raise ValueError('背包物品快照异常') from None
        if len(raw) == 96 and int.from_bytes(raw[92:96], 'little') == tag and type(row.get('pointer')) is int and not row['pointer'] < 65536 and type(row.get('bag_index')) is int:
            if not 0 <= row['bag_index'] < 80:
                raise ValueError('背包物品身份或位置异常')
        selected.append(copy.deepcopy(row))
        continue
    if operation == 'decompose' and selected[0]['type'] not in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17):
        raise ValueError('原版分解需要装备')
    if operation in ('reroll', 'strengthen'):
        if sum((r['type'] in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17) for r in selected)) == 1:
            if sum((r['type'] == 11 for r in selected)) != 1:
                raise ValueError('请选择一件装备和一组原版消耗材料')
        selected.sort(key=(lambda r: r['type'] != 11))
        material = selected[0]
        raw_material = bytes.fromhex(material['raw_item_snapshot'])
        def material_field(offset, key):
            value = raw_material[offset]
            if raw_material[86] & 1:
                return _decode(value, codec_keys[key])
            return value

        if material_field(25, 6085059) == 3:
            if material_field(24, 6089238) != (2 if operation == 'reroll' else 1):
                raise ValueError('洗炼需要乾坤；精华强化需要对应原版精华，不能互相替代')
        if operation == 'strengthen':
            gear = selected[1]
            if gear.get('template_verified') is not True or type(gear.get('template_grade')) is not int:
                raise ValueError('需要读取原版装备品阶，才能确认精华强度和费用')
            if material_field(27, 6089255) < gear['template_grade']:
                raise ValueError('精华石阶级低于原版装备品阶；已阻止无强化效果扣费')
            if gear.get('template_handcrafted'):
                raise ValueError('原版精华强化不支持手工装备')
    if operation == 'combine_essence':
        if selected[0]['type'] != 11 or selected[0]['count'] < 20:
            raise ValueError('精华合成需要至少 20 个同组原版精华')
    if operation == 'combine_essence':
        raw_material = bytes.fromhex(selected[0]['raw_item_snapshot'])
        if raw_material[86] & 1:
            if _decode(raw_material[25], codec_keys[6085059]) == 3 and _decode(raw_material[24], codec_keys[6089238]) == 1:
                pass
        if not raw_material[86] & 1:
            if raw_material[25] != 3 or raw_material[24] != 1:
                raise ValueError('只能合成原版精华，不能消耗其它材料')
    first = selected[0]
    raw = bytes.fromhex(first['raw_item_snapshot'])
    raw_ctx = int.from_bytes(raw[76:80], 'little')
    packed = _decode(raw_ctx, codec_keys[6089244]) if raw[86] & 1 else raw_ctx
    selector = {'tag': first['tag'], 'item_id': first['id'], 'item_type': first['type'], 'context_id': packed & 65535, 'expected_packed_context': packed, 'raw_item_context': raw_ctx, 'context_pointer': 0, 'raw_item_snapshot': first['raw_item_snapshot'], 'item_pointer': first['pointer'], 'bag_index': first['bag_index']}
    result = {**selector, 'stock_operation': operation, 'stock_definition': copy.deepcopy(definition), 'stock_items': selected}
    if operation in ('craft', 'talent_stone'):
        result.update(stock_recipe_id=request['recipe_id'], stock_bag_begin=inventory['bag_begin'], stock_bag_end=inventory['bag_end'], stock_bag_raw=inventory['bag_raw'])
    if operation == 'talent_stone':
        recipe = next((r for r in TALENT_STONE_RECIPES if r['id'] == request['recipe_id']))
        result.update(stock_talent_recipe=copy.deepcopy(recipe), stock_wallet_raw=inventory['wallet_raw'], stock_wallet_marker=inventory['wallet_marker'], stock_input_before=sum((r['count'] for r in rows if r['id'] == recipe['input_id'])), stock_output_before=sum((r['count'] for r in rows if r['id'] == recipe['output_id'])))
    return result

def build_stock_operation(page, base):
    '''Fixed original transaction on the authenticated Hero thread, once only.'''

    va = lambda value: base + value - 4194304
    c = _Code(page + STOCK_CODE)
    c.emit(b'U\x8b\xec\x83\xec\x08SVW')
    c.emit(b'\x8bG(\x83\xf8\x01')
    c.branch(b'\x0f\x82', 'reject')
    c.emit(b'\x83\xf8P')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x83\x7fh\x07')
    c.branch(b'\x0f\x82', 'bag_ready')
    c.emit(b'\x8b\x86')
    c.u32(388)
    c.emit(b';Gp')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\x8e')
    c.u32(392)
    c.emit(b';Ot')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'+\xc8\x83\xf9\x00')
    c.branch(b'\x0f\x86', 'stale')
    c.emit(b'\x81\xf9\x00\x1e\x00\x00')
    c.branch(b'\x0f\x87', 'stale')
    c.emit(b'QVW\x8b\xf0\xbf')
    c.u32(page + STOCK_BAG_SNAPSHOT)
    c.emit(b'\xfc\xf3\xa6_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.mark('bag_ready')
    c.emit(b'\x8bG(')
    c.emit(b'\x89E\xfc\xbb')
    c.u32(page + STOCK_ITEMS)
    c.mark('preflight')
    c.emit(b'\xff3\x8b\xce')
    c.call(va(4629392))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b';C\x04')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'QVW\x8b\xf0\x8d{\x08\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8b\xc8')
    c.call(va(4606800))
    c.emit(b'\xa8\x04')
    c.branch(b'\x0f\x85', 'reject')
    c.emit(b'\x83\xc3h\xffM\xfc')
    c.branch(b'\x0f\x85', 'preflight')
    for key, definition in STOCK_OPERATIONS.items():
        identity = definition['id']
        next_label = 'next_' + str(identity)
        c.emit(b'\x83\x7fh' + bytes([identity]))
        c.branch(b'\x0f\x85', next_label)
        c.emit(b'\x83\x7f(' + bytes([definition['min']]))
        c.branch(b'\x0f\x82', 'reject')
        c.emit(b'\x83\x7f(' + bytes([definition['max']]))
        c.branch(b'\x0f\x87', 'reject')
        if key == 'talent_stone':
            c.emit(b'\x8b\x86')
            c.u32(400)
            c.emit(b';\x05')
            c.u32(page + STOCK_PACKET + 48)
            c.branch(b'\x0f\x85', 'stale')
            c.emit(b'\x8b\x86')
            c.u32(404)
            c.emit(b';\x05')
            c.u32(page + STOCK_PACKET + 52)
            c.branch(b'\x0f\x85', 'stale')
            c.emit(b'\x0f\xb6\x86')
            c.u32(122)
            c.emit(b';\x05')
            c.u32(page + STOCK_PACKET + 56)
            c.branch(b'\x0f\x85', 'stale')
            c.emit(b'\x8b\xce')
            c.call(va(4644144))
            c.emit(b'\x83\xf8\x01')
            c.branch(b'\x0f\x82', 'reject')
            for recipe in TALENT_STONE_RECIPES:
                label = 'talent_next_' + str(recipe['id'])
                c.emit(b'\x81=')
                c.u32(page + STOCK_PACKET + 16)
                c.u32(recipe['id'])
                c.branch(b'\x0f\x85', label)
                c.push(recipe['input_id'])
                c.emit(b'\x8b\xce')
                c.call(va(4709104))
                c.emit(b'\x83\xf8\x05')
                c.branch(b'\x0f\x82', 'reject')
                c.emit(b';\x05')
                c.u32(page + STOCK_PACKET + 28)
                c.branch(b'\x0f\x85', 'stale')
                c.push(recipe['output_id'])
                c.emit(b'\x8b\xce')
                c.call(va(4709104))
                c.emit(b';\x05')
                c.u32(page + STOCK_PACKET + 32)
                c.branch(b'\x0f\x85', 'stale')
                c.push(2)
                c.push(recipe['money'])
                c.emit(b'\x8b\xce')
                c.call(va(4729632))
                c.emit(b'\x84\xc0')
                c.branch(b'\x0f\x84', 'declined')
                c.push(5)
                c.push(recipe['input_id'])
                c.emit(b'\x8b\xce')
                c.call(va(4709632))
                c.push(recipe['input_id'])
                c.emit(b'\x8b\xce')
                c.call(va(4709104))
                c.emit(b'\x83\xc0\x05;\x05')
                c.u32(page + STOCK_PACKET + 28)
                c.branch(b'\x0f\x85', 'partial')
                c.push(recipe['output_id'])
                c.emit(b'\x8b\xce')
                c.call(va(4717776))
                c.push(recipe['output_id'])
                c.emit(b'\x8b\xce')
                c.call(va(4709104))
                c.emit(b'H;\x05')
                c.u32(page + STOCK_PACKET + 32)
                c.branch(b'\x0f\x85', 'partial')
                c.branch(b'\xe9', 'after_native')
                c.mark(label)
                continue
            c.branch(b'\xe9', 'reject')
        else:
            c.push(page + STOCK_PACKET)
            c.emit(b'\x8b\xce')
            c.call(va(definition['entry']))
        c.branch(b'\xe9', 'after_native')
        c.mark(next_label)
        continue
    c.branch(b'\xe9', 'reject')
    c.mark('after_native')
    c.emit(b'\xc7E\xf8\x00\x00\x00\x00\x8bG(\x89E\xfc\xbb')
    c.u32(page + STOCK_ITEMS)
    c.mark('confirm')
    c.emit(b'\xff3\x8b\xce')
    c.call(va(4629392))
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'changed')
    c.emit(b'QVW\x8b\xf0\x8d{\x08\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x84', 'confirm_next')
    c.mark('changed')
    c.emit(b'\xc7E\xf8\x01\x00\x00\x00')
    c.mark('confirm_next')
    c.emit(b'\x83\xc3h\xffM\xfc')
    c.branch(b'\x0f\x85', 'confirm')
    c.emit(b'\x83}\xf8\x01')
    c.branch(b'\x0f\x85', 'declined')
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00\xb8\x01\x00\x00\x00')
    c.branch(b'\xe9', 'return')
    c.mark('partial')
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x06\x00\x00\x003\xc0')
    c.branch(b'\xe9', 'return')
    for label, status in (('declined', 5), ('stale', 3), ('reject', 2)):
        c.mark(label)
        c.emit(b'\xc7G,')
        c.u32(status)
        c.emit(b'3\xc0')
        c.branch(b'\xe9', 'return')
    c.mark('return')
    c.emit(b'_^[\x8b\xe5]\xc3')
    return c.finish()

def _storage_row(raw, pointer, index, source, keys, name_key):
    '''Decode only the audited common ItemAttrib fields of an immutable row.'''

    encoded = raw[86] & 1
    def field(offset, width):
        value = int.from_bytes(raw[offset:offset + width], 'little')
        if encoded:
            return _decode(value, keys[offset])
        return value

    kind = field(36, 1)
    if not kind:
        return
    item_id = field(0, 4)
    count = field(28, 1) if kind == 11 else 1
    tag = int.from_bytes(raw[92:96], 'little')
    if 1 <= kind <= 255:
        if 1 <= count <= 255:
            if not 1 <= tag < 4294967295:
                raise OSError('仓库物品类型、数量或唯一编号异常')
    name = bytearray(raw[4:23])
    if encoded:
        for j in range(len(name)):
            name[j] ^= name_key[j % 6]
    flags = field(30, 1)
    dura = field(60, 4)
    return {'id': item_id, 'type': kind, 'tag': tag, 'count': count, 'flags': flags, 'locked': bool(flags & 4), 'locked_verified': True, 'pointer': pointer, 'index': index, 'source': source, 'name': bytes(name).split(b'\x00', 1)[0].decode('gbk', errors='replace'), 'current': dura >> 16, 'maximum': dura & 65535, 'raw_item_snapshot': raw.hex()}

def read_storage_inventory(memory, hero, base):
    '''True main bag, both inline 80-slot stores and native 36–216 linked store.

    View sorting belongs to callers. This reader never rearranges or writes
    inventory, unlocks pages, or claims shared/personal inline stores are one.
    '''

    from native_features import read_items
    va = lambda p: base + p - 4194304
    if memory.u32(hero) != va(5884676) or memory.u32(hero + 12) != 1:
        raise OSError('角色对象已变化')
    offsets = {0: (6089300, 4), 36: (6089235, 1), 28: (6089254, 1), 30: (6089258, 1), 60: (6089240, 2)}
    keys = {off: int.from_bytes(memory.read(va(address), width), 'little') for off, (address, width) in offsets.items()}
    name_key = memory.read(va(5847688), 6)
    bag = read_items(memory, hero, base)
    begin = memory.u32(hero + 388)
    end = memory.u32(hero + 392)
    bag_raw = memory.read(begin, end - begin)
    if any((bag_raw[r['bag_index'] * 96:(r['bag_index'] + 1) * 96].hex() != r['raw_item_snapshot'] for r in bag)):
        raise OSError('读取时主背包已变化')
    containers = [{'id': 'bag', 'label': '主背包', 'capacity': (end - begin) // 96, 'items': [{**r, 'source': 'bag', 'index': r['bag_index'], 'locked_verified': True} for r in bag]}]
    fixed = []
    for source, label, offset in (('ordinary', '普通仓库', 1656), ('secondary', '原版第二仓库', 9336)):
        start = hero + offset
        raw = memory.read(start, 7680)
        rows = []
        for index in range(80):
            row = _storage_row(raw[index * 96:(index + 1) * 96], start + index * 96, index, source, keys, name_key)
            if row:
                rows.append(row)
        fixed.append((start, raw))
        containers.append({'id': source, 'label': label, 'capacity': 80, 'items': rows})
    pages = memory.u8(hero + 386)
    head = memory.u32(hero + 17016)
    count = memory.u32(hero + 17020)
    if 0 <= pages <= 6:
        if not 0 <= count <= pages * 36:
            raise OSError('扩展仓库页数或物品数量异常')
    linked = []
    rows = []
    if head:
        if head < 65536:
            raise OSError('扩展仓库链表头无效')
        head_raw = memory.read(head, 8)
        node, tail = struct.unpack('<2I', head_raw)
        previous = head
        seen = set()
        while node != head:
            if node < 65536 or node in seen or len(seen) >= count:
                raise OSError('扩展仓库链表结构异常')
            block = memory.read(node, 104)
            next_node, prev_node = struct.unpack_from('<2I', block)
            if prev_node != previous:
                raise OSError('扩展仓库前后链接不一致')
            row = _storage_row(block[8:104], node + 8, len(rows), 'expanded', keys, name_key)
            if not row:
                raise OSError('扩展仓库含未清理空节点，请刷新游戏仓库后再读取')
            rows.append(row)
            linked.append((node, block))
            seen.add(node)
            previous = node
            node = next_node
        if len(rows) != count or tail != previous or memory.read(head, 8) != head_raw:
            raise OSError('扩展仓库链表数量或头尾变化')
    elif count:
        raise OSError('扩展仓库链表尚未初始化')
    containers.append({'id': 'expanded', 'label': '扩展仓库', 'capacity': pages * 36, 'pages': pages, 'items': rows})
    all_tags = [r['tag'] for c in containers for r in c['items']]
    if len(all_tags) != len(set(all_tags)):
        raise OSError('仓库之间出现重复物品编号，拒绝转移')
    for address, raw in fixed + linked:
        if not memory.read(address, len(raw)) != raw:
            continue
        raise OSError('读取过程中仓库物品发生变化')
    if memory.u32(hero) != va(5884676) or memory.u32(hero + 17016) != head or memory.u32(hero + 17020) != count or memory.u8(hero + 386) != pages or memory.u32(hero + 388) != begin or memory.u32(hero + 392) != end or memory.read(begin, end - begin) != bag_raw:
        raise OSError('读取过程中角色或仓库发生变化')
    return {'verified': True, 'containers': containers, 'expanded_head': head, 'expanded_count': count, 'expanded_pages': pages, 'bag_begin': begin, 'bag_end': end, 'bag_raw': bag_raw.hex()}

def validate_storage_transfer(request, inventory):
    if isinstance(request, dict):
        if set(request) - {'tag', 'operation', 'raw_item_snapshot'}:
            raise ValueError('仓库转移参数异常')
    if not isinstance(inventory, dict) or inventory.get('verified') is not True:
        raise ValueError('仓库快照未核准')
    operation = request.get('operation')
    if operation not in ('store_expanded', 'fetch_expanded'):
        raise ValueError('此事务只支持已解锁扩展仓库原版存取')
    tag = request.get('tag')
    if type(tag) is int:
        if not 1 <= tag < 4294967295:
            raise ValueError('仓库物品编号异常')
    source = 'bag' if operation == 'store_expanded' else 'expanded'
    container = next((c for c in inventory['containers'] if c['id'] == source), None)
    row = next((r for r in container['items'] if r['tag'] == tag), None) if container else None
    if not row or row['raw_item_snapshot'] != request.get('raw_item_snapshot'):
        raise ValueError('仓库物品已变化，请重新读取')
    if row['locked']:
        raise ValueError('已锁定物品须先解锁才能批量服务转移')
    if not 1 <= inventory['expanded_pages'] <= 6:
        raise ValueError('请先解锁有效扩展仓库')
    if inventory['expanded_head'] < 65536:
        raise ValueError('请先在游戏中打开一次扩展仓库，初始化原版链表')
    if operation == 'store_expanded' and inventory['expanded_count'] >= inventory['expanded_pages'] * 36:
        raise ValueError('扩展仓库已满')
    if operation == 'fetch_expanded':
        bag = next((c for c in inventory['containers'] if c['id'] == 'bag'))
        if len(bag['items']) >= bag['capacity']:
            raise ValueError('主背包没有空格')
    return {**row, 'storage_operation': operation, 'native_operation': 7 if source == 'bag' else 8, 'expanded_head': inventory['expanded_head'], 'expanded_count': inventory['expanded_count'], 'expanded_pages': inventory['expanded_pages'], 'bag_begin': inventory['bag_begin'], 'bag_end': inventory['bag_end'], 'bag_raw': inventory['bag_raw']}

def build_storage_transfer(page, base):
    '''Fixed ShopOpReq 7/8. The host must authorize StorageExtensions first.

    Native distance guards still reject unless the existing authenticated
    StorageExtensions lease is active. Native capacity/weight and ItemUpdate
    machinery runs unchanged; no raw vector/list write substitutes a transfer.
    '''

    va = lambda v: base + v - 4194304
    c = _Code(page + STORAGE_CODE)
    c.emit(b'U\x8b\xec\x83\xec\x08SVW')
    c.emit(b'\x8bGh\x83\xf8\x07')
    c.branch(b'\x0f\x84', 'operation_ok')
    c.emit(b'\x83\xf8\x08')
    c.branch(b'\x0f\x85', 'reject')
    c.mark('operation_ok')
    for actor_off, header_off in ((17016, 108), (17020, 112), (388, 120), (392, 124)):
        c.emit(b'\x8b\x86')
        c.u32(actor_off)
        c.emit(b';G' + bytes([header_off]))
        c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x0f\xb6\x86')
    c.u32(386)
    c.emit(b';Gt')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x83\xf8\x01')
    c.branch(b'\x0f\x82', 'reject')
    c.emit(b'\x83\xf8\x06')
    c.branch(b'\x0f\x87', 'reject')
    c.emit(b'\x81\x7fl')
    c.u32(65536)
    c.branch(b'\x0f\x82', 'reject')
    c.emit(b'\x8bO|+Ox\xc1\xe9\x02QVW\x8bwx\xbf')
    c.u32(page + STOCK_BAG_SNAPSHOT)
    c.emit(b'\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.local('source')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'stale')
    c.emit(b';GX')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x89E\xfc')
    c.emit(b'QVW\x8b\xf0\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'stale')
    c.emit(b'\x8bM\xfc')
    c.call(va(4606800))
    c.emit(b'\xa8\x04')
    c.branch(b'\x0f\x85', 'reject')
    c.push(page + STOCK_PACKET)
    c.emit(b'\x8b\xce')
    c.call(va(4821136))
    c.local('source')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x85', 'declined')
    c.local('destination')
    c.emit(b'\x85\xc0')
    c.branch(b'\x0f\x84', 'partial')
    c.emit(b'QVW\x8b\xf0\xbf')
    c.u32(page + ITEM_SNAPSHOT)
    c.emit(b'\xb9\x18\x00\x00\x00\xfc\xf3\xa7_^Y')
    c.branch(b'\x0f\x85', 'partial')
    c.emit(b'\x8b\xce')
    c.call(va(4748576))
    c.emit(b'\xc7G,\x01\x00\x00\x00\xb8\x01\x00\x00\x00')
    c.branch(b'\xe9', 'return')
    for label, status in (('stale', 3), ('reject', 2), ('declined', 5), ('partial', 6)):
        c.mark(label)
        c.emit(b'\xc7G,')
        c.u32(status)
        c.emit(b'3\xc0')
        c.branch(b'\xe9', 'return')
    c.mark('return')
    c.emit(b'_^[\x8b\xe5]\xc3')
    c.mark('source')
    c.emit(b'\x83\x7fh\x07')
    c.branch(b'\x0f\x84', 'lookup_bag')
    c.branch(b'\xe9', 'lookup_expanded')
    c.mark('destination')
    c.emit(b'\x83\x7fh\x07')
    c.branch(b'\x0f\x85', 'lookup_bag')
    c.mark('lookup_expanded')
    c.emit(b'\xffw\x14\x8b\xce')
    c.call(va(4739664))
    c.emit(b'\xc3')
    c.mark('lookup_bag')
    c.emit(b'\xffw\x14\x8b\xce')
    c.call(va(4629392))
    c.emit(b'\xc3')
    code = c.finish()
    if len(code) > 4096:
        raise OSError('扩展仓库事务代码超出独立页段')
    return code

class EquipmentNativeBroker(AffixBroker):
    def install(self):
        if getattr(self, '_items_installed', False):
            return self.entry
        for address, prefix in {**ITEM_SIGNATURES, **STOCK_SIGNATURES, **STORAGE_SIGNATURES}.items():
            expected = _signature_for_base(address, prefix, self.base)
            if not self.memory.read(self.va(address), len(expected)) != expected:
                continue
            raise OSError('装备原生属性入口与当前版本不一致')
        entry = super().install()
        code = build_item_mutation(self.page, self.base)
        if ITEM_CODE + len(code) > PAGE_SIZE:
            raise OSError('装备属性扩展代码过大')
        self.memory.write(self.page + ITEM_CODE, code)
        self.memory.write(self.page + POTENTIAL_RULES, b''.join((struct.pack('<3I', d['id'] + 1, d['level'], sum((1 << t for t in d['types']))) for d in POTENTIAL_DEFINITIONS)))
        self.memory.write(self.page + IDENTIFY_CODE, build_identify(self.page, self.base))
        self.memory.write(self.page + TRANSFER_CODE, build_transfer(self.page, self.base))
        self.memory.write(self.page + CLONE_CODE, build_clone(self.page, self.base))
        self.memory.write(self.page + STOCK_CODE, build_stock_operation(self.page, self.base))
        self.memory.write(self.page + STORAGE_CODE, build_storage_transfer(self.page, self.base))
        _check(k32.FlushInstructionCache(self.memory.handle, self.page + ITEM_CODE, PAGE_SIZE - ITEM_CODE), '刷新装备属性指令失败')
        self._items_installed = True
        return entry

    def prepare_item(self, hero, uid, owner_slot, normalized):
        self.install()
        if self.memory.u32(self.page + HEADER):
            raise OSError('上次装备修改请求未确认，请重新读取')
        commands = normalized.get('item_commands')
        if isinstance(commands, list):
            if not 1 <= len(commands) <= len(FIELD_NAMES):
                raise ValueError('装备修改指令数量异常')
        snapshot = bytes.fromhex(normalized['raw_item_snapshot'])
        if len(snapshot) != 96 or struct.unpack_from('<I', snapshot, 92)[0] != normalized['tag']:
            raise ValueError('装备身份快照异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0, self.token, hero, uid, owner_slot, normalized['tag'], normalized['context_id'], normalized['item_id'], normalized['item_type'], 0, len(commands), 0, 0, normalized['context_pointer'], 0, 0, 4, 0, normalized['expected_packed_context'], normalized['raw_item_context'], 0, 0, normalized['item_pointer'], normalized['bag_index'], 0]
        self.memory.write(self.page + HEADER, struct.pack('<25I', *words))
        self.memory.write(self.page + ITEM_SNAPSHOT, snapshot)
        self.memory.write(self.page + COMMANDS, b''.join((struct.pack('<2I', *r) for r in commands)))
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token

    def prepare_identify(self, hero, uid, owner_slot, normalized):
        self.install()
        if self.memory.u32(self.page + HEADER):
            raise OSError('上次装备鉴定请求未确认，请重新读取')
        records = normalized['expected_records']
        if not records or len(records) > 32:
            raise ValueError('原版鉴定的词缀快照异常')
        snapshot = bytes.fromhex(normalized['raw_item_snapshot'])
        if len(snapshot) != 96:
            raise ValueError('原版鉴定的装备快照异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0, self.token, hero, uid, owner_slot, normalized['tag'], normalized['context_id'], normalized['item_id'], normalized['item_type'], len(records), 0, 0, 0, normalized['context_pointer'], 0, 0, 6, normalized['identify_expected_active'], normalized['expected_packed_context'], normalized['raw_item_context'], 0, 0, normalized['item_pointer'], normalized['bag_index'], 0]
        self.memory.write(self.page + HEADER, struct.pack('<25I', *words))
        self.memory.write(self.page + EXPECTED, b''.join((struct.pack('<4I', r['key'], r['value'], _meta(r), 0) for r in sorted(records, key=(lambda r: r['key'])))))
        self.memory.write(self.page + ITEM_SNAPSHOT, snapshot)
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token

    def result(self, token=None):
        result = super().result(token)
        if result.get('status') == 5:
            mode = self.memory.u32(self.page + HEADER + 64)
            result['warning'] = '原版装备事务没有确认物品变化：请检查配方、数量、金币、熟练度和资格；不会自动重试' if mode == 12 else '扩展仓库原版存取未确认；检查授权、容量、重量并重新读取' if mode == 16 else '原版鉴定未通过：请检查金币、鉴定卷轴和装备鉴定资格'
            return result
        if result.get('status') == 6 and self.memory.u32(self.page + HEADER + 64) == 16:
            result['warning'] = '仓库源物品已变化但新位置完整记录未确认，停止操作并重新读取；不会重试或回滚'
        return result

    def prepare_transfer(self, hero, uid, owner_slot, normalized):
        self.install()
        if self.memory.u32(self.page + HEADER):
            raise OSError('上次装备转移尚未确认，请重新读取')
        target = normalized['transfer_target']
        source_raw = bytes.fromhex(normalized['raw_item_snapshot'])
        target_raw = bytes.fromhex(target['raw_item_snapshot'])
        if len(source_raw) != 96 or len(target_raw) != 96:
            raise ValueError('转移装备快照异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0, self.token, hero, uid, owner_slot, normalized['tag'], normalized['context_id'], normalized['item_id'], normalized['item_type'], 0, 0, 0, 0, normalized['context_pointer'], 0, 0, 8, 0, normalized['expected_packed_context'], normalized['raw_item_context'], 0, 0, normalized['item_pointer'], normalized['bag_index'], 0, 0, target['tag'], target['item_pointer'], target['item_id'], target['item_type'], 0, normalized['transfer_count'], 0]
        self.memory.write(self.page + HEADER, struct.pack('<33I', *words))
        self.memory.write(self.page + ITEM_SNAPSHOT, source_raw)
        self.memory.write(self.page + TRANSFER_ITEM_SNAPSHOT, target_raw)
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token

    def prepare_clone(self, hero, uid, owner_slot, normalized):
        self.install()
        if self.memory.u32(self.page + HEADER):
            raise OSError('上次装备复制尚未确认，请重新读取')
        target = normalized['clone_target']
        source_raw = bytes.fromhex(normalized['raw_item_snapshot'])
        target_raw = bytes.fromhex(target['raw_item_snapshot'])
        if len(source_raw) != 96 or len(target_raw) != 96:
            raise ValueError('装备复制完整快照异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0, self.token, hero, uid, owner_slot, normalized['tag'], normalized['context_id'], normalized['item_id'], normalized['item_type'], 0, 0, 0, 0, normalized['context_pointer'], 0, 0, 10, 0, normalized['expected_packed_context'], normalized['raw_item_context'], 0, 0, normalized['item_pointer'], normalized['bag_index'], 0, 0, target['tag'], target['item_pointer'], target['item_id'], target['item_type'], 0, 0, 0]
        self.memory.write(self.page + HEADER, struct.pack('<33I', *words))
        self.memory.write(self.page + ITEM_SNAPSHOT, source_raw)
        self.memory.write(self.page + TRANSFER_ITEM_SNAPSHOT, target_raw)
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token

    def prepare_stock(self, hero, uid, owner_slot, normalized):
        self.install()
        if self.memory.u32(self.page + HEADER):
            raise OSError('上次原版装备事务未确认，请重新读取')
        operation = normalized['stock_operation']
        definition = STOCK_OPERATIONS.get(operation)
        items = normalized['stock_items']
        if definition:
            if definition['min'] <= len(items) <= definition['max']:
                if len({r['tag'] for r in items}) != len(items):
                    raise ValueError('原版装备事务参数异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0, self.token, hero, uid, owner_slot, normalized['tag'], normalized['context_id'], normalized['item_id'], normalized['item_type'], 0, len(items), 0, 0, 0, 0, 0, 12, 0, normalized['expected_packed_context'], normalized['raw_item_context'], 0, 0, normalized['item_pointer'], normalized['bag_index'], 0, 0, definition['id'], 0, normalized.get('stock_bag_begin', 0), normalized.get('stock_bag_end', 0)]
        packet = bytearray(64)
        vector = bytearray(128)
        objects = bytearray(256)
        tags = [r['tag'] for r in items]
        if operation == 'decompose':
            struct.pack_into('<I', packet, 16, tags[0])
        elif operation in ('craft', 'talent_stone'):
            struct.pack_into('<2I', packet, 16, normalized['stock_recipe_id'], 0)
            if operation == 'talent_stone':
                wallet = bytes.fromhex(normalized['stock_wallet_raw'])
                if len(wallet) == 8:
                    if not 0 <= normalized['stock_wallet_marker'] <= 255:
                        raise ValueError('匠人钱包快照异常')
                struct.pack_into('<2I', packet, 28, normalized['stock_input_before'], normalized['stock_output_before'])
                packet[48:56] = wallet
                struct.pack_into('<I', packet, 56, normalized['stock_wallet_marker'])
            bag_raw = bytes.fromhex(normalized['stock_bag_raw'])
            if 3840 <= len(bag_raw) <= 7680:
                if len(bag_raw) % 96:
                    raise ValueError('制作背包快照大小异常')
            self.memory.write(self.page + STOCK_BAG_SNAPSHOT, bag_raw)
        elif operation in ('reroll', 'strengthen', 'combine_essence'):
            struct.pack_into('<2I', packet, 16, self.page + STOCK_VECTOR, len(items))
            for index, tag in enumerate(tags):
                struct.pack_into('<I', vector, index * 4, self.page + STOCK_OBJECTS + index * 12)
                struct.pack_into('<I', objects, index * 12 + 8, tag)
        elif operation == 'refine':
            struct.pack_into('<3I', packet, 16, self.page + STOCK_VECTOR, self.page + STOCK_VECTOR + len(items) * 4, self.page + STOCK_VECTOR + len(items) * 4)
            struct.pack_into('<' + str(len(tags)) + 'I', vector, 0, *tags)
        else:
            head = self.page + STOCK_OBJECTS
            nodes = [head + 12 * (i + 1) for i in range(len(tags))]
            struct.pack_into('<2I', objects, 0, nodes[0], nodes[-1])
            for i, tag in enumerate(tags):
                struct.pack_into('<3I', objects, (i + 1) * 12, nodes[i + 1] if i + 1 < len(tags) else head, nodes[i - 1] if i else head, tag)
            struct.pack_into('<2I', packet, 16, head, len(tags))
        self.memory.write(self.page + HEADER, struct.pack('<30I', *words))
        self.memory.write(self.page + ITEM_SNAPSHOT, bytes.fromhex(normalized['raw_item_snapshot']))
        self.memory.write(self.page + STOCK_ITEMS, b''.join((struct.pack('<2I', r['tag'], r['pointer']) + bytes.fromhex(r['raw_item_snapshot']) for r in items)))
        self.memory.write(self.page + STOCK_PACKET, packet)
        self.memory.write(self.page + STOCK_VECTOR, vector)
        self.memory.write(self.page + STOCK_OBJECTS, objects)
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token

    def prepare_storage(self, hero, uid, owner_slot, normalized):
        self.install()
        if self.memory.u32(self.page + HEADER):
            raise OSError('上次仓库转移请求未确认，请重新读取')
        operation = normalized['native_operation']
        raw = bytes.fromhex(normalized['raw_item_snapshot'])
        bag_raw = bytes.fromhex(normalized['bag_raw'])
        if operation in (7, 8) and len(raw) == 96:
            if 3840 <= len(bag_raw) <= 7680:
                if len(bag_raw) % 96 or normalized['bag_end'] - normalized['bag_begin'] != len(bag_raw) or struct.unpack_from('<I', raw, 92)[0] != normalized['tag']:
                    raise ValueError('扩展仓库原版转移快照异常')
        self.token = secrets.randbelow(2147483646) + 1
        words = [0] * 32
        words[:6] = [0, self.token, hero, uid, owner_slot, normalized['tag']]
        words[22], words[16] = normalized['pointer'], 16
        words[26:32] = [operation, normalized['expanded_head'], normalized['expanded_count'], normalized['expanded_pages'], normalized['bag_begin'], normalized['bag_end']]
        packet[16], packet = operation, bytearray(64)
        struct.pack_into('<I', packet, 20, normalized['tag'])
        self.memory.write(self.page + HEADER, struct.pack('<32I', *words))
        self.memory.write(self.page + ITEM_SNAPSHOT, raw)
        self.memory.write(self.page + STOCK_BAG_SNAPSHOT, bag_raw)
        self.memory.write(self.page + STOCK_PACKET, packet)
        self.memory.write(self.page + HEADER, struct.pack('<I', 1))
        return self.token


