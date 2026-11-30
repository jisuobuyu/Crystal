'''Serial, bounded combat/loot controller driven by the GUI worker.'''

from __future__ import annotations
import json
import time
from copy import deepcopy
from contextlib import contextmanager
from pathlib import Path
from loot_rules import (DEFAULT_CONFIG, validate_config, loot_decision)
from patrol import PatrolPlanner
from automation_features import (Earnings, stop_reason, loot_rank, monster_decision, monster_rank, store_plan)

def distance(a, b):
    return max(abs(a[0] - b[0]), abs(a[1] - b[1]))

class Automation:
    def __init__(self, root, io):
        self.io = io
        self.file = Path(root) / 'assist' / 'automation_settings.json'
        self.config = validate_config(DEFAULT_CONFIG)
        self.status = '未启动；先预览筛选结果，再开始挂机。'
        if self.file.exists():
            try:
                self.config = validate_config(json.loads(self.file.read_text(encoding='utf-8')))
            except (ValueError, OSError):
                self.status = '保存的设置无法读取；请检查并重新保存。'
        self.running = False
        self.mode = 'loot'
        self.picked = self.killed = self.skipped = 0
        self.bag_free = None
        self.preview = []
        self.anchor = self.map_id = None
        self.identity = None
        self.target = self.pending = None
        self.blocked_until = {}
        self._last_actions = 0.0
        self._last_position = self._motion_at = None
        self._owns_actions = False
        self._combat_hp = None
        self._combat_at = 0.0
        self._combat_method = None
        self._next_skill_at = 0.0
        self._skill_suppressed_until = 0.0
        self._skill_suppressed_reason = ''
        self._seen_rejected = set()
        self.patrol = PatrolPlanner()
        self.paused = False
        self.user_paused = False
        self.pause_reason = ''
        self.earnings = Earnings()
        self.events = []
        self._pending_item = None
        self._pending_counts = None
        self._rotation_index = 0
        self._skill_ready = {}
        self._support_ready = {}
        self._maintenance_retry_at = 0.0
        self._supply_spent = 0
        self._supply_cost_unknown = False
        self._route_index = 0
        self._route_at = 0.0
        self._route_ready = False
        self._expected_transition = None
        self._death_since = None
        self.service_paused = False
        self._fireworks_state = None

    def snapshot(self):
        method = getattr(self.io, 'automation_feature_support', None)
        try:
            support = method() if callable(method) else {}
            if not isinstance(support, dict):
                support = {}
        except (OSError, ValueError, RuntimeError):
            support = {}
        try:
            support = {key: value is True for key, value in support.items() if isinstance(key, str)}
        except (OSError, ValueError, RuntimeError):
            support = {}
        return {'running': self.running, 'paused': self.paused, 'roaming': self._roaming(), 'mode': self.mode, 'status': self.status, 'picked': self.picked, 'killed': self.killed, 'skipped': self.skipped, 'bag_free': self.bag_free, 'preview': list(self.preview), 'combat_method': self._combat_method, 'combat_skill_id': self.config.get('combat_skill_id', 0), 'skill_fallback': self.config.get('skill_fallback', True), 'user_paused': self.user_paused, 'pause_reason': self.pause_reason, 'service_paused': self.service_paused, 'earnings': self.earnings.snapshot(), 'events': list(self.events), 'route_index': self._route_index, 'supply_spent': self._supply_spent, 'supply_cost_unknown': self._supply_cost_unknown, 'config': deepcopy(self.config), 'feature_support': support, 'fireworks_state': deepcopy(self._fireworks_state)}

    def _roaming(self):
        return self.mode == 'combat_loot' and self.config['attack_enabled'] and self.config['roam_enabled']

    def configure(self, config, *, keep_running=False):
        validated = validate_config(config)
        if keep_running:
            return self.hot_configure(validated)
        if self.running:
            self.stop('规则已修改，挂机已停止；请重新预览后启动。')
        temp = self.file.with_suffix('.json.tmp')
        temp.write_text(json.dumps(validated, ensure_ascii=False, indent=2), encoding='utf-8')
        temp.replace(self.file)
        self.config = validated
        self.preview = []
        self.status = '规则已保存；请预览附近掉落。'

    def hot_configure(self, config):
        '''Commit new rules while retaining the run, actor, anchor and totals.'''

        validated = validate_config(config)
        temp = self.file.with_suffix('.json.tmp')
        try:
            temp.write_text(json.dumps(validated, ensure_ascii=False, indent=2), encoding='utf-8')
            if self.running:
                self._release()
            temp.replace(self.file)
        except OSError:
            pass
        finally:
            temp.unlink(missing_ok=True)
        changed_route = validated.get('route') != self.config.get('route')
        self.config = validated
        self.preview = []
        self._rotation_index = 0
        self._next_skill_at = self._skill_suppressed_until = 0.0
        self._skill_suppressed_reason = ''
        if changed_route:
            self._route_index = 0
            self._route_ready, self._route_at = False, time.monotonic()
        if self.running:
            if not self.paused:
                self.status = '拾取与战斗规则已应用，保留地点和统计继续挂机。'
                return
            return
        self.status = '规则已保存；挂机尚未启动。'

    def pause_user(self):
        if not self.running:
            raise ValueError('挂机尚未开始，不能暂停')
        self.user_paused = True
        self._pause('已由用户暂停，等待点击继续。', reason='user')

    def resume_user(self):
        if not self.running:
            raise ValueError('挂机已停止，请重新开始')
        world = self.io.read_world()
        if self._read_identity(world) != self.identity or world['map_id'] != self.map_id:
            self.stop('角色或地图已变化，请重新开始挂机。')
            raise ValueError(self.status)
        self.user_paused = False
        self.service_paused = False
        self.pause_reason, self.paused = '', False
        self._motion_at = self._combat_at = time.monotonic()
        self._maintenance_retry_at = 0.0
        self.status = '已恢复挂机；将先检查血量、背包和目标。'

    def _notify(self, kind, message):
        if self.events and self.events[-1]['kind'] == kind and self.events[-1]['message'] == message:
            return
        event = {'kind': kind, 'message': message, 'at': time.time()}
        self.events.append(event)
        self.events = self.events[-32:]
        callback = getattr(self.io, 'automation_notify', None)
        if self.config.get('alerts_enabled'):
            try:
                if callable(callback):
                    callback(dict(event))
                    return
                import winsound
                winsound.MessageBeep(winsound.MB_ICONEXCLAMATION)
                return
            except (ImportError, OSError, RuntimeError):
                pass

    def configure_combat(self, config):
        '''Apply only skill/fallback settings without restarting the run.'''

        allowed = {'combat_skill_id', 'skill_fallback'}
        if not isinstance(config, dict) or set(config) - allowed:
            raise ValueError('战斗设置只允许战斗技能和普攻回退选项')
        validated = validate_config({**self.config, **config})
        selected_changed = validated['combat_skill_id'] != self.config['combat_skill_id']
        fallback_attack = validated['skill_fallback'] is False and self.config.get('combat_skill_id', 0) and self._combat_method == 'attack'
        temp = self.file.with_suffix('.json.tmp')
        try:
            temp.write_text(json.dumps(validated, ensure_ascii=False, indent=2), encoding='utf-8')
            if selected_changed or fallback_attack:
                self._release()
            temp.replace(self.file)
        except OSError:
            pass
        finally:
            temp.unlink(missing_ok=True)
        self.config = validated
        if selected_changed or validated['skill_fallback'] is False:
            self._next_skill_at = self._skill_suppressed_until = 0.0
            self._skill_suppressed_reason = ''
        if self.running:
            if not self.paused:
                self.status = '战斗设置已应用，将继续当前挂机。'
                return
            return
        self.status = '战斗设置已保存；挂机尚未启动。'

    def _preview(self, world):
        self.bag_free = world['bag_free']
        result = []
        for item in world['items']:
            if item['distance'] > self.config['loot_radius']:
                continue
            picked, reason = loot_decision(item, self.config, world['job'], player_sex=world.get('sex'), inventory_counts=world.get('bag_counts'), learned_skills=None if world.get('learned_skills_verified') is False else world.get('learned_skills'), player_attributes=world.get('player_attributes'))
            if self.running and not self._roaming() and distance(self.anchor, (item['x'], item['y'])) > self.config['loot_radius']:
                picked, reason = False, '超出起点挂机范围'
            result.append({**item, 'pick': picked, 'reason': reason})
        result.sort(key=(lambda row: (not row['pick'], loot_rank(row, self.config))))
        self.preview = result[:200]
        return result

    def inspect(self):
        world = self.io.read_world()
        self._remember_fireworks(world)
        rows = self._preview(world)
        accepted = sum((row['pick'] for row in rows))
        self.status = f'附近 {len(rows)} 件掉落，符合规则 {accepted} 件；尚未开始。'
        return rows

    def start(self, mode='loot'):
        if mode not in ('loot', 'combat_loot'):
            raise ValueError('挂机模式无效')
        if mode == 'combat_loot' and not self.config['attack_enabled']:
            raise ValueError('自动打怪未开启')
        world = self.io.read_world()
        if world['hp'] == 0:
            raise ValueError('角色已死亡，请先复活')
        if world['bag_free'] == 0:
            raise ValueError('背包已满，请先整理背包')
        identity = self._read_identity(world)
        self.stop('准备开始。')
        self.io.stop_actions()
        self.running, self.mode = True, mode
        self.anchor, self.map_id = (world['x'], world['y']), world['map_id']
        self.identity = identity
        self._remember_fireworks(world)
        self.patrol.reset(self.map_id)
        self.paused = False
        self.pause_reason, self.user_paused = '', False
        self.picked = self.killed = self.skipped = 0
        self._seen_rejected.clear()
        self.blocked_until.clear()
        self._last_position = self.anchor
        self._motion_at = time.monotonic()
        self._last_actions = 0
        self._next_skill_at = self._skill_suppressed_until = 0.0
        self._skill_suppressed_reason = ''
        self._rotation_index = 0
        self._skill_ready.clear()
        self._support_ready.clear()
        self._pending_item = self._pending_counts = None
        self._supply_spent, self._maintenance_retry_at = 0, 0.0
        self._supply_cost_unknown = False
        self._route_index = 0
        self._route_ready, self._route_at = False, time.monotonic()
        self._death_since, self._expected_transition = None, None
        self.service_paused = False
        self.events = []
        self.earnings.reset(world, time.monotonic())
        self.status = '挂机已开始，无怪时会继续巡逻找怪。' if self._roaming() else '挂机已开始，在起点附近寻找符合规则的掉落和怪物。'
        self._preview(world)

    def _release(self):
        if self._owns_actions:
            self.io.stop_actions()
            self._owns_actions = False
        self.target = None
        self._combat_hp = None
        self._combat_method = None

    def stop(self, message='挂机已停止。'):
        self.running = False
        self.paused = False
        self.pause_reason, self.user_paused = '', False
        self.service_paused = False
        try:
            self._release()
        finally:
            self.pending = None
            self._pending_item = self._pending_counts = None
            self.status = message

    def _pause(self, message, reason='condition'):
        self._release()
        self.pending = None
        self._pending_item = self._pending_counts = None
        self.paused = True
        self.pause_reason = reason
        self.status = message
        self._notify(reason, message)

    def _read_identity(self, world):
        read = getattr(self.io, 'automation_identity', None)
        if read:
            return read()
        return world['handler']

    @contextmanager
    def preserve_gm_action(self, inventory_change=False):
        '''Hold native actions briefly without restarting the current run.

        The GUI worker serializes this block with tick(). Keep logical targets,
        pending pickup and patrol statistics; the next tick reissues any held
        native action only after its normal safety checks.
        '''

        if not self.running:
            yield None
            return
        before = self.io.read_world()
        identity = self._read_identity(before)
        if self.identity is None or not identity != self.identity:
            if before['map_id'] != self.map_id:
                self.stop('角色或地图已变化，挂机已停止；请重新确认位置。')
                yield None
                return
        started = time.monotonic()
        self.earnings.observe(before, started)
        if self._owns_actions:
            try:
                self.io.stop_actions()
            except (OSError, RuntimeError):
                self.stop('暂停游戏动作未确认，挂机已停止；请检查游戏后重新启动。')
                raise
            self._owns_actions = False
        unconfirmed_pickup = False
        if inventory_change and self.pending:
            tag, _, signature = self.pending
            present = any((item['tag'] == tag for item in before['items']))
            if not present:
                if before['bag_signature'] != signature:
                    self.picked += 1
                    self.earnings.pickup(self._pending_item, self._pending_counts, before.get('bag_counts'))
                else:
                    unconfirmed_pickup = True
            self.pending = None
            self._pending_item = self._pending_counts = None
        try:
            yield None
        except (OSError, RuntimeError):
            if attempt < 2:
                time.sleep(0.05)
        world = None
        for attempt in range(3):
            try:
                candidate = self.io.read_world()
                current_identity = self._read_identity(candidate)
                world = candidate
            except (OSError, RuntimeError):
                if attempt < 2:
                    time.sleep(0.05)
                continue
            break
        if world is None:
            self.stop('GM 操作后无法确认角色场景，挂机已停止；请重新连接。')
            return
        if current_identity != identity or world['handler'] != before['handler']:
            self.stop('角色已变化，挂机已停止；请重新连接。')
            return
        if world['map_id'] != before['map_id'] or world['map_id'] != self.map_id or world.get('scene_ptr') != before.get('scene_ptr'):
            self.stop('地图或场景已切换，挂机已停止；请在新地图重新启动。')
            return
        if world['hp'] == 0:
            self.stop('角色已死亡，挂机已停止。')
            return
        self.earnings.observe(world, time.monotonic(), excluded=True)
        elapsed = time.monotonic() - started
        self._motion_at += elapsed
        self._combat_at += elapsed
        self._last_actions += elapsed
        self._next_skill_at += elapsed
        if self._skill_suppressed_until:
            self._skill_suppressed_until += elapsed
        if self.pending:
            tag, sent_at, signature = self.pending
            self.pending = tag, sent_at + elapsed, signature
        if self.user_paused:
            self.pause_reason, self.paused = 'user', True
            self.status = '已由用户暂停，等待点击继续。'
            return
        if self.service_paused:
            self.pause_reason, self.paused = 'service', True
            return
        if world['max_hp'] and world['hp'] * 100 <= world['max_hp'] * self.config['low_hp_percent']:
            self._pause('血量低于暂停门槛，等待恢复血量。')
            return
        if world['bag_free'] == 0:
            self._pause('背包已满，暂停等待整理；不会自动丢弃或出售。')
            return
        self.pause_reason, self.paused = '', False
        self.status = '未确认的上一笔拾取不计数；将继续原来的挂机。' if unconfirmed_pickup else 'GM 操作结束，将继续原来的挂机。'

    def _navigate(self, x, y, target, now):
        key = target['kind'], target['id'], x, y
        if self.target != key or not self._owns_actions:
            changed_target = self.target is None or self.target[:2] != key[:2] or key[0] == 'patrol' and self.target != key
            self._owns_actions = True
            self.io.navigate(x, y)
            self.target = key
            if changed_target:
                self._motion_at = now
        self.status = target['text']

    def _skill(self, world, now):
        rotation = self.config.get('combat_rotation', [])
        selected = self.config.get('combat_skill_id', 0)
        if rotation:
            choices = rotation[self._rotation_index:] + rotation[:self._rotation_index]
            state = world.get('combat_state') or {}
            rows = {row.get('id'): row for row in state.get('skills', ())}
            usable = [sid for sid in choices if rows.get(sid, {}).get('supported') is True if rows[sid].get('level', 0) > 0 if rows[sid].get('job') == world['job']]
            if not usable:
                return (None, '循环中没有当前职业已学习且核准的主动技能')
            ready = [sid for sid in usable if self._skill_ready.get(sid, 0.0) <= now]
            if not ready:
                return (None, '等待循环技能可用')
            mp = state.get('mp')
            selected = next((sid for sid in ready if rows[sid].get('cost_mp') is None or type(mp) is int and mp >= rows[sid]['cost_mp']), ready[0])
        if not selected:
            return (None, '')
        state = world.get('combat_state') or {}
        row = next((row for row in state.get('skills', ()) if row.get('id') == selected), None)
        if not row or not row.get('supported') or row.get('level', 0) <= 0 or row.get('job') != world['job']:
            return None, (row or {}).get('reason', '所选技能未学习或尚不支持挂机')
        if not callable(getattr(self.io, 'cast_skill', None)):
            return (None, '当前连接没有原生技能施放接口')
        cost = row.get('cost_mp')
        if cost is None and not row.get('native_cost_checked'):
            return (None, '当前技能耗蓝尚未核准')
        mp = state.get('mp')
        if mp is None:
            return (None, '当前蓝量无法读取')
        if cost is not None and mp < cost:
            return (None, '蓝量不足')
        if now < self._skill_suppressed_until and self.config.get('skill_fallback', True):
            return None, self._skill_suppressed_reason or '技能暂不可用，暂时使用普攻'
        return row, ''

    @staticmethod
    def _line_clear(world, start, end):
        grid = world.get('map_blocked')
        if grid is None:
            return False
        minx, maxx = sorted((start[0], end[0]))
        miny, maxy = sorted((start[1], end[1]))
        blocked = grid.read_rect(minx, miny, maxx, maxy) if hasattr(grid, 'read_rect') else grid
        steps = max(abs(end[0] - start[0]), abs(end[1] - start[1]))
        for step in range(1, steps):
            point = round(start[0] + (end[0] - start[0]) * step / steps), round(start[1] + (end[1] - start[1]) * step / steps)
            if point in blocked:
                return False
        return True

    def _skill_goal(self, mob, world, reach):
        position, target = (world['x'], world['y']), (mob['x'], mob['y'])
        grid = world.get('map_blocked')
        if grid is None:
            return self.io.approach(mob, world)
        minx, maxx = max(0, target[0] - reach), min(world.get('width', 8192) - 1, target[0] + reach)
        miny, maxy = max(0, target[1] - reach), min(world.get('height', 8192) - 1, target[1] + reach)
        blocked = grid.read_rect(minx, miny, maxx, maxy) if hasattr(grid, 'read_rect') else grid
        occupied = {(o['x'], o['y']) for o in world.get('objects', ()) if o.get('id') != world.get('handler') if o.get('status') not in (12, 13, 14)}
        local_world = {**world, 'map_blocked': blocked}
        candidates = [(x, y) for x in range(minx, maxx + 1) for y in range(miny, maxy + 1) if (x, y) != target if (x, y) != position if (x, y) not in blocked if (x, y) not in occupied if self._line_clear(local_world, (x, y), target)]
        if candidates:
            return min(candidates, key=(lambda p: (distance(position, p), distance(p, target))))

    def _fight(self, mob, world, now):
        '''Reissue bounded spells; preserve the damage watchdog across recasts.'''

        selected = self.config.get('combat_skill_id', 0) or self.config.get('combat_rotation')
        skill, reason = self._skill(world, now)
        if reason == '等待循环技能可用':
            self.status = reason + '。'
            return
        position = world['x'], world['y']
        reach = min(6, max(1, int(skill.get('range') or 1))) if skill else 1
        in_range = distance(position, (mob['x'], mob['y'])) <= reach
        if skill and in_range and not self._line_clear(world, position, (mob['x'], mob['y'])):
            in_range = False
        if selected and not skill and not self.config.get('skill_fallback', True):
            self._release()
            self.status = f'{reason}，等待技能可用或修改技能设置。'
            return
        if not in_range:
            goal = self._skill_goal(mob, world, reach) if skill else self.io.approach(mob, world)
            if goal:
                self._navigate(*goal, {'kind': 'approach', 'id': mob['id'], 'text': f'前往施放 {skill['name']}：{mob['name']}。' if skill else f'前往攻击 {mob['name']}。'}, now)
            else:
                self.blocked_until['combat', mob['id']] = now + 15
            self._last_actions = now
            return
        same = self.target and self.target[0] == 'combat' and self.target[1] == mob['id']
        old_at = self._combat_at if same else now
        if skill:
            if now < self._next_skill_at:
                self.status = f'等待 {skill['name']} 施法间隔，目标 {mob['name']}。'
                return
            if world.get('moving') or world.get('locked'):
                self.status = '等待人物站稳或施法动作结束。'
                return
            continuing = same and self._owns_actions and self._combat_method == 'skill'
            if not continuing:
                self._release()
            self._owns_actions = True
            result = self.io.cast_skill(skill['id'], mob['id'])
            status = result.get('status', 'invalid') if isinstance(result, dict) else 'cast' if result else 'blocked'
            self._last_actions = now
            cooldown = skill.get('cooldown_ms')
            action_interval = skill.get('action_interval_ms')
            override = skill.get('cooldown_overridden') is True and type(cooldown) is int and 150 <= cooldown <= 2000
            if type(action_interval) is int:
                if 150 <= action_interval <= 2000:
                    delay = action_interval
                else:
                    delay = cooldown if override else max(1500, int(cooldown or 1500))
            self._next_skill_at = now + (delay / 1000 if status == 'cast' else min(0.6, delay / 1000))
            if status == 'cast':
                rotation = self.config.get('combat_rotation', [])
                if rotation:
                    self._skill_ready[skill['id']] = now + max(0, int(cooldown or 0)) / 1000
                    self._rotation_index = (rotation.index(skill['id']) + 1) % len(rotation)
                self.target = 'combat', mob['id'], mob['x'], mob['y']
                self._combat_at, self._combat_hp, self._combat_method = old_at, mob['hp'], 'skill'
                self._motion_at = now
                self.status = f'正在施放 {skill['name']}：{mob['name']}。'
                return
            reason = {'insufficient_mp': '蓝量不足', 'cooldown': '技能仍在冷却', 'invalid': '技能或目标已变化', 'blocked': '当前无法施法'}.get(status, '施法未确认')
            if continuing and status in ('cooldown', 'blocked'):
                self.status = f'{reason}，等待下一次施法动作。'
                return
            self._release()
            if not self.config.get('skill_fallback', True):
                self.status = f'{reason}，稍后重试。'
                return
            self._skill_suppressed_until = max(self._skill_suppressed_until, now + 2)
            self._skill_suppressed_reason = f'{reason}，暂时使用普攻'
            if distance(position, (mob['x'], mob['y'])) > 1:
                goal = self.io.approach(mob, world)
                if goal:
                    self._navigate(*goal, {'kind': 'approach', 'id': mob['id'], 'text': f'{reason}，前往普攻 {mob['name']}。'}, now)
                return
        if same and self._owns_actions and self._combat_method == 'attack':
            self.status = f'{reason + '，' if reason else ''}正在普攻 {mob['name']}。'
            return
        self._release()
        self._owns_actions = True
        if not self.io.attack(mob['id']):
            self._release()
            self.blocked_until['combat', mob['id']] = now + 2
            self.status = '目标已变化，正在重新寻找怪物。'
            return
        self.target = 'combat', mob['id'], mob['x'], mob['y']
        self._combat_at, self._combat_hp, self._combat_method = old_at, mob['hp'], 'attack'
        self._last_actions, self._motion_at = now, now
        self.status = f'{reason + '，' if reason else ''}正在普攻 {mob['name']}。'

    def _service_action(self, name, message, *args, _allow_unsent=False, _observe_result=None, **kwargs):
        '''One confirmed operation. Ambiguous outcomes require manual resume.'''

        method = getattr(self.io, name, None)
        if not callable(method):
            self.service_paused = True
            self._pause(message + '：当前连接未提供已核准入口。', reason='service')
            return
        self._release()
        try:
            result = method(*args, **kwargs)
        except (OSError, ValueError, RuntimeError) as exc:
            if _observe_result is not None:
                _observe_result(None)
            self.service_paused = True
            self._pause(message + '未确认，已暂停以避免重复操作：' + str(exc), reason='service')
        if _observe_result is not None:
            _observe_result(result)
        if _allow_unsent and isinstance(result, dict) and result.get('request_sent') is False and result.get('status') in ('insufficient_mp', 'cooldown', 'blocked'):
            self.status = {'insufficient_mp': '增益或召唤蓝量不足，继续其他动作。', 'cooldown': '原版增益或召唤技能仍在冷却。', 'blocked': '人物尚未能施放增益或召唤。'}[result['status']]
            return result
        if not isinstance(result, dict) or result.get('confirmed') is not True:
            self.service_paused = True
            warning = result.get('warning', '') if isinstance(result, dict) else ''
            self._pause(message + '未完整读回，已暂停；请确认游戏结果后点击继续。' + warning, reason='service')
            return
        self.status = message + '已确认，下一次更新继续。'
        return result

    def _maintenance(self, world, now):
        self._remember_fireworks(world)
        if world['bag_free'] == 0 and self.config.get('auto_store'):
            plan = store_plan(world.get('inventory'), self.config)
            if not plan:
                self.service_paused = True
                self._pause('背包已满，没有符合入仓规则且保护状态已确认的物品；请手工整理。', reason='service')
                return True
            self._service_action('automation_store_items', '自动入仓', plan)
            return True
        counts = world.get('bag_counts')
        supplies = self.config.get('auto_supply', [])
        if supplies:
            if self._supply_cost_unknown:
                self.service_paused = True
                self._pause('上一笔补给的实际费用未知，不能继续计算本次预算；确认钱包后请重新开始挂机。', reason='service')
                return True
            if not isinstance(counts, dict):
                self.service_paused = True
                self._pause('补给库存未确认。', reason='service')
                return True
            plan = []
            for row in supplies:
                current = counts.get(row['item_id'], 0)
                if type(current) is not int or current < 0:
                    self.service_paused = True
                    self._pause('补给品当前数量未确认。', reason='service')
                    return True
                if current < row['minimum']:
                    plan.append({**row, 'quantity': row['target'] - current, 'expected_count': current})
            if plan:
                budget = self.config.get('supply_budget', 0)
                if budget and self._supply_spent >= budget:
                    self.service_paused = True
                    self._pause('自动补给已达到本次费用上限。', reason='service')
                    return True
                def record_cost(receipt):
                    cost = receipt.get('cost') if isinstance(receipt, dict) else None
                    if type(cost) is int and cost >= 0:
                        self._supply_spent += cost
                        return
                    if isinstance(receipt, dict) and receipt.get('request_sent') is False:
                        return
                    observed = receipt.get('observed_cost') if isinstance(receipt, dict) else None
                    if type(observed) is int and observed >= 0:
                        self._supply_spent += observed
                    self._supply_cost_unknown = True

                self._service_action('automation_supply', '自动补给', plan, max_cost=max(0, budget - self._supply_spent) if budget else None, _observe_result=record_cost)
                if self._supply_cost_unknown:
                    self.service_paused = True
                    self._pause('补给实际费用未完整读回，不能继续本次预算；请确认钱包后重新开始挂机。', reason='service')
                    return True
                if budget and self._supply_spent > budget:
                    self.service_paused = True
                    self._pause(f'补给已观察费用 {self._supply_spent} 超过本次上限，已暂停。', reason='service')
                return True
        if self.config.get('fireworks_ids'):
            state = world.get('fireworks_state')
            if not isinstance(state, dict) or state.get('verified') is not True:
                self.service_paused = True
                self._pause('礼花期限尚未核准，自动续用已暂停。', reason='service')
                return True
            groups = state.get('groups')
            if not isinstance(groups, list):
                self.service_paused = True
                self._pause('礼花效果分组未确认。', reason='service')
                return True
            for item_id in self.config['fireworks_ids']:
                row = next((r for r in groups if item_id in r.get('item_ids', [])), None)
                if not row or row.get('verified') is not True or type(row.get('remaining_seconds')) is not int:
                    self.service_paused = True
                    self._pause('所选礼花效果期限未确认。', reason='service')
                    return True
                if row['remaining_seconds'] <= 0:
                    if row.get('active_record') is True:
                        self.status = '礼花计时已到，等待原版清理同组效果后续用。'
                        continue
                    current = counts.get(item_id, 0) if isinstance(counts, dict) else None
                    if type(current) is not int or current <= 0:
                        self._notify('fireworks_empty', '礼花已到期，但所选礼花库存不足。')
                        continue
                    self._service_action('automation_use_item', '自动续用礼花', item_id, quantity=1)
                    return True
                if not row['remaining_seconds'] <= self.config.get('fireworks_renew_seconds', 0):
                    continue
                self._notify('fireworks_expiring', f'礼花效果剩余 {row['remaining_seconds']} 秒，将到期后续用。')
                continue
        return False

    def _remember_fireworks(self, world):
        state = world.get('fireworks_state')
        if isinstance(state, dict):
            self._fireworks_state = deepcopy(state)
            return
        self._fireworks_state = None

    def _support(self, world, now, *, healing_only=False):
        selected = self.config.get('support_skills', [])
        skills = (world.get('combat_state') or {}).get('skills', [])
        support = world.get('support_state') or {}
        for sid in selected:
            if healing_only and sid not in (56, 69):
                continue
            row = next((r for r in skills if r.get('id') == sid), None)
            state = support.get(sid, support.get(str(sid)))
            if not row or row.get('support_supported') is not True or row.get('level', 0) <= 0:
                skill_label = row.get('name') if isinstance(row, dict) and row.get('name') else f'技能#{sid}'
                self._notify('support_skipped', f'已跳过当前角色未学习或不适配的增益技能：{skill_label}')
                continue
            if not isinstance(state, dict) or state.get('verified') is not True:
                self.service_paused = True
                self._pause('增益技能当前效果未确认。', reason='service')
                return True
            if state.get('needed') is not True:
                continue
            if not self._support_ready.get(sid, 0) <= now:
                continue
            result = self._service_action('automation_cast_support', '自动施放 ' + row.get('name', str(sid)), sid, target=state.get('target'), _allow_unsent=True)
            if result:
                self._support_ready[sid] = now + (2 if result.get('request_sent') is False else max(0.15, (row.get('action_interval_ms') or 1500) / 1000))
                if result.get('status') == 'insufficient_mp' and result.get('request_sent') is False:
                    continue
            return True
        if healing_only:
            return False
        target = self.config.get('summon_target', 0)
        if target:
            pets = world.get('pets')
            if not isinstance(pets, dict) or pets.get('verified') is not True or type(pets.get('count')) is not int:
                self.service_paused = True
                self._pause('当前召唤物数量未核准。', reason='service')
                return True
            if pets['count'] < target:
                sid = self.config.get('summon_skill_id', 0)
                available = [r for r in skills if r.get('support_supported') is True if r.get('target_mode') == 'summon' if r.get('level', 0) > 0]
                row = next((r for r in available if r.get('id') == sid), None) if sid else next(iter(available), None)
                if not row:
                    self._notify('summon_skipped', '当前角色未学习所选召唤技能，已自动跳过补召唤。')
                    return False
                if self._support_ready.get(row['id'], 0) <= now:
                    result = self._service_action('automation_cast_support', '自动补召唤 ' + row.get('name', ''), row['id'], target=None, _allow_unsent=True)
                    if result:
                        self._support_ready[row['id']] = now + (2 if result.get('request_sent') is False else max(0.15, (row.get('action_interval_ms') or 1500) / 1000))
                        if result.get('status') == 'insufficient_mp' and result.get('request_sent') is False:
                            return False
                    return True
        return False

    def _transition(self, world, now):
        '''Accept only scene changes requested by this controller.'''

        pending = self._expected_transition
        if not pending:
            return False
        if world['map_id'] == pending['map'] and distance((world['x'], world['y']), (pending['x'], pending['y'])) <= 2 and world['hp'] > 0:
            self.anchor, self.map_id = (world['x'], world['y']), world['map_id']
            self.patrol.reset(self.map_id)
            self._expected_transition = None
            self._combat_at, self._motion_at, self._route_at = now, now, now
            self._route_ready = True
            self.pause_reason, self.paused = '', False
            self.status = '自动路线目标位置已读回，继续挂机。'
            return True
        if now > pending['deadline']:
            self.service_paused, self._expected_transition = True, None
            self._pause('自动返回的位置未在期限内确认，请查看游戏后重新开始。', reason='service')
            return True
        self.pause_reason, self.paused = 'transition', True
        self.status = '等待自动传送或返回的位置确认。'
        return True

    def _return_to(self, destination, world, now):
        result = self._service_action('automation_return_to', '自动前往路线地点', destination['map'], destination['x'], destination['y'])
        if result:
            actual = result.get('actual_map'), result.get('actual_x'), result.get('actual_y')
            if any((type(v) is not int for v in actual)) or actual[0] != destination['map']:
                self.service_paused = True
                self._pause('自动传送实际地点未完整核准。', reason='service')
                return
            self._expected_transition = {'map': actual[0], 'x': actual[1], 'y': actual[2], 'deadline': now + 10}

    def _route(self, world, now):
        route = self.config.get('route', [])
        if not route:
            return False
        destination = route[self._route_index % len(route)]
        if not self._route_ready:
            if world['map_id'] == destination['map'] and distance((world['x'], world['y']), (destination['x'], destination['y'])) <= 2:
                self._route_at, self._route_ready = now, True
                return False
            self._return_to(destination, world, now)
            return True
        if world['map_id'] != destination['map']:
            self._return_to(destination, world, now)
            return True
        if now - self._route_at < destination['dwell_seconds']:
            return False
        self._route_index = (self._route_index + 1) % len(route)
        destination = route[self._route_index]
        self._return_to(destination, world, now)
        return True

    def _death(self, world, now):
        self._notify('death', '角色已死亡。')
        if not self.config.get('auto_revive_return'):
            self.stop('角色已死亡，挂机已停止。')
            return
        if self._death_since is None:
            self._death_since = now
            self._release()
        if now - self._death_since < self.config.get('revive_wait_seconds', 5):
            self.pause_reason, self.paused = 'death', True
            self.status = '角色已死亡，等待自动复活间隔。'
            return
        result = self._service_action('automation_revive', '自动复活')
        if result:
            destination = {'map': self.map_id, 'x': self.anchor[0], 'y': self.anchor[1]}
            self._return_to(destination, world, now)
            self._death_since = None

    def _settle_pickup(self, world, now):
        '''Finish the earlier request before a store/use/buy can alter inventory.'''

        if not self.pending:
            return False
        tag, sent_at, old_signature = self.pending
        present = any((item['tag'] == tag for item in world['items']))
        if not present:
            if world['bag_signature'] != old_signature:
                self.picked += 1
                self.earnings.pickup(self._pending_item, self._pending_counts, world.get('bag_counts'))
            elif now - sent_at < 1.2:
                self.status = '等待背包或金币更新。'
                return True
            self.target, self.pending = None, None
            self._pending_item = self._pending_counts = None
            return False
        if now - sent_at < 1.2:
            self.status = '等待游戏确认拾取。'
            return True
        self.blocked_until['loot', tag] = now + 15
        self.pending = None
        self._release()
        self._pending_item = self._pending_counts = None
        self.status = '这件物品暂时无法拾取，稍后再试。'
        return False

    def tick(self):
        if not self.running:
            return
        now = time.monotonic()
        world = self.io.read_world()
        rows = self._preview(world)
        self.blocked_until = {key: expires for key, expires in self.blocked_until.items() if expires > now}
        self._seen_rejected.intersection_update((item['tag'] for item in world['items']))
        position = world['x'], world['y']
        if self._read_identity(world) != self.identity:
            self.stop('角色已变化，挂机已停止；请重新确认角色。')
            return
        self.earnings.observe(world, now)
        reason = stop_reason(self.config, world, self.earnings.elapsed, self.picked, self.killed, self.earnings)
        if reason:
            self._notify('goal', reason)
            self.stop(reason)
            return
        if self.user_paused:
            self.pause_reason, self.paused = 'user', True
            self.status = '已由用户暂停，等待点击继续。'
            return
        if self.service_paused:
            return
        if self._transition(world, now):
            return
        if world['hp'] == 0:
            self._death(world, now)
            return
        if self._death_since is not None and self.config.get('auto_revive_return'):
            self._return_to({'map': self.map_id, 'x': self.anchor[0], 'y': self.anchor[1]}, world, now)
            self._death_since = None
            return
        if world['map_id'] != self.map_id:
            self.stop('地图已切换，挂机已停止；请在新地图重新预览启动。')
            return
        if world['max_hp'] and world['hp'] * 100 <= world['max_hp'] * self.config['low_hp_percent']:
            if self._settle_pickup(world, now):
                return
            if self._support(world, now, healing_only=True):
                return
            self._pause('血量低于暂停门槛，等待恢复血量。', reason='low_hp')
            return
        if self._settle_pickup(world, now):
            return
        reason = stop_reason(self.config, world, self.earnings.elapsed, self.picked, self.killed, self.earnings)
        if reason:
            self._notify('goal', reason)
            self.stop(reason)
            return
        if self._maintenance(world, now):
            return
        if world['bag_free'] == 0:
            self._pause('背包已满，暂停等待整理；不会自动丢弃或出售。', reason='bag_full')
            return
        if not self._roaming():
            if distance(position, self.anchor) > max(self.config['loot_radius'], self.config['attack_radius']) + 4:
                self.stop('已离开起点挂机范围，挂机已停止。')
                return
        self.pause_reason, self.paused = '', False
        if self._support(world, now):
            return
        if self._route(world, now):
            return
        if position != self._last_position:
            self._last_position, self._motion_at = position, now
        if self.target and self.target[0] == 'combat':
            identity = self.target[1]
            mob = next((m for m in world['monsters'] if m['id'] == identity), None)
            if mob and mob['hp'] == 0:
                self.killed += 1
                self._release()
            elif not mob:
                self._release()
            elif not mob.get('friendly', True) and mob['status'] not in (12, 13, 14):
                if monster_decision(mob, self.config)[0]:
                    if not self._roaming():
                        if distance(self.anchor, (mob['x'], mob['y'])) > self.config['attack_radius']:
                            self._release()
                        else:
                            if self._combat_hp is not None and mob['hp'] < self._combat_hp:
                                self._combat_at = now
                            self._combat_hp = mob['hp']
                            if self._combat_method == 'skill' and now - self._combat_at > 6 and self.config.get('skill_fallback', True):
                                self._skill_suppressed_until = now + 8
                                self._skill_suppressed_reason = '目标生命连续6秒未下降，暂时使用普攻'
                                self._fight(mob, world, now)
                                return
                            if now - self._combat_at > 12:
                                self.blocked_until['combat', identity] = now + 20
                                self._release()
                                self.status = '目标长时间未受到伤害，正在寻找其他怪物。'
                                self._notify('stuck', self.status)
        if self.target and now - self._motion_at > 5 and self.target[0] != 'combat':
            kind = 'combat' if self.target[0] == 'approach' else self.target[0]
            self.blocked_until[kind, self.target[1]] = now + 20
            if self.target[0] == 'patrol':
                self.patrol.mark_failed(self.target[2:4], now)
            self._release()
        for row in rows:
            if row['pick']:
                continue
            if row['tag'] not in self._seen_rejected:
                self.skipped += 1
                self._seen_rejected.add(row['tag'])
        adjacent = next((m for m in world['monsters'] if self.target if self.target[0] == 'combat' if m['id'] == self.target[1] if m['hp'] > 0 if distance(position, (m['x'], m['y'])) <= 1), None)
        using_skills = self.config.get('combat_skill_id', 0) or self.config.get('combat_rotation')
        if adjacent and self._owns_actions and not using_skills:
            self.status = f'正在攻击 {adjacent['name']}。'
            return
        if using_skills and self.target and self.target[0] == 'combat':
            current = next((m for m in world['monsters'] if m['id'] == self.target[1]), None)
            if current:
                self._fight(current, world, now)
                return
        if now - self._last_actions < 0.35:
            return
        allowed = [row for row in rows if row['pick'] if not self._roaming() if distance(self.anchor, (row['x'], row['y'])) <= self.config['loot_radius'] if self.blocked_until.get(('loot', row['tag']), 0) <= now]
        if self.config.get('combat_before_loot') and self.mode == 'combat_loot' and self.config['attack_enabled']:
            if any((mob['hp'] > 0 and mob['status'] not in (12, 13, 14) and not mob.get('friendly', True) and monster_decision(mob, self.config)[0] and distance(position, (mob['x'], mob['y'])) <= self.config['attack_radius'] and self.blocked_until.get(('combat', mob['id']), 0) <= now for mob in world['monsters'])):
                allowed = []
        if allowed:
            item = min(allowed, key=(lambda row: loot_rank(row, self.config)))
            if (item['x'], item['y']) == position:
                if world.get('moving') or world.get('locked'):
                    self.status = '等待人物站稳后拾取。'
                    return
                self._release()
                self.io.pickup(item['tag'])
                self.pending = item['tag'], now, world['bag_signature']
                self._pending_item = dict(item)
                self._pending_counts = dict(world.get('bag_counts') or {})
                self._last_actions = now
                self.status = f'正在拾取 {item['name']}。'
                return
            self._navigate(item['x'], item['y'], {'kind': 'loot', 'id': item['tag'], 'text': f'前往拾取 {item['name']}。'}, now)
            self._last_actions = now
            return
        if self.mode == 'combat_loot' and self.config['attack_enabled']:
            mobs = [mob for mob in world['monsters'] if mob['hp'] > 0 if mob['status'] not in (12, 13, 14) if not mob.get('friendly', True) if monster_decision(mob, self.config)[0] if not self._roaming() if distance(self.anchor, (mob['x'], mob['y'])) <= self.config['attack_radius'] if self.blocked_until.get(('combat', mob['id']), 0) <= now]
            if mobs:
                nearby = [m for m in mobs if distance(position, (m['x'], m['y'])) <= self.config['attack_radius']]
                if nearby:
                    mob = min(nearby, key=(lambda value: monster_rank(value, self.config, position)))
                else:
                    previous = next((m for m in mobs if self.target if self.target[0] == 'approach' if m['id'] == self.target[1]), None)
                    mob = previous or min(mobs, key=(lambda value: monster_rank(value, self.config, position)))
                if using_skills:
                    self._fight(mob, world, now)
                    return
                if distance(position, (mob['x'], mob['y'])) <= 1:
                    self._release()
                    self._owns_actions = True
                    if not self.io.attack(mob['id']):
                        self._release()
                        self.blocked_until['combat', mob['id']] = now + 2
                        self.status = '目标已变化，正在重新寻找怪物。'
                        return
                    self.target = 'combat', mob['id'], mob['x'], mob['y']
                    self._combat_at, self._combat_hp = now, mob['hp']
                    self._motion_at = now
                    self.status = f'正在攻击 {mob['name']}。'
                else:
                    goal = self.io.approach(mob, world)
                    if goal:
                        text = f'巡逻找怪：前往 {mob['name']}。' if self._roaming() and not nearby else f'前往攻击 {mob['name']}。'
                        self._navigate(*goal, {'kind': 'approach', 'id': mob['id'], 'text': text}, now)
                    else:
                        self.blocked_until['combat', mob['id']] = now + 15
                self._last_actions = now
                return
            if self._roaming():
                goal = self.patrol.next_goal(world, now)
                if goal:
                    self._navigate(*goal, {'kind': 'patrol', 'id': 0, 'text': f'周围暂无怪物，巡逻至 {goal[0]}, {goal[1]}。'}, now)
                    self._last_actions = now
                    return
        self._release()
        if self._roaming():
            self.status = '附近暂时没有可通行的巡逻点，等待场景更新。'
            return
        self.status = '等待范围内的怪物或符合规则的掉落。'


