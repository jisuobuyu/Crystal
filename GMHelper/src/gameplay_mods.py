'''Optional Gameplay Expansion Hub for BackMir 3.11.01 (v21).

All modules are opt-in with independent ON/OFF switches persisted in
<game_root>/assist/gameplay_mods.json. They never patch game files or
corrupt saves; they orchestrate verified native GM/wave/equipment actions.
'''

from __future__ import annotations
import copy
import json
from pathlib import Path
import random
import time
from typing import Any
from equipment_affixes import schema_for_item
DEFAULT_MODS_STATE = {'version': 1, 'modules': {'endless_rift': False, 'bounty_board': False, 'kanai_cube': False, 'ambush_events': False}, 'points': 0, 'rift': {'best_floor': 0, 'current_floor': 1, 'active': False, 'active_floor': 0, 'started_at': 0, 'cleared_count': 0, 'last_reward': ''}, 'bounties': [], 'bounty_baseline': {'killed': 0, 'picked': 0}, 'cube': {'growth_counts': {}, 'total_forges': 0}, 'ambush': {'interval_minutes': 5, 'last_triggered_at': 0, 'total_triggered': 0, 'active_boss': ''}}
RIFT_BOSS_TIERS = (1, 5, [10, 12, 15, 20]), (6, 15, [25, 30, 35, 40]), (16, 30, [45, 50, 55, 60]), (31, 60, [65, 70, 75, 80]), (61, 100, [85, 90, 95, 100])

