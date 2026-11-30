'''Read-only skill metadata and conservative automation policy for 3.11.01.

The native cast bridge checks the *current* cost, effective level and cooldown.
Lua base costs are descriptive; equipment can alter the effective skill level.
'''

from __future__ import annotations
import struct
TARGET_SKILLS = {29: 1, 30: 1, 35: 1, 39: 1, 40: 1, 57: 2, 63: 2, 72: 2}
COORDINATE_SKILLS = {33: 1, 36: 1, 41: 1}
AUTOMATED_SKILLS = {**TARGET_SKILLS, **COORDINATE_SKILLS}
SUPPORT_SKILLS = {37: 1, 56: 2, 58: 2, 60: 2, 62: 2, 64: 2, 65: 2, 66: 2, 68: 2, 69: 2, 71: 2}
SUMMON_SKILLS = frozenset((62, 64, 65, 66, 68, 71))
CAST_STATUS = {0: 'invalid', 1: 'cast', 2: 'insufficient_mp', 3: 'cooldown', 4: 'blocked'}

def read_support_state(memory, base, hero, *, hp=None, max_hp=None):
    '''Read actual current Hero flags/expiry, matching original spell cases.

    Shield 478589 writes bit20000000/expiry+AC; armour original
    AddState 4D28A2 writes bit01000000/expiry+B4; invisibility 4D2945
    writes bit00800000/expiry+B8. Clock is original World+188, never wall time.
    '''

    base = int(base)
    hero = int(hero)
    if 65536 <= hero <= 2147483647:
        if hero & 3:
            raise OSError('角色对象异常')
    identity = memory.read(hero, 16)
    if struct.unpack_from('<I', identity, 12)[0] != 1:
        raise OSError('增益读取对象不是当前角色')
    world = _u32(memory, base + 1894916)
    if 65536 <= world <= 2147483647:
        if world & 3:
            raise OSError('原版效果时钟尚未就绪')
    now = _u32(memory, world + 392)
    raw = memory.read(hero + 160, 28)
    flags = struct.unpack_from('<I', raw)[0]
    result = {}
    for sid, bit, offset in ((37, 536870912, 12), (58, 16777216, 20), (60, 8388608, 24)):
        expiry = struct.unpack_from('<I', raw, offset)[0]
        active = bool(flags & bit) and now <= expiry
        result[sid] = {'verified': True, 'needed': not active, 'active': active, 'remaining_ms': max(0, expiry - now) if active else 0, 'target': None}
    if type(hp) is int and type(max_hp) is int:
        if 0 <= hp <= max_hp and max_hp > 0:
            for sid in (56, 69):
                result[sid] = {'verified': True, 'needed': 0 < hp * 100 < max_hp * 95, 'target': None, 'hp': hp, 'max_hp': max_hp}
    if memory.read(hero, 16) != identity or _u32(memory, base + 1894916) != world:
        raise OSError('读取增益时角色或原版世界已变化')
    if memory.read(hero + 160, 28) != raw:
        raise OSError('原版增益正在变化，请重新读取')
    return result

def apply_skill_timing(state, boosts):
    """Use only verified native timing for the automation's retry schedule."""

    interval = boosts.get('attack_interval_ms', 0)
    zero = boosts.get('no_skill_cooldown', False)
    if boosts.get('verified') is True and boosts.get('active') is True and type(zero) is bool and type(interval) is int:
        if not interval != 0 or 150 <= interval <= 2000:
            if not interval and not zero:
                return state
    rows = []
    for row in state.get('skills', ()):
        if row.get('supported') is True or row.get('support_supported') is True:
            rows.append({**row, 'base_cooldown_ms': row.get('cooldown_ms'), 'cooldown_ms': 0 if zero else interval, 'cooldown_overridden': True, 'action_interval_ms': interval or 1500, 'no_skill_cooldown': zero})
        else:
            rows.append(row)
    return {**state, 'skills': rows}

def _u32(memory, address):
    return struct.unpack('<I', memory.read(address, 4))[0]

