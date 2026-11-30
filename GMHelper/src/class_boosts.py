"""Own reversible, fingerprinted native class/wear hooks in both game processes.

Every wrapper is generated from matched executable instructions. Authorization
is enabled only after the complete pair is installed and the same GM actor is
verified. Removal disables headers first; executable pages are never freed, so
in-flight returns remain valid. Exact complete code fingerprints permit recovery
of this version's orphaned pages, while unknown patches are never overwritten.
"""

from __future__ import annotations
import ctypes as C
import os
import struct
import time
from boost_common import (HookContext, jump, FLAG_DURABILITY, FLAG_WARRIOR_FIRE)
from durability_boost import HOOKS as WEAR_HOOKS
from caster_boost import HOOKS as MANA_HOOKS
from warrior_boost import HOOKS as FIRE_HOOKS
from summon_boost import HOOKS as SUMMON_HOOKS
from attack_speed_boost import (SERVER_HOOKS as SERVER_SPEED_HOOKS, MIN_ATTACK_INTERVAL_MS as SERVER_MIN_INTERVAL, MAX_ATTACK_INTERVAL_MS as SERVER_MAX_INTERVAL)
from client_attack_speed import (HOOKS as CLIENT_SPEED_HOOKS, MIN_ATTACK_INTERVAL_MS as CLIENT_MIN_INTERVAL, MAX_ATTACK_INTERVAL_MS as CLIENT_MAX_INTERVAL)
from ring_boost import HOOKS as RING_HOOKS
from gm_damage_boost import HOOKS as DAMAGE_HOOKS
from client_ring_boost import HOOKS as CLIENT_RING_HOOKS
from action_speed_boost import HOOKS as SERVER_ACTION_HOOKS
from client_action_speed import HOOKS as CLIENT_ACTION_HOOKS
from movement_speed_boost import HOOKS as MOVE_HOOKS
from zero_skill_cooldown import HOOKS as ZERO_COOLDOWN_HOOKS
from expanded_summons import HOOKS as EXPANDED_SUMMON_HOOKS
from gm_aggro_boost import HOOKS as AGGRO_HOOKS
from native_feature_broker import (NATIVE_PARAMETER_HOOKS, NATIVE_PARAMETER_OFFSETS, NATIVE_PARAMETER_BITS, NATIVE_PARAMETER_RANGES, validate_native_parameters)
from player_damage_boost import (HOOKS as PLAYER_DAMAGE_HOOKS, validate_damage_percent, DAMAGE_PERCENT_OFFSET, DAMAGE_COUNT_OFFSET)
from potion_cost_boost import (HOOKS as POTION_HOOKS, POTION_FLAG_OFFSET, POTION_COUNT_OFFSET)
from win32_memory import (ProcessMemory, k32, _check)
LEGACY_HOOKS = WEAR_HOOKS + MANA_HOOKS + FIRE_HOOKS + SUMMON_HOOKS
V2_HOOKS = LEGACY_HOOKS + SERVER_SPEED_HOOKS + CLIENT_SPEED_HOOKS
V3_HOOKS = V2_HOOKS + RING_HOOKS + DAMAGE_HOOKS + CLIENT_RING_HOOKS
_client_action_replacements = {(spec.side, spec.va): spec for spec in CLIENT_ACTION_HOOKS}
_v3_entries = {(spec.side, spec.va) for spec in V3_HOOKS}
V4_HOOKS = tuple((_client_action_replacements.get((spec.side, spec.va), spec) for spec in V3_HOOKS)) + SERVER_ACTION_HOOKS + tuple((spec for spec in CLIENT_ACTION_HOOKS if (spec.side, spec.va) not in _v3_entries)) + MOVE_HOOKS
_zero_replacements = {(spec.side, spec.va): spec for spec in ZERO_COOLDOWN_HOOKS}
_summon_replacements = {(spec.side, spec.va): spec for spec in EXPANDED_SUMMON_HOOKS}
V5_HOOKS = tuple((_summon_replacements.get((spec.side, spec.va), _zero_replacements.get((spec.side, spec.va), spec)) for spec in V4_HOOKS)) + tuple((spec for spec in EXPANDED_SUMMON_HOOKS if (spec.side, spec.va) not in {(row.side, row.va) for row in V4_HOOKS}))
V6_HOOKS = V5_HOOKS + AGGRO_HOOKS
V7_HOOKS = V6_HOOKS + NATIVE_PARAMETER_HOOKS
V8_HOOKS = V7_HOOKS + PLAYER_DAMAGE_HOOKS
HOOKS = V8_HOOKS + POTION_HOOKS
if len({(spec.side, spec.va) for spec in HOOKS}) != len(HOOKS):
    raise ValueError('职业强化原生入口重复')
RING_OPTIONS = {'ring_paralysis': 1, 'ring_shield': 2, 'ring_revive': 4, 'ring_teleport': 8}
ATTACK_INTERVAL_MIN_MS = max(SERVER_MIN_INTERVAL, CLIENT_MIN_INTERVAL)
ATTACK_INTERVAL_MAX_MS = min(SERVER_MAX_INTERVAL, CLIENT_MAX_INTERVAL)
if ATTACK_INTERVAL_MIN_MS > ATTACK_INTERVAL_MAX_MS:
    raise ValueError('客户端与服务端普通攻击间隔范围不一致')

