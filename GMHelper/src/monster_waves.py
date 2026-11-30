'''Bounded waves driven by actual native monster identities and death readback.'''

from __future__ import annotations
import copy
import time

def validate_wave_config(config):
    if not isinstance(config, dict) or set(config) - {'waves', 'repetitions'}:
        raise ValueError('波次配置格式无效')
    waves = config.get('waves')
    repetitions = config.get('repetitions', 1)
    if isinstance(waves, list):
        if not 1 <= len(waves) <= 100:
            raise ValueError('请安排 1–100 组波次')
    if type(repetitions) is int:
        if not 1 <= repetitions <= 100:
            raise ValueError('循环次数须为 1–100')
    normalized = []
    for row in waves:
        if isinstance(row, dict):
            if set(row) - {'kind', 'quantity', 'monster_id', 'affixes_only', 'delay_seconds'}:
                raise ValueError('怪物波次参数无效')
        for key, minimum, maximum in (('monster_id', 1, 65535), ('quantity', 1, 30), ('kind', 0, 2), ('delay_seconds', 0, 600)):
            value = row.get(key, 0 if key in ('kind', 'delay_seconds') else None if key == 'monster_id' else 1)
            if type(value) is int:
                if minimum <= value:
                    if value <= maximum:
                        continue
                else:
                    repetitions
            raise ValueError(f'{key} 须为 {minimum}–{maximum} 的整数')
        if type(row.get('affixes_only', False)) is not bool:
            raise ValueError('词条怪筛选开关无效')
        if row.get('affixes_only') and row.get('kind', 0) == 0:
            raise ValueError('只生成词条怪须选择精英或首领')
        normalized.append({'monster_id': row['monster_id'], 'quantity': row.get('quantity', 1), 'kind': row.get('kind', 0), 'delay_seconds': row.get('delay_seconds', 0), 'affixes_only': row.get('affixes_only', False)})
        continue
    return {'waves': normalized, 'repetitions': repetitions}