def _record(memory, base, skill_id):
    head, count = struct.unpack('<II', memory.read(base + 3707256, 8))
    if not head or count > 10000:
        raise OSError('技能目录尚未载入或布局不符')
    node = _u32(memory, head + 4)
    seen = set()
    while node != head:
        if not node or node in seen or len(seen) > count:
            raise OSError('技能目录发生变化，请重新读取')
        seen.add(node)
        raw = memory.read(node, 144)
        if raw[13]:
            raise OSError('技能目录节点无效')
        key = struct.unpack_from('<I', raw, 16)[0]
        if key == skill_id:
            if struct.unpack_from('<I', raw, 20)[0] != key:
                raise OSError('技能目录编号不一致')
            return raw
        node = struct.unpack_from('<I', raw, 0 if skill_id < key else 8)[0]

def read_combat_state(memory, base, player, catalog_skills, learned_skills):
    """Return mp/job/skills; learned_skills is the backend's native readback.

    Rows keep unsupported/unlearned entries for a useful UI explanation.
    cost_mp=None means dynamic cost must be checked by the native bridge.
    """

    base, player = int(base), int(player)
    scene = _u32(memory, base + 8992332)
    if not scene or _u32(memory, scene + 48) != player:
        raise OSError('当前角色或场景已变化')
    job = memory.read(player + 1886, 1)[0]
    mp = _u32(memory, player + 176)
    if job not in range(4):
        raise OSError('角色职业读取失败')
    learned = {int(row['id']): int(row['level']) for row in learned_skills or []}
    details = memory.read(player + 2184, 400)
    client_levels = {}
    for offset in range(0, len(details), 16):
        sid = struct.unpack_from('<H', details, offset + 14)[0]
        level = details[offset + 12]
        if sid:
            client_levels[sid] = level
    rows = []
    values = catalog_skills.values() if isinstance(catalog_skills, dict) else catalog_skills
    for entry in values:
        sid = int(entry['id'])
        if int(entry['job']) != job:
            continue
        level = learned.get(sid, 0)
        row = {'id': sid, 'name': entry['name'], 'job': job, 'level': level, 'cost_mp': None, 'base_cost_mp': None, 'cooldown_ms': None, 'range': 6 if sid in AUTOMATED_SKILLS else None, 'supported': False, 'support_supported': False, 'native_cost_checked': sid in AUTOMATED_SKILLS or sid in SUPPORT_SKILLS, 'target_mode': 'summon' if sid in SUMMON_SKILLS else 'self' if sid in SUPPORT_SKILLS else 'coordinate' if sid in COORDINATE_SKILLS else 'target', 'reason': '尚未核准该技能的挂机主动施法；可使用普攻'}
        if level <= 0:
            row['reason'] = '当前角色尚未学习'
        elif client_levels.get(sid, 0) != level:
            row['reason'] = '客户端技能等级尚未同步'
        else:
            raw = _record(memory, base, sid)
            if raw:
                record_job = struct.unpack_from('<I', raw, 24)[0]
                cooldown = struct.unpack_from('<i', raw, 28)[0]
                passive = raw[44]
                begin, end, capacity = struct.unpack_from('<III', raw, 128)
                if record_job == job and begin:
                    if begin <= end <= capacity and not (end - begin) % 32:
                        if 1 <= (end - begin) // 32 <= 20:
                            if 1 <= level <= (end - begin) // 32:
                                if cooldown < 0:
                                    raise OSError('技能配置或等级无效')
                first = struct.unpack('<3i', memory.read(begin, 12))
                if first[0] == 0:
                    if not 0 <= first[2] <= 100000:
                        raise OSError('技能耗蓝配置无效')
                row['base_cost_mp'] = first[2] + (first[2] // 8 + 1) * (level - 1)
                row['cooldown_ms'] = cooldown + 1500
                if passive:
                    row['reason'] = '被动技能，无需主动施放'
                elif AUTOMATED_SKILLS.get(sid) == job:
                    row['supported'] = True
                    row['reason'] = '原版需装备可用护符；缺材料时可回普攻' if sid == 57 else '施放前由原游戏核准当前耗蓝和冷却'
                elif SUPPORT_SKILLS.get(sid) == job:
                    row['support_supported'] = True
                    row['reason'] = '原版自身/召唤路径；自动使用前需核准当前效果或召唤数量'
        rows.append(row)
        continue
    if _u32(memory, base + 8992332) != scene or _u32(memory, scene + 48) != player:
        raise OSError('读取技能期间角色或场景已变化')
    return {'mp': mp, 'job': job, 'skills': rows}