def default_boosts():
    return {'active': False, 'installed': False, 'verified': True, 'warning': '', 'no_durability': False, 'warrior_fire': False, 'no_mana': False, 'summon_limit': 0, 'summon_max': 15, 'attack_interval_ms': 0, 'speed_count': 0, 'client_speed_count': 0, 'client_animation_count': 0, 'move_speed': 0, 'move_count': 0, 'client_move_count': 0, 'spell_interval_count': 0, 'client_spell_interval_count': 0, 'spell_cooldown_count': 0, 'client_spell_cooldown_count': 0, 'no_skill_cooldown': False, 'zero_cooldown_count': 0, 'client_zero_cooldown_count': 0, **{key: False for key in RING_OPTIONS}, 'normal_damage': False, 'normal_aggro': False, 'aggro_count': 0, 'ring_count': 0, 'client_ring_count': 0, 'gm_damage_count': 0, 'fire_count': 0, 'mana_count': 0, 'durability_count': 0, 'summon_count': 0, 'pet_count': 0, 'ring_parameters': {}, 'native_parameter_count': 0, 'damage_percent': 0, 'player_damage_count': 0, 'no_potion_cost': False, 'potion_cost_count': 0}

class ClassBoostExtensions:
    CLIENT_BASE = 4194304
    PAGE_SIZE = 262144
    DATA_OFFSET = 253952
    MARKER_OFFSET = 260096
    V5_PAGE_SIZE = 262144
    V5_DATA_OFFSET = 253952
    V5_MARKER_OFFSET = 260096
    V4_PAGE_SIZE = 131072
    V4_DATA_OFFSET = 122880
    V4_MARKER_OFFSET = 129024
    LEGACY_PAGE_SIZE = 65536
    LEGACY_DATA_OFFSET = 61440
    LEGACY_MARKER_OFFSET = 63488
    MAGIC = b'BMBOOST1'
    VERSION = 9
    STRIDE = 4096
    def __init__(self, client_pid, client_base, server_pid, server_base, player, hero, handler, summon_cleanup=None, summon_start=None):
        if client_base != self.CLIENT_BASE:
            raise OSError('当前客户端仅支持已核准的固定基址 0x400000')
        self.memories = {}
        try:
            self.memories['client'] = ProcessMemory(client_pid, writable=True)
            self.memories['server'] = ProcessMemory(server_pid, writable=True)
            self.bases = {'client': client_base, 'server': server_base}
            self.actors = {'client': player, 'server': hero}
            self.handler = handler
            self.summon_cleanup = summon_cleanup
            self.summon_start = summon_start
            self.pages = {}
            self.page_versions = {}
            self.records = []
            self._thread_cleanup_error = None
            self.warning = ''
            self.closed = False
            slots = struct.unpack('<16I', self.memories['server'].read(self.va('server', 6085088), 64))
            if slots.count(hero) == 1:
                if sum((bool(x) for x in slots)) != 1:
                    raise OSError('职业强化要求单机只有当前一个角色')
            self.slots = {'server': self.va('server', 6085088) + slots.index(hero) * 4, 'client': self.va('client', 7901792)}
            self._identity(require_gm=False)
            return
        except Exception as original_error:
            errors = []
            for memory in self.memories.values():
                try:
                    memory.close()
                except Exception as error:
                    errors.append(error)
                    continue

    def va(self, side, preferred):
        return self.bases[side] + preferred - 4194304

    def _alive(self, side):
        memory = self.memories[side]
        if not memory.handle:
            return False
        code = C.c_uint32()
        _check(k32.GetExitCodeProcess(memory.handle, C.byref(code)), '查询职业强化进程失败')
        return code.value == 259

    def _identity(self, require_gm=True):
        if self.closed:
            raise OSError('职业强化连接已关闭')
        if not all((self._alive(side) for side in self.memories)):
            raise OSError('游戏已退出')
        client, server = self.memories['client'], self.memories['server']
        player, hero = self.actors['client'], self.actors['server']
        if client.u32(self.slots['client']) != player or server.u32(self.slots['server']) != hero:
            raise OSError('职业强化角色已退出或切换')
        if server.u32(self.va('server', 6155108)) != 1 or server.u32(hero) != self.va('server', 5884676) or server.u32(hero + 4) != self.handler or server.u32(hero + 12) != 1 or client.u32(player + 44) != self.handler:
            raise OSError('职业强化身份与当前单机角色不一致')
        job = client.u8(player + 1886)
        if job not in range(4) or server.u8(hero + 16) != job:
            raise OSError('职业强化职业状态未同步')
        if require_gm and server.u8(hero + 372) != 1:
            raise OSError('职业强化需要开启 GM')
        return job

    def _specs(self, side, version=None):
        if version is None or version == self.VERSION:
            specs = HOOKS
        elif version == 1:
            specs = LEGACY_HOOKS
        elif version == 2:
            specs = V2_HOOKS
        elif version == 3:
            specs = V3_HOOKS
        elif version == 4:
            specs = V4_HOOKS
        elif version == 5:
            specs = V5_HOOKS
        elif version == 6:
            specs = V6_HOOKS
        elif version == 7:
            specs = V7_HOOKS
        elif version == 8:
            specs = V8_HOOKS
        else:
            raise OSError('职业强化代码页版本无法核对，未覆盖')
        return tuple((spec for spec in specs if spec.side == side))

    @classmethod
    def _geometry(cls, version=None):
        if version is None or version == cls.VERSION:
            return cls.PAGE_SIZE, cls.DATA_OFFSET, cls.MARKER_OFFSET
        if version in (1, 2, 3):
            return cls.LEGACY_PAGE_SIZE, cls.LEGACY_DATA_OFFSET, cls.LEGACY_MARKER_OFFSET
        if version == 4:
            return cls.V4_PAGE_SIZE, cls.V4_DATA_OFFSET, cls.V4_MARKER_OFFSET
        if version in (5, 6, 7, 8):
            return cls.V5_PAGE_SIZE, cls.V5_DATA_OFFSET, cls.V5_MARKER_OFFSET
        raise OSError('职业强化代码页版本无法核对，未覆盖')

    def _data_offset(self, side):
        return self._geometry(self.page_versions.get(side, self.VERSION))[1]

    def _native_entries(self):
        '''Confirm inactive code without adopting or writing an unknown hook.'''

        if self.closed:
            raise OSError('职业强化连接已关闭')
        for side in self.memories:
            if self._alive(side):
                continue
            raise OSError('游戏已退出')
        for spec in HOOKS:
            if not self.memories[spec.side].read(self.va(spec.side, spec.va), len(spec.original)) != spec.original:
                continue
            raise OSError('职业强化入口尚未恢复或存在未知修改，请重新连接核对')

    def _layout(self, side, page, slot=None, version=None):
        contexts = []
        _, data_offset, _ = self._geometry(version)
        expected = bytearray(data_offset)
        for index, spec in enumerate(self._specs(side, version)):
            offset = index * self.STRIDE
            if offset + 3072 > data_offset:
                raise OSError('职业强化代码页容量不足')
            context = HookContext(self.bases[side], page + offset, page + data_offset, page + offset + 2560, self.slots[side] if slot is None else slot)
            body = spec.build(context)
            original = spec.native_trampoline(context, context.trampoline)
            retire_address = page + offset + 2816
            if spec.opcode == 232:
                retire = b'\xe8' + struct.pack('<i', context.code - retire_address - 5)
            else:
                retire = jump(retire_address, context.code)
            retire += b'\x90' * (len(spec.original) - 5)
            retire += jump(retire_address + len(spec.original), self.va(side, spec.va) + len(spec.original))
            if len(body) > 2560 or len(original) > 256 or len(retire) > 256:
                raise OSError('职业强化原生代码超出分配区')
            for at, raw in (offset, body), (offset + 2560, original), (offset + 2816, retire):
                expected[at:at + len(raw)] = raw
            contexts.append({'spec': spec, 'side': side, 'context': context, 'address': self.va(side, spec.va), 'patch': spec.patch(context), 'retire': retire_address})
            continue
        return bytes(expected), contexts

    def _current_layout(self):
        '''Pending legacy/partial records cannot be reused as a new profile.'''

        if set(self.pages) != {'server', 'client'}:
            return False
        if self.page_versions != {'server': self.VERSION, 'client': self.VERSION}:
            return False
        expected = self._specs('server') + self._specs('client')
        if tuple((record['spec'] for record in self.records)) != expected:
            return False
        for side in ('server', 'client'):
            rows = [record for record in self.records if record['side'] == side]
            for index, record in enumerate(rows):
                context = record['context']
                page = self.pages[side]
                if context.hero_slot == self.slots[side] and context.code == page + index * self.STRIDE:
                    if not context.data != page + self.DATA_OFFSET:
                        continue
                return False
        return True

    def _entry_states(self):
        states = []
        for record in self.records:
            spec = record['spec']
            actual = self.memories[record['side']].read(record['address'], len(spec.original))
            if actual == spec.original:
                states.append(False)
            elif actual == record['patch']:
                states.append(True)
            else:
                raise OSError('职业强化入口出现未知修改，未覆盖')
        return states

    @property
    def installed(self):
        return bool(self.records) and all(self._entry_states())

    def _remember_failure(self, error):
        if any((name in ('恢复游戏线程运行', '恢复游戏线程位置') for name, _ in getattr(error, 'cleanup_errors', ()))):
            self._thread_cleanup_error = error

    def recover_owned(self):
        '''Recover only complete, matching pages after obtaining the GM mutex.'''

        if self._thread_cleanup_error:
            raise OSError('游戏线程恢复未确认，请重启游戏') from self._thread_cleanup_error
        if self.pages or self.records:
            self._uninstall()
            return True
        found = {}
        for side in ('server', 'client'):
            memory = self.memories[side]
            pages = []
            patched_specs = []
            for index, spec in enumerate(self._specs(side)):
                address = self.va(side, spec.va)
                actual = memory.read(address, len(spec.original))
                if actual == spec.original:
                    pass
            continue
            if actual[0] != spec.opcode or actual[5:] != b'\x90' * (len(actual) - 5):
                raise OSError('职业强化入口有未知修改，未覆盖')
            page = address + 5 + struct.unpack_from('<i', actual, 1)[0] - index * self.STRIDE
            if page < 65536 or page > 2147352576 or page % 4096:
                raise OSError('职业强化旧页地址无法核对，未覆盖')
            pages.append(page)
            patched_specs.append((index, spec))
            continue
            if not pages:
                continue
            if len(set(pages)) != 1:
                raise OSError('职业强化入口不属于同一代码页，未覆盖')
            page = pages[0]
            markers = []
            for marker_offset, versions in (self.LEGACY_MARKER_OFFSET, (1, 2, 3)), (self.V4_MARKER_OFFSET, (4,)), (self.MARKER_OFFSET, (5, 6, 7, 8, self.VERSION)):
                try:
                    marker = struct.unpack('<8s4I', memory.read(page + marker_offset, 24))
                except OSError:
                    continue
                magic, version, owner_pid, game_pid, side_id = marker
                if magic != self.MAGIC:
                    continue
                if version not in versions:
                    continue
                if not owner_pid:
                    continue
                if game_pid != memory.pid:
                    continue
                if side_id == (1 if side == 'server' else 2):
                    markers.append(marker)
            if len(markers) != 1:
                raise OSError('职业强化代码页标识不匹配，未覆盖')
            _, version, _, _, _ = markers[0]
            page_size, data_offset, _ = self._geometry(version)
            raw = memory.read(page, page_size)
            version_specs = self._specs(side, version)
            if any((index >= len(version_specs) or (spec.va, spec.original, spec.opcode) != (version_specs[index].va, version_specs[index].original, version_specs[index].opcode) for index, spec in patched_specs)):
                raise OSError('职业强化旧页与新增入口混合，未覆盖')
            actor, handler, auth, flags, slot, limit, jobs, interval = struct.unpack_from('<8I', raw, data_offset)
            valid_slots = range(self.va('server', 6085088), self.va('server', 6085088) + 64, 4) if side == 'server' else (self.va('client', 7901792),)
            if 65536 <= actor < 2147483648 and not actor % 4:
                if 1 <= handler < 2147483648 and auth in (0, 1) and not flags & -32:
                    if 0 <= limit:
                        if not limit <= (15 if version >= 5 else 3) or jobs & -16 or slot not in valid_slots:
                            raise OSError('职业强化旧页数据无法核对，未覆盖')
            if version == 1:
                if interval or any(struct.unpack_from('<2I', raw, data_offset + 48)):
                    raise OSError('职业强化旧版保留字段不匹配，未覆盖')
            elif interval:
                if not ATTACK_INTERVAL_MIN_MS <= interval <= ATTACK_INTERVAL_MAX_MS:
                    raise OSError('职业强化旧页攻击间隔无法核对，未覆盖')
            ring_flags, ring_count, normal_damage, damage_count = struct.unpack_from('<4I', raw, data_offset + 56)
            if version < 3 and any((ring_flags, ring_count, normal_damage, damage_count)):
                raise OSError('职业强化旧版特性保留字段不匹配，未覆盖')
            if version >= 3:
                if ring_flags & -16 or normal_damage not in (0, 1):
                    raise OSError('职业强化旧页特性设置值异常，未覆盖')
            move_speed, move_count, spell_count, cooldown_count = struct.unpack_from('<4I', raw, data_offset + 72)
            if version < 4 and any((move_speed, move_count, spell_count, cooldown_count)):
                raise OSError('职业强化旧版速度保留字段不匹配，未覆盖')
            if version >= 4 and move_speed > 10:
                raise OSError('职业强化旧页移动速度设置值异常，未覆盖')
            zero_cooldown, zero_count = struct.unpack_from('<2I', raw, data_offset + 88)
            if version < 5 and any((zero_cooldown, zero_count)):
                raise OSError('职业强化旧版零冷却保留字段不匹配，未覆盖')
            if version >= 5 and zero_cooldown not in (0, 1):
                raise OSError('职业强化旧页零冷却设置值异常，未覆盖')
            tracking, cleanup, cleanup_count, cleanup_return, inflight, gate, gate_thread = struct.unpack_from('<7I', raw, data_offset + 96)
            if version < 5:
                if any((tracking, cleanup, cleanup_count, cleanup_return, inflight, gate, gate_thread)) or any(raw[data_offset + 256:data_offset + 316]):
                    raise OSError('职业强化旧版召唤保留字段不匹配，未覆盖')
            if version >= 5:
                if tracking in (0, 1) and cleanup in (0, 1) and (not side == 'client' or not any((tracking, cleanup, cleanup_count, cleanup_return, inflight, gate, gate_thread))):
                    if inflight > 4096 or gate not in (0, 1):
                        raise OSError('职业强化旧页召唤生命周期数据无效，未覆盖')
            normal_aggro, aggro_count = struct.unpack_from('<2I', raw, data_offset + 124)
            if version < 6 and any((normal_aggro, aggro_count)):
                raise OSError('职业强化旧版仇恨保留字段不匹配，未覆盖')
            if version >= 6:
                if normal_aggro not in (0, 1) or side == 'client' and aggro_count:
                    raise OSError('职业强化旧页仇恨设置值异常，未覆盖')
            parameter_words = struct.unpack_from('<6I', raw, data_offset + 2048)
            if version < 7 and any(parameter_words):
                raise OSError('职业强化旧版戒指参数保留字段不匹配，未覆盖')
            if version >= 7:
                bits = parameter_words[0]
                if bits & -16 or side == 'client' and parameter_words[5]:
                    raise OSError('职业强化旧页戒指参数状态无效，未覆盖')
                for index, name in enumerate(NATIVE_PARAMETER_BITS, 1):
                    value = parameter_words[index]
                    low, high = NATIVE_PARAMETER_RANGES[name]
                    if bits & NATIVE_PARAMETER_BITS[name]:
                        if not low <= value <= high:
                            raise OSError('职业强化旧页戒指参数越界，未覆盖')
                    if bits & NATIVE_PARAMETER_BITS[name]:
                        continue
                    if not value:
                        continue
                    raise OSError('职业强化未启用的戒指参数不是零，未覆盖')
            damage_percent, player_damage_count = struct.unpack_from('<2I', raw, data_offset + DAMAGE_PERCENT_OFFSET)
            if version < 8 and any((damage_percent, player_damage_count)):
                raise OSError('职业强化旧版人物伤害保留字段不匹配，未覆盖')
            if version >= 8:
                try:
                    validate_damage_percent(damage_percent)
                except ValueError as error:
                    raise OSError('职业强化旧页人物伤害系数越界，未覆盖') from error
                if side == 'client' and player_damage_count:
                    raise OSError('客户端人物伤害计数异常，未覆盖')
            potion_flag, potion_count = struct.unpack_from('<2I', raw, data_offset + POTION_FLAG_OFFSET)
            if version < 9 and any((potion_flag, potion_count)):
                raise OSError('职业强化旧版药品损耗保留字段不匹配，未覆盖')
            if version >= 9:
                if potion_flag not in (0, 1) or side == 'client' and potion_count:
                    raise OSError('职业强化旧页药品损耗设置异常，未覆盖')
            expected, records = self._layout(side, page, slot, version)
            if raw[:data_offset] != expected:
                raise OSError('完整职业强化代码与本助手不符，未覆盖')
            found[side] = page, records, version
            continue
        if not found:
            return False
        if len({version for _, _, version in found.values()}) != 1:
            raise OSError('职业强化两端旧页版本不一致，未覆盖')
        self.pages = {side: page for side, (page, _, _) in found.items()}
        self.page_versions = {side: version for side, (_, _, version) in found.items()}
        self.records = [r for _, records, _ in found.values() for r in records]
        self._entry_states()
        self._uninstall()
        return True

    def _prepare(self):
        if self.pages or self.records:
            if self._current_layout():
                return
            self._uninstall()
        for spec in HOOKS:
            if not self.memories[spec.side].read(self.va(spec.side, spec.va), len(spec.original)) != spec.original:
                continue
            raise OSError('职业强化入口已变化，请重新连接核对')
        for side in ('server', 'client'):
            memory = self.memories[side]
            page = memory.allocate(self.PAGE_SIZE)
            self.pages[side] = page
            self.page_versions[side] = self.VERSION
            expected, records = self._layout(side, page)
            memory.write(page, expected)
            memory.write(page + self.DATA_OFFSET, struct.pack('<8I', self.actors[side], self.handler, 0, 0, self.slots[side], 0, 0, 0) + b'\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00\x00')
            memory.write(page + self.MARKER_OFFSET, struct.pack('<8s4I', self.MAGIC, self.VERSION, os.getpid(), memory.pid, 1 if side == 'server' else 2))
            self.records.extend(records)
            _check(k32.FlushInstructionCache(memory.handle, page, self.PAGE_SIZE), '刷新职业强化代码失败')
            continue

    def configure(self, *, no_durability=False, warrior_fire=False, no_mana=False, summon_limit=0, attack_interval_ms=0, ring_paralysis=False, ring_shield=False, ring_revive=False, ring_teleport=False, normal_damage=False, move_speed=0, no_skill_cooldown=False, normal_aggro=False, ring_parameters=None, damage_percent=0, no_potion_cost=False):
        parameter_values = validate_native_parameters({} if ring_parameters is None else ring_parameters)
        damage_percent = validate_damage_percent(damage_percent)
        ring_values = dict(ring_paralysis=ring_paralysis, ring_shield=ring_shield, ring_revive=ring_revive, ring_teleport=ring_teleport)
        if any((type(v) is not bool for v in (no_durability, warrior_fire, no_mana, normal_damage, no_skill_cooldown, normal_aggro, no_potion_cost, *ring_values.values()))):
            raise ValueError('职业强化开关需要布尔值')
        if type(summon_limit) is int:
            if not 0 <= summon_limit <= 15:
                raise ValueError('召唤数量需要 1–15，0 恢复原版')
        if type(move_speed) is int:
            if not 0 <= move_speed <= 10:
                raise ValueError('持续移动速度需要0（原版）或1–10')
        if type(attack_interval_ms) is int:
            if attack_interval_ms != 0:
                if not ATTACK_INTERVAL_MIN_MS <= attack_interval_ms <= ATTACK_INTERVAL_MAX_MS:
                    raise ValueError(f'攻击与施法间隔需要0（原版）或{ATTACK_INTERVAL_MIN_MS}–{ATTACK_INTERVAL_MAX_MS}毫秒')
        if not any((no_durability, warrior_fire, no_mana, summon_limit, attack_interval_ms, normal_damage, move_speed, no_skill_cooldown, normal_aggro, damage_percent, no_potion_cost, parameter_values['native_parameter_flags'], *ring_values.values())):
            self._uninstall()
            state = self.snapshot()
            if not state['verified']:
                raise OSError(state['warning'])
            return state
        try:
            if self._thread_cleanup_error:
                raise OSError('游戏线程恢复未确认，请重启游戏') from self._thread_cleanup_error
            job = self._identity()
        except Exception as identity_error:
            if self.pages or self.records:
                try:
                    self._uninstall()
                except Exception as cleanup_error:
                    raise OSError(f'{identity_error}；恢复失败：{cleanup_error}') from identity_error
                raise
            raise
        if warrior_fire and job != 0:
            raise OSError('刀刀烈火仅适用于战士')
        if summon_limit and job != 2:
            raise OSError('召唤数量强化仅适用于道士')
        try:
            self._prepare()
            for record, state in zip(self.records, self._entry_states()):
                if state:
                    continue
                memory = self.memories[record['side']]
                memory.patch_code(record['address'], record['spec'].original, record['patch'], record['context'].trampoline)
        except Exception as install_error:
            try:
                self._uninstall()
            except Exception as cleanup_error:
                raise OSError(f'职业强化设置失败：{install_error}；恢复失败：{cleanup_error}') from install_error
            raise
        self._identity()
        flags = (FLAG_DURABILITY if no_durability else 0) | (FLAG_WARRIOR_FIRE if warrior_fire else 0)
        for side, page in self.pages.items():
            self.memories[side].write(page + self.DATA_OFFSET + 8, struct.pack('<I', 0))
        if summon_limit <= 3:
            self._drain_summons()
        elif not self.memories['server'].u32(self.pages['server'] + self.DATA_OFFSET + 96):
            if any(struct.unpack('<12I', self.memories['server'].read(self.pages['server'] + self.DATA_OFFSET + 268, 48))):
                raise OSError('未授权召唤存储仍有额外随从，未重新初始化')
            if not callable(self.summon_start):
                raise OSError('原生召唤存储初始化通道不可用，未开启扩容')
            self.summon_start(self)
            if self.memories['server'].u32(self.pages['server'] + self.DATA_OFFSET + 96) != 1:
                raise OSError('原生召唤存储初始化尚未确认')
        for side, page in self.pages.items():
            self.memories[side].write(page + self.DATA_OFFSET + 12, struct.pack('<5I', flags, self.slots[side], summon_limit, 1 << job if no_mana else 0, attack_interval_ms))
            self.memories[side].write(page + self.DATA_OFFSET + 56, struct.pack('<I', sum((RING_OPTIONS[key] for key, value in ring_values.items() if value))))
            self.memories[side].write(page + self.DATA_OFFSET + 64, struct.pack('<I', int(normal_damage)))
            self.memories[side].write(page + self.DATA_OFFSET + 72, struct.pack('<I', move_speed))
            self.memories[side].write(page + self.DATA_OFFSET + 88, struct.pack('<I', int(no_skill_cooldown)))
            self.memories[side].write(page + self.DATA_OFFSET + 124, struct.pack('<I', int(normal_aggro)))
            self.memories[side].write(page + self.DATA_OFFSET + 2048, struct.pack('<5I', parameter_values['native_parameter_flags'], *(parameter_values.get(name, 0) for name in NATIVE_PARAMETER_BITS)))
            self.memories[side].write(page + self.DATA_OFFSET + DAMAGE_PERCENT_OFFSET, struct.pack('<I', damage_percent))
            self.memories[side].write(page + self.DATA_OFFSET + POTION_FLAG_OFFSET, struct.pack('<I', int(no_potion_cost)))
            continue
        for side, page in self.pages.items():
            self.memories[side].write(page + self.DATA_OFFSET + 8, struct.pack('<I', 1))
        state = self.snapshot()
        if not state['verified'] or not state['active']:
            raise OSError(state['warning'] or '职业强化未确认生效')
        return state

    def snapshot(self, identity=None):
        state = default_boosts()
        state['installed'] = bool(self.records)
        try:
            if self._thread_cleanup_error:
                raise OSError('游戏线程恢复未确认，请退出游戏后重连') from self._thread_cleanup_error
            if not self.pages:
                self._native_entries()
                return state
            if identity is not None and tuple(identity) != (self.actors['client'], self.actors['server'], self.handler):
                raise OSError('职业强化角色已切换')
            self._identity()
            if not self._current_layout():
                raise OSError('职业强化当前版本入口安装不完整')
            if not self.installed:
                raise OSError('职业强化入口安装不完整')
        except Exception as error:
            warning = str(error)
            try:
                self._uninstall()
            except Exception as cleanup:
                warning += '；' + str(cleanup)
        try:
            headers = {side: struct.unpack('<33I', self.memories[side].read(page + self.DATA_OFFSET, 132)) for side, page in self.pages.items()}
            if len(headers) != 2:
                raise OSError('职业强化客户端与服务端未同时就绪')
            for side, header in headers.items():
                if header[:3] == (self.actors[side], self.handler, 1):
                    if not header[4] != self.slots[side]:
                        continue
                raise OSError('职业强化授权已失效')
            server = headers['server']
            client = headers['client']
            if (server[3], server[5], server[6], server[7]) != (client[3], client[5], client[6], client[7]):
                raise OSError('职业强化两端状态未同步')
            if (server[14], server[16]) != (client[14], client[16]):
                raise OSError('特殊戒指特性两端状态未同步')
            if server[14] & -16 or server[16] not in (0, 1):
                raise OSError('特殊戒指特性设置值异常')
            if server[18] != client[18] or server[18] > 10:
                raise OSError('持续移动速度两端状态未同步或设置值异常')
            if server[22] != client[22] or server[22] not in (0, 1):
                raise OSError('技能零冷却两端状态未同步或设置值异常')
            if server[31] != client[31] or server[31] not in (0, 1) or client[32]:
                raise OSError('怪物主动攻击两端状态未同步或设置值异常')
        except Exception as error:
            warning = str(error)
            try:
                self._uninstall()
            except Exception as cleanup:
                warning += '；' + str(cleanup)
        try:
            parameter_headers = {side: struct.unpack('<6I', self.memories[side].read(page + self.DATA_OFFSET + 2048, 24)) for side, page in self.pages.items()}
            parameters = parameter_headers['server']
        except Exception as error:
            warning = str(error)
            try:
                self._uninstall()
            except Exception as cleanup:
                warning += '；' + str(cleanup)
        try:
            damage_headers = {side: struct.unpack('<2I', self.memories[side].read(page + self.DATA_OFFSET + DAMAGE_PERCENT_OFFSET, 8)) for side, page in self.pages.items()}
            damage_percent = validate_damage_percent(damage_headers['server'][0])
            if damage_percent != damage_headers['client'][0] or damage_headers['client'][1]:
                raise OSError('人物伤害系数两端状态不同或计数异常')
        except Exception as error:
            warning = str(error)
            try:
                self._uninstall()
            except Exception as cleanup:
                warning += '；' + str(cleanup)
        try:
            potion_headers = {side: struct.unpack('<2I', self.memories[side].read(page + self.DATA_OFFSET + POTION_FLAG_OFFSET, 8)) for side, page in self.pages.items()}
            if potion_headers['server'][0] not in (0, 1) or potion_headers['server'][0] != potion_headers['client'][0] or potion_headers['client'][1]:
                raise OSError('药品损耗两端状态不同或计数异常')
            if parameters[:5] != parameter_headers['client'][:5] or parameters[0] & -16 or parameter_headers['client'][5]:
                raise OSError('戒指参数两端状态未同步或设置值异常')
            normalized_parameters = {}
            for index, name in enumerate(NATIVE_PARAMETER_BITS, 1):
                value = parameters[index]
                low, high = NATIVE_PARAMETER_RANGES[name]
                if parameters[0] & NATIVE_PARAMETER_BITS[name]:
                    if not low <= value <= high:
                        raise OSError('戒指参数设置值越界')
                    normalized_parameters[name] = value
                else:
                    if not value:
                        continue
                    raise OSError('未启用的戒指参数必须为零')
            flags, limit, jobs, interval = server[3], server[5], server[6], server[7]
            if not flags & -32:
                if 0 <= limit <= 15:
                    if jobs & -16:
                        raise OSError('职业强化设置值异常')
            if server[24] not in (0, 1) or server[25] not in (0, 1) or server[29] not in (0, 1) or any(client[24:31]):
                raise OSError('召唤生命周期授权状态异常')
            if bool(server[24]) != (limit > 3) or server[25]:
                raise OSError('召唤扩容尚在清理或未完成授权')
            if interval:
                if not ATTACK_INTERVAL_MIN_MS <= interval <= ATTACK_INTERVAL_MAX_MS:
                    raise OSError('职业强化攻击间隔设置值异常')
            pets = struct.unpack('<15I', self.memories['server'].read(self.pages['server'] + self.DATA_OFFSET + 256, 60)) if server[24] else struct.unpack('<3I', self.memories['server'].read(self.actors['server'] + 17072, 12))
        except Exception as error:
            warning = str(error)
            try:
                self._uninstall()
            except Exception as cleanup:
                warning += '；' + str(cleanup)
        try:
            return {**state, 'active': bool(flags or limit or jobs or interval or server[14] or server[16] or server[18] or server[22] or server[31] or parameters[0] or damage_percent or potion_headers['server'][0]), 'installed': True, 'no_durability': bool(flags & FLAG_DURABILITY), 'warrior_fire': bool(flags & FLAG_WARRIOR_FIRE), 'no_mana': bool(jobs), 'summon_limit': limit, 'attack_interval_ms': interval, 'speed_count': server[12], 'client_speed_count': client[12], 'client_animation_count': client[13], 'move_speed': server[18], 'move_count': server[19], 'client_move_count': client[19], 'spell_interval_count': server[20], 'client_spell_interval_count': client[20], 'spell_cooldown_count': server[21], 'client_spell_cooldown_count': client[21], 'no_skill_cooldown': bool(server[22]), 'zero_cooldown_count': server[23], 'client_zero_cooldown_count': client[23], **{key: bool(server[14] & bit) for key, bit in RING_OPTIONS.items()}, 'normal_damage': bool(server[16]), 'ring_count': server[15], 'normal_aggro': bool(server[31]), 'aggro_count': server[32], 'ring_parameters': normalized_parameters, 'native_parameter_count': parameters[5], 'damage_percent': damage_percent, 'player_damage_count': damage_headers['server'][1], 'no_potion_cost': bool(potion_headers['server'][0]), 'potion_cost_count': potion_headers['server'][1], 'client_ring_count': client[15], 'gm_damage_count': server[17], 'fire_count': server[8], 'mana_count': server[9], 'durability_count': server[10], 'summon_count': server[11], 'pet_count': sum((bool(x) for x in pets))}
            limit
            page = interval
        except Exception as error:
            warning = str(error)
            try:
                self._uninstall()
            except Exception as cleanup:
                warning += '；' + str(cleanup)
        error = None
        del error
        return {**state, 'active': False, 'installed': bool(self.pages), 'verified': False, 'warning': warning}

    def _drain_summons(self):
        '''Retire extra pets on the original request thread before losing refs.'''

        page = self.pages.get('server')
        version = self.page_versions.get('server')
        if not page or version not in (5, 6, 7, 8, self.VERSION) or not self._alive('server'):
            return
        data_offset = self._geometry(version)[1]
        memory = self.memories['server']
        data = page + data_offset
        tracking = memory.u32(data + 96)
        if tracking not in (0, 1):
            raise OSError('召唤生命周期标记无效，未撤销存储')
        deadline = time.monotonic() + 3
        while memory.u32(data + 112) or memory.u32(data + 116):
            if time.monotonic() >= deadline:
                raise TimeoutError('召唤原生生成或管理仍在运行，保留清理入口，请稍后重试')
            time.sleep(0.02)
        if not tracking:
            if any(struct.unpack('<12I', memory.read(data + 268, 48))):
                raise OSError('未授权召唤存储仍有额外随从，未还原入口')
            return
        if memory.u32(data + 8):
            raise OSError('召唤清理前尚未撤销新生成授权')
        extras = struct.unpack('<12I', memory.read(data + 268, 48))
        registered = memory.u32(self.slots['server']) == memory.u32(data)
        if registered:
            if any((record['side'] == 'server' and not patched for record, patched in zip(self.records, self._entry_states()))):
                raise OSError('召唤清理原生入口不完整，保留随从存储')
            expected, _ = self._layout('server', page, version=version)
            if memory.read(page, data_offset) != expected:
                raise OSError('召唤清理代码无法完整核对，未调用')
            if memory.u32(data) != self.actors['server'] or memory.u32(data + 4) != self.handler or memory.u32(self.slots['server']) != self.actors['server']:
                raise OSError('额外召唤兽的原角色未完成退出清理，保留入口')
            if not callable(self.summon_cleanup):
                raise OSError('原生召唤清理通道不可用，保留随从存储与入口')
            self.summon_cleanup(self)
            if any(struct.unpack('<12I', memory.read(data + 268, 48))):
                raise OSError('额外召唤兽尚未清退，保留随从存储与入口')
            if memory.u32(data + 96):
                raise OSError('召唤存储尚未完成原生线程交接，保留入口')
        else:
            if any(struct.unpack('<15I', memory.read(data + 256, 60))):
                raise OSError('原角色未注册且召唤存储未清空，保留清理入口')
            memory.write(data + 96, b'\x00\x00\x00\x00')
        if memory.u32(data + 100) or memory.u32(data + 112) or memory.u32(data + 116):
            raise OSError('召唤原生清理或生成尚未完成，保留入口')
        if memory.u32(self.slots['server']) == memory.u32(data):
            hero = memory.u32(data)
            if memory.read(data + 256, 12) != memory.read(hero + 17072, 12):
                raise OSError('召唤前三槽尚未同步，保留入口')

    def _uninstall(self):
        errors = []
        alive = {}
        for side in self.memories:
            try:
                alive[side] = self._alive(side)
            except Exception as error:
                alive[side] = None
                errors.append(error)
                continue
        for side, page in self.pages.items():
            try:
                if alive[side]:
                    self.memories[side].write(page + self._data_offset(side) + 8, b'\x00\x00\x00\x00')
            except Exception as error:
                errors.append(error)
                continue
        states = []
        for record in self.records:
            try:
                if alive[record['side']] is None:
                    states.append(None)
                elif not alive[record['side']]:
                    states.append(False)
                else:
                    actual = self.memories[record['side']].read(record['address'], len(record['spec'].original))
                    if actual == record['spec'].original:
                        states.append(False)
                    elif actual == record['patch']:
                        states.append(True)
                    else:
                        raise OSError('职业强化入口出现未知修改，未覆盖')
            except Exception as error:
                errors.append(error)
                states.append(None)
                continue
        if any((state is None for state in states)):
            raise OSError('；'.join((str(e) for e in errors)))
        if alive.get('server'):
            self._drain_summons()
        for record, state in reversed(list(zip(self.records, states))):
            if state:
                try:
                    self.memories[record['side']].patch_code(record['address'], record['patch'], record['spec'].original, record['retire'])
                except Exception as error:
                    self._remember_failure(error)
                    errors.append(error)
                    continue
        if self._thread_cleanup_error:
            if not all((status is False for status in alive.values())):
                errors.append(OSError('游戏线程恢复未确认，请退出游戏后重连'))
        if errors:
            raise OSError('；'.join((str(e) for e in errors)))
        self.page_versions, self.pages = {}, {}
        self.records = []

    def close(self):
        if self.closed:
            return
        self._uninstall()
        errors = []
        for memory in self.memories.values():
            try:
                memory.close()
            except Exception as error:
                errors.append(error)
                continue
        if errors:
            raise OSError('关闭职业强化句柄失败：' + '；'.join((str(error) for error in errors)))
        self.closed = True