class MonsterWaves:
    def __init__(self, io, clock=time.monotonic):
        self.io, self.clock = io, clock
        self.paused, self.running = False, False
        self.status, self.config = '尚未开始波次。', {'waves': [], 'repetitions': 1}
        self.cycle, self.wave_index = 0, 0
        self.completed_groups, self.spawned = 0, 0
        self._identity = self._scene = self._map = None
        self._next_at, self._tracked = 0, {}

    def snapshot(self):
        return {'running': self.running, 'paused': self.paused, 'status': self.status, 'config': copy.deepcopy(self.config), 'wave_index': self.wave_index, 'cycle': self.cycle, 'spawned': self.spawned, 'completed_groups': self.completed_groups, 'remaining': len(self._tracked), 'tracked_ids': sorted(self._tracked)}

    def _read(self):
        state = self.io.read_monster_wave_state()
        identity = state.get('actor_identity') if isinstance(state, dict) else None
        if isinstance(state, dict) and state.get('verified') is True and isinstance(identity, (tuple, list)) and len(identity) == 3:
            if any((type(v) is not int or v <= 0 for v in identity)) or type(state.get('scene_ptr')) is not int or type(state.get('map_id')) is not int or type(state.get('player_alive')) is not bool or not isinstance(state.get('monsters'), list):
                raise OSError('波次所需当前角色与怪物快照未确认')
        return state, tuple(identity)

    def start(self, config):
        prepared = validate_wave_config(config)
        state, identity = self._read()
        if not state['player_alive']:
            raise ValueError('角色已死亡，不能开始波次')
        self._identity, self.config = identity, prepared
        self._map, self._scene = state['map_id'], state['scene_ptr']
        self.paused, self.running = False, True
        self.cycle, self.wave_index = 0, 0
        self.completed_groups, self.spawned = 0, 0
        self._tracked = {}
        self.status, self._next_at = '波次已开始，等待首次生成。', self.clock()
        return self.snapshot()

    def stop(self, message='波次已停止；已生成的怪物保留在游戏中。'):
        self.status, self.paused, self.running = message, False, False
        return self.snapshot()

    def pause(self):
        if self.running:
            self.status, self.paused = '波次已暂停；当前怪物仍按原版行动。', True
        return self.snapshot()

    def resume(self):
        if self.running:
            self.status, self.paused = '波次继续，下一次更新核验当前地图。', False
        return self.snapshot()

    def tick(self):
        if not self.running or self.paused:
            return self.snapshot()
        try:
            state, identity = self._read()
        except (OSError, RuntimeError) as exc:
            return self.stop('波次快照未确认，已停止：' + str(exc))
        if identity != self._identity or state['scene_ptr'] != self._scene or state['map_id'] != self._map:
            return self.stop('角色或地图已切换，波次已停止；请在新地点重新开始。')
        if not state['player_alive']:
            return self.stop('角色已死亡，波次已停止。')
        now = self.clock()
        live = {row['id']: row for row in state['monsters'] if type(row.get('id')) is int}
        if self._tracked:
            for handler, expected in list(self._tracked.items()):
                current = live.get(handler)
                if current is None:
                    del self._tracked[handler]
                else:
                    if current.get('ptr') != expected['ptr'] or current.get('template_id') != expected['template_id']:
                        return self.stop('本波怪物的内部 ID 被重新使用，已停止以避免误确认完成。')
                    if current.get('binding_verified') is not True or current.get('hp_verified') is not True:
                        return self.stop('本波怪物存活状态未确认，波次已停止。')
                    if current.get('hp') != 0:
                        continue
                    if current.get('state') == 5:
                        del self._tracked[handler]
            if self._tracked:
                self.status = f'第 {self.cycle + 1}/{self.config['repetitions']} 轮，第 {self.wave_index + 1}/{len(self.config['waves'])} 组，等待 {len(self._tracked)} 只本波怪物结算。'
                return self.snapshot()
            self.completed_groups += 1
            delay = self.config['waves'][self.wave_index]['delay_seconds']
            self.wave_index += 1
            if self.wave_index >= len(self.config['waves']):
                self.wave_index = 0
                self.cycle += 1
            if self.cycle >= self.config['repetitions']:
                return self.stop(f'全部波次已完成，共确认生成 {self.spawned} 只怪物。')
            self._next_at = now + delay
        if now < self._next_at:
            self.status = f'本波已结算，下一组将在约 {int(self._next_at - now) + 1} 秒后生成。'
            return self.snapshot()
        row = self.config['waves'][self.wave_index]
        params = {key: row[key] for key in ('monster_id', 'quantity', 'kind', 'affixes_only')}
        try:
            result = self.io.spawn_monster_wave(params)
        except (OSError, ValueError, RuntimeError) as exc:
            return self.stop('生成结果未确认，波次已停止，不能自动重复生成：' + str(exc))
        observed = result.get('spawned_monsters') if isinstance(result, dict) else None
        if not isinstance(result, dict) or result.get('confirmed') is not True or not isinstance(observed, list) or len(observed) != row['quantity']:
            return self.stop('本波生成未完整读回，波次已停止；请查看游戏，不会自动重复生成。')
        ids = set()
        for actual in observed:
            handler = actual.get('id')
            if type(handler) is int and not handler <= 0 and handler not in ids and handler not in live and actual.get('binding_verified') is True and actual.get('template_verified') is True and actual.get('template_id') == row['monster_id'] and actual.get('map_id') == self._map and actual.get('scene_ptr') == self._scene and not actual.get('owned_pet') and actual.get('hostile') is True:
                if row['kind']:
                    if actual.get('rank_verified') is not True or actual.get('rank') != row['kind']:
                        return self.stop('本波对象身份、品级或新增 ID 未确认，已停止，不能重复生成。')
            ids.add(handler)
            continue
        self._tracked = {actual['id']: copy.deepcopy(actual) for actual in observed}
        self.spawned += len(observed)
        self.status = f'本波已按真实 ID 确认生成 {len(observed)} 只怪物，等待击杀结算。'
        return self.snapshot()