class GameplayMods:
    '''Manages optional ARPG expansion modules driven by BackMirGM.'''

    def __init__(self, game_root: Path):
        self.root = Path(game_root).resolve()
        self.file = self.root / 'assist' / 'gameplay_mods.json'
        self.state = self._load()
        self._last_auto_killed = 0
        self._last_auto_picked = 0

    def switch_root(self, new_root: Path) -> None:
        self.root = Path(new_root).resolve()
        self.file = self.root / 'assist' / 'gameplay_mods.json'
        self.state = self._load()

    def _load(self) -> dict[str, Any]:
        base = copy.deepcopy(DEFAULT_MODS_STATE)
        if self.file.is_file():
            try:
                raw = json.loads(self.file.read_text(encoding='utf-8'))
                if isinstance(raw, dict):
                    for k in ('points', 'bounties', 'bounty_baseline'):
                        if k in raw:
                            base[k] = raw[k]
                    for sec in ('modules', 'rift', 'cube', 'ambush'):
                        if isinstance(raw.get(sec), dict):
                            base[sec].update(raw[sec])
            except Exception:
                pass
        if not base['bounties']:
            base['bounties'] = self._generate_bounties()
        return base

    def _save(self) -> None:
        try:
            self.file.parent.mkdir(parents=True, exist_ok=True)
            tmp = self.file.with_suffix('.json.tmp')
            tmp.write_text(json.dumps(self.state, ensure_ascii=False, indent=2), encoding='utf-8')
            tmp.replace(self.file)
            return
        except OSError:
            return

    def snapshot(self) -> dict[str, Any]:
        return copy.deepcopy(self.state)

    def toggle_module(self, module_id: str, enabled: bool) -> dict[str, Any]:
        if module_id not in self.state['modules']:
            raise ValueError('未知的玩法扩展模块')
        self.state['modules'][module_id] = bool(enabled)
        if module_id == 'bounty_board' and enabled and not self.state['bounties']:
            self.state['bounties'] = self._generate_bounties()
        if module_id == 'ambush_events' and enabled:
            self.state['ambush']['last_triggered_at'] = time.time()
        self._save()
        return self.snapshot()

    def _generate_bounties(self) -> list[dict[str, Any]]:
        kill_target = random.choice([15, 25, 40, 60])
        pick_target = random.choice([5, 10, 15, 25])
        rift_target = random.choice([1, 2, 3])
        return [{'id': f'kill_{int(time.time())}_{random.randint(10, 99)}', 'kind': 'kill', 'title': f'清剿魔物：挂机击杀 {kill_target} 只怪物', 'target': kill_target, 'progress': 0, 'reward_points': kill_target * 4, 'reward_gold': kill_target * 5000, 'claimed': False}, {'id': f'pick_{int(time.time())}_{random.randint(10, 99)}', 'kind': 'pickup', 'title': f'战利品回收：挂机拾取 {pick_target} 件战利品', 'target': pick_target, 'progress': 0, 'reward_points': pick_target * 8, 'reward_gold': pick_target * 8000, 'claimed': False}, {'id': f'rift_{int(time.time())}_{random.randint(10, 99)}', 'kind': 'rift_clear', 'title': f'秘境试炼：通关 {rift_target} 层无尽秘境', 'target': rift_target, 'progress': 0, 'reward_points': rift_target * 120, 'reward_gold': rift_target * 50000, 'claimed': False}]

    def refresh_bounties(self) -> dict[str, Any]:
        self.state['bounties'] = self._generate_bounties()
        self._save()
        return self.snapshot()

    def _add_progress(self, kind: str, delta: int) -> None:
        if delta <= 0:
            return
        changed = False
        for b in self.state['bounties']:
            if b.get('kind') != kind:
                continue
            if b.get('claimed'):
                continue
            before = int(b.get('progress', 0))
            after = min(int(b.get('target', 1)), before + delta)
            if after != before:
                b['progress'] = after
                changed = True
        if changed:
            self._save()

    def tick(self, gm) -> None:
        '''Called periodically from the single GM worker thread.'''

        if gm.client is None or gm.server is None:
            return
        auto = gm.automation
        killed = int(getattr(auto, 'killed', 0) or 0)
        picked = int(getattr(auto, 'picked', 0) or 0)
        dk = max(0, killed - self._last_auto_killed) if killed >= self._last_auto_killed else 0
        dp = max(0, picked - self._last_auto_picked) if picked >= self._last_auto_picked else 0
        self._last_auto_killed = killed
        self._last_auto_picked = picked
        if dk > 0:
            if self.state['modules']['kanai_cube'] or self.state['modules']['bounty_board']:
                self.state['points'] = int(self.state.get('points', 0)) + dk * 2
            if self.state['modules']['bounty_board']:
                self._add_progress('kill', dk)
            self._save()
        if dp > 0 and self.state['modules']['bounty_board']:
            self._add_progress('pickup', dp)
        rift = self.state['rift']
        if self.state['modules']['endless_rift'] and rift.get('active'):
            waves = gm.monster_waves
            if not waves.running:
                if waves.completed_groups > 0 and waves.remaining == 0:
                    floor = int(rift.get('active_floor') or 1)
                    reward_pts = 80 + floor * 25
                    reward_gold = min(5000000, 30000 + floor * 25000)
                    rift['active'] = False
                    rift['cleared_count'] = int(rift.get('cleared_count', 0)) + 1
                    rift['best_floor'] = max(int(rift.get('best_floor', 0)), floor)
                    rift['current_floor'] = min(100, floor + 1)
                    self.state['points'] = int(self.state.get('points', 0)) + reward_pts
                    rift['last_reward'] = f'第 {floor} 层通关！获得 +{reward_pts} 秘境点数，+{reward_gold:,} 金币'
                    if self.state['modules']['bounty_board']:
                        self._add_progress('rift_clear', 1)
                    try:
                        if gm.refresh().get('gm_enabled'):
                            gm.execute('add_gold', amount=reward_gold, money_type=4)
                    except Exception:
                        pass
                    self._save()
        if self.state['modules']['ambush_events']:
            if auto.running:
                if not auto.paused:
                    amb = self.state['ambush']
                    interval_sec = max(180, int(amb.get('interval_minutes', 5)) * 60)
                    now = time.time()
                    if now - float(amb.get('last_triggered_at', 0)) >= interval_sec:
                        try:
                            if gm.refresh().get('gm_enabled'):
                                self.trigger_ambush(gm)
                                return
                        except Exception:
                            amb['last_triggered_at'] = now
                            self._save()

    def start_rift_floor(self, gm, floor: int) -> dict[str, Any]:
        if not self.state['modules']['endless_rift']:
            raise ValueError('请先开启「无尽秘境爬塔」模块开关')
        floor = max(1, min(100, int(floor)))
        snap = gm.refresh()
        if not snap.get('gm_enabled'):
            raise ValueError('开启无尽秘境需要先启用 GM 模式')
        monsters = [m for m in gm.catalogs.get('monsters') or [] if 1 <= int(m.get('id', 0)) if int(m.get('id', 0)) < 10000]
        if not monsters:
            raise ValueError('怪物目录未就绪')
        scale = round(min(25.0, 1.0 + (floor - 1) * 0.15), 2)
        try:
            gm.execute('create_challenge_room', attack_multiplier=scale, defense_multiplier=scale, reset_if_needed=True)
        except Exception:
            pass
        idx_base = min(len(monsters) - 1, max(0, int(floor / 100.0 * (len(monsters) - 1))))
        pool = monsters[max(0, idx_base - 8):min(len(monsters), idx_base + 8)] or monsters[:10]
        mob1 = random.choice(pool)
        mob2 = random.choice(pool)
        is_boss_floor = floor % 5 == 0
        waves_cfg = {'repetitions': 1, 'waves': [{'monster_id': int(mob1['id']), 'quantity': min(12, 4 + floor // 10), 'kind': 1 if floor >= 3 else 0, 'delay_seconds': 0, 'affixes_only': False}, {'monster_id': int(mob2['id']), 'quantity': 2 if is_boss_floor else 1, 'kind': 2 if is_boss_floor or floor >= 5 else 1, 'delay_seconds': 2, 'affixes_only': False}]}
        if gm.monster_waves.running:
            gm.execute('stop_monster_waves')
        gm.execute('start_monster_waves', config=waves_cfg)
        self.state['rift'].update({'active': True, 'active_floor': floor, 'current_floor': floor, 'started_at': time.time(), 'last_reward': f'正在挑战第 {floor} 层（攻防倍率 {scale}×，怪物：{mob1['name']} / {mob2['name']}）'})
        self._save()
        return {'message': f'无尽秘境第 {floor} 层已开启（怪物倍率 {scale}×）！清完所有波次自动结算奖励。', 'mods': self.snapshot(), 'snapshot': gm.refresh()}

    def claim_bounty(self, gm, bounty_id: str) -> dict[str, Any]:
        if not self.state['modules']['bounty_board']:
            raise ValueError('请先开启「猎魔悬赏委托」模块开关')
        row = next((b for b in self.state['bounties'] if b['id'] == bounty_id), None)
        if not row:
            raise ValueError('未找到该悬赏委托')
        if row.get('claimed'):
            raise ValueError('该悬赏奖励已经领取过了')
        if int(row.get('progress', 0)) < int(row.get('target', 1)):
            raise ValueError('悬赏目标尚未完成')
        pts = int(row.get('reward_points', 50))
        gold = int(row.get('reward_gold', 10000))
        self.state['points'] = int(self.state.get('points', 0)) + pts
        row['claimed'] = True
        msg = f'悬赏已领取：+{pts} 秘境点数'
        if gold > 0 and gm.refresh().get('gm_enabled'):
            try:
                gm.execute('add_gold', amount=gold, money_type=4)
                msg += f'，+{gold:,} 金币'
            except Exception:
                pass
        self._save()
        return {'message': msg, 'mods': self.snapshot(), 'snapshot': gm.refresh()}

    def trigger_ambush(self, gm) -> dict[str, Any]:
        if not self.state['modules']['ambush_events']:
            raise ValueError('请先开启「动态乱入宝藏首领」模块开关')
        snap = gm.refresh()
        if not snap.get('gm_enabled'):
            raise ValueError('触发乱入首领需要先开启 GM 模式')
        monsters = [m for m in gm.catalogs.get('monsters') or [] if 1 <= int(m.get('id', 0)) if int(m.get('id', 0)) < 10000]
        if not monsters:
            raise ValueError('怪物目录未就绪')
        chosen = random.choice(monsters[:min(len(monsters), 80)])
        gm.execute('spawn_monster', monster_id=int(chosen['id']), monster_kind=2, count=1)
        bonus_pts = 60
        self.state['points'] = int(self.state.get('points', 0)) + bonus_pts
        self.state['ambush']['last_triggered_at'] = time.time()
        self.state['ambush']['total_triggered'] = int(self.state['ambush'].get('total_triggered', 0)) + 1
        self.state['ambush']['active_boss'] = f'乱入首领·{chosen['name']}'
        self._save()
        return {'message': f'⚠️ 宝藏首领「{chosen['name']}」已乱入在你身边！击杀获取高星战利品（触发奖励 +{bonus_pts} 秘境点）。', 'mods': self.snapshot(), 'snapshot': gm.refresh()}

    def set_ambush_interval(self, minutes: int) -> dict[str, Any]:
        minutes = max(3, min(30, int(minutes)))
        self.state['ambush']['interval_minutes'] = minutes
        self._save()
        return self.snapshot()

    def cube_forge(self, gm, operation: str, tag: int) -> dict[str, Any]:
        '''Fair point-consuming equipment progression (star up / random affix / weapon growth).'''

        if not self.state['modules']['kanai_cube']:
            raise ValueError('请先开启「公平消耗型卡奈魔盒」模块开关')
        snap = gm.refresh()
        if not snap.get('gm_enabled'):
            raise ValueError('魔盒重铸与成长需要先开启 GM 模式')
        eq_res = gm.execute('read_equipment')
        items = eq_res['equipment']['items']
        item = next((it for it in items if it['tag'] == tag), None)
        if not item:
            raise ValueError('未在主背包中找到所选装备，请先将装备卸到主背包并刷新')
        props = item.get('properties') or {}
        identity = eq_res['snapshot']['actor_identity']
        points = int(self.state.get('points', 0))
        item_snap = (item.get('selector') or {}).get('raw_item_snapshot') or item.get('raw_item_snapshot')
        item_ctx = item.get('expected_context', item.get('context_id', 0))
        if operation == 'star_up':
            cur_q = int(props.get('quality', item.get('quality', 0)) or 0)
            if cur_q >= 8:
                raise ValueError('该装备已达到最高 8 星（史诗）')
            cost = 100 * (cur_q + 1)
            if points < cost:
                raise ValueError(f'秘境点数不足：升至 {cur_q + 1} 星需要 {cost} 点，当前仅 {points} 点（可通过爬塔/悬赏/挂机击杀获取）')
            res = gm.execute('edit_equipment_properties', request={'tag': item['tag'], 'expected_item': item_snap, 'expected_actor_identity': identity, 'changes': {'quality': cur_q + 1}})
            self.state['points'] = points - cost
            self.state['cube']['total_forges'] = int(self.state['cube'].get('total_forges', 0)) + 1
            self._save()
            return {'message': f'✨ 升星成功！{item['name']} 晋升至 {cur_q + 1} 星（消耗 {cost} 秘境点）', 'mods': self.snapshot(), 'equipment': res.get('equipment'), 'snapshot': res.get('snapshot', gm.refresh())}
        if operation == 'random_affix':
            records = item.get('records') or []
            if len(records) >= 6:
                raise ValueError('该装备已有 6 条词缀（已满），可先在装备工坊删掉一条再重铸')
            cost = 150
            if points < cost:
                raise ValueError(f'秘境点数不足：随机重铸词缀需要 {cost} 点，当前仅 {points} 点')
            existing_keys = {r['key'] for r in records}
            defs = [d for d in schema_for_item(item['item_type']) if d['type'] not in existing_keys]
            if not defs:
                raise ValueError('该部位没有更多可添加的原版合法词缀')
            chosen = random.choice(defs)
            bounds = chosen.get('bounds') or []
            tier = random.choice(bounds) if bounds else {'index': 0, 'low': chosen.get('min', 1), 'high': chosen.get('max', 1), 'dura': 0}
            spec = {'definition_id': chosen['id'], 'tier_index': tier['index'], 'rate': chosen.get('rate', 100), 'dura': tier.get('dura', 0)}
            if chosen.get('range'):
                v1 = random.randint(tier['low'], tier['high'])
                v2 = random.randint(v1, tier['high'])
                spec['low'] = v1
                spec['high'] = v2
            else:
                spec['value'] = random.randint(tier['low'], tier['high'])
            res = gm.execute('write_equipment_affixes', request={'tag': item['tag'], 'expected_actor_identity': identity, 'expected_item': item_snap, 'expected_context': item_ctx, 'additions': [spec], 'activate_all': True})
            self.state['points'] = points - cost
            self.state['cube']['total_forges'] = int(self.state['cube'].get('total_forges', 0)) + 1
            self._save()
            return {'message': f'🎲 魔盒重铸成功！为 {item['name']} 注入新词缀「{chosen['name']}」（消耗 {cost} 秘境点）', 'mods': self.snapshot(), 'equipment': res.get('equipment'), 'snapshot': res.get('snapshot', gm.refresh())}
        if operation == 'weapon_growth':
            allowed = props.get('allowed_base_fields') or []
            job = snap['player']['job']
            preferred = {0: ['max_dc', 'max_ac', 'max_mac'], 1: ['max_mc', 'max_mac', 'max_ac'], 2: ['max_sc', 'max_mac', 'max_ac'], 3: ['max_dc', 'max_ac', 'max_mac']}.get(job, ['max_dc', 'max_ac'])
            stat_key = next((k for k in preferred if k in allowed), None)
            if not stat_key:
                raise ValueError('该装备部位不支持主属性成长强化')
            tag_str = str(item['tag'])
            growth_lv = int(self.state['cube']['growth_counts'].get(tag_str, 0))
            cost = 80 * (growth_lv + 1)
            if points < cost:
                raise ValueError(f'秘境点数不足：成长至 Lv.{growth_lv + 1} 需要 {cost} 点，当前仅 {points} 点')
            cur_val = int(props.get(stat_key, 0) or 0)
            res = gm.execute('edit_equipment_properties', request={'tag': item['tag'], 'expected_item': item_snap, 'expected_actor_identity': identity, 'changes': {stat_key: cur_val + 1}})
            self.state['points'] = points - cost
            self.state['cube']['growth_counts'][tag_str] = growth_lv + 1
            self.state['cube']['total_forges'] = int(self.state['cube'].get('total_forges', 0)) + 1
            self._save()
            stat_label = {'max_dc': '攻击上限', 'max_mc': '魔法上限', 'max_sc': '道术上限', 'max_ac': '防御上限', 'max_mac': '魔防上限'}.get(stat_key, stat_key)
            return {'message': f'🔥 装备成长成功！{item['name']} {stat_label} +1（现为 {cur_val + 1}，成长 Lv.{growth_lv + 1}，消耗 {cost} 点）', 'mods': self.snapshot(), 'equipment': res.get('equipment'), 'snapshot': res.get('snapshot', gm.refresh())}
        raise ValueError('未知的魔盒操作')


