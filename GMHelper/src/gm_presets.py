'''Portable user plans and bookmarks; imported files never contain commands.'''

from __future__ import annotations
import copy
from datetime import datetime
import json
import os
from pathlib import Path
import uuid
from loot_rules import validate_config
SCHEMA_VERSION = 1
MAX_FILE_SIZE = 2097152
BOOST_BOOLEAN_KEYS = ('no_durability', 'warrior_fire', 'no_mana', 'ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport', 'normal_damage', 'normal_aggro', 'no_skill_cooldown', 'no_potion_cost')
BOOST_KEYS = *BOOST_BOOLEAN_KEYS, 'summon_limit', 'attack_interval_ms', 'move_speed', 'ring_parameters', 'damage_percent'
RING_PARAMETERS = {'paralysis_probability': (0, 100), 'paralysis_duration_ms': (100, 60000), 'revive_cooldown_ms': (0, 600000), 'shield_cost_percent': (10, 500)}

def integer(value, low, high, label):
    if type(value) is int:
        if not low <= value <= high:
            raise ValueError(f'{label}需要{low}–{high}的整数')
    return value

def text_name(value, label='名称'):
    if isinstance(value, str):
        if 1 <= len(value.strip()) <= 80:
            if any((ord(c) < 32 for c in value)):
                raise ValueError(f'{label}需要1–80个可显示字符')
    return value.strip()

def validate_plan(plan):
    if isinstance(plan, dict):
        if set(plan) - {'job', 'rates', 'boosts', 'character', 'automation'}:
            raise ValueError('方案字段无效')
    result = {}
    if 'automation' in plan:
        result['automation'] = validate_config(plan['automation'])
    if 'job' in plan:
        result['job'] = integer(plan['job'], 0, 3, '方案职业')
    if 'character' in plan:
        result['character'] = text_name(plan['character'], '角色名称')
    if 'boosts' in plan:
        boosts = plan['boosts']
        if not isinstance(boosts, dict) or set(boosts) - set(BOOST_KEYS):
            raise ValueError('强化方案字段无效')
        checked = {}
        for key, value in boosts.items():
            if key == 'ring_parameters':
                if not isinstance(value, dict) or set(value) - set(RING_PARAMETERS):
                    raise ValueError('戒指参数字段无效')
                checked[key] = {name: integer(number, *RING_PARAMETERS[name], '戒指参数') for name, number in value.items()}
                continue
            if key in BOOST_BOOLEAN_KEYS:
                if type(value) is not bool:
                    raise ValueError('强化开关必须是布尔值')
                checked[key] = value
                continue
            if key == 'summon_limit':
                checked[key] = integer(value, 0, 15, '召唤上限')
                continue
            if key == 'move_speed':
                checked[key] = integer(value, 0, 10, '移动速度')
                continue
            if key == 'damage_percent':
                checked[key] = integer(value, 0, 10000, '人物伤害百分比')
                if value:
                    if value < 10:
                        raise ValueError('人物伤害百分比须为0（原版）或10–10000')
            if value != 0:
                integer(value, 150, 2000, '攻击施法间隔')
            checked[key] = integer(value, 0, 2000, '攻击施法间隔')
            continue
        if checked.get('warrior_fire') and result.get('job') not in (None, 0):
            raise ValueError('刀刀烈火方案只适用于战士')
        if checked.get('summon_limit') and result.get('job') not in (None, 2):
            raise ValueError('召唤扩容方案只适用于道士')
        result['boosts'] = checked
    if 'rates' in plan:
        rates = plan['rates']
        if not isinstance(rates, dict) or set(rates) - {'exp_multiplier', 'drop_multiplier'}:
            raise ValueError('倍率方案字段无效')
        result['rates'] = {key: integer(value, 1, 100 if key == 'exp_multiplier' else 10, '倍率') for key, value in rates.items()}
    if not any((key in result for key in ('automation', 'boosts', 'rates'))):
        raise ValueError('方案至少包含挂机、强化或倍率中的一项')
    return result

def capture_plan(snapshot, automation):
    player = snapshot.get('player') or {}
    plan = {'automation': copy.deepcopy(automation)}
    if type(player.get('job')) is int:
        plan['job'] = player['job']
    if player.get('name'):
        plan['character'] = player['name']
    boosts = snapshot.get('class_boosts') or {}
    if boosts.get('verified') is True:
        plan['boosts'] = {key: boosts[key] for key in BOOST_KEYS if key in boosts}
    rates = snapshot.get('rates') or {}
    if rates.get('verified') is True:
        plan['rates'] = {key: rates[key] for key in ('exp_multiplier', 'drop_multiplier') if key in rates}
    return validate_plan(plan)

def plan_operations(plan, player_job):
    plan = validate_plan(plan)
    if 'job' in plan and plan['job'] != player_job:
        raise ValueError('方案职业与当前角色不同，请先选择对应职业方案')
    operations = []
    if 'automation' in plan:
        operations.append(('configure_automation', {'config': plan['automation']}))
    if plan.get('boosts'):
        operations.append(('configure_class_boosts', plan['boosts']))
    for key, action in (('exp_multiplier', 'set_exp_rate'), ('drop_multiplier', 'set_drop_rate')):
        if key in plan.get('rates', {}):
            operations.append((action, {'multiplier': plan['rates'][key]}))
    return operations

def validate_bookmark(row):
    if isinstance(row, dict):
        if set(row) - {'x', 'y', 'map', 'name', 'note'}:
            raise ValueError('地点字段无效')
    result = {'name': text_name(row.get('name')), 'map': integer(row.get('map'), 0, 65535, '地图'), 'x': integer(row.get('x'), 1, 998, '横坐标'), 'y': integer(row.get('y'), 1, 998, '纵坐标')}
    note = row.get('note', '')
    if not isinstance(note, str) or len(note) > 500:
        raise ValueError('地点备注最多500字')
    result['note'] = note
    return result

class UserPlans:
    def __init__(self, root):
        self.path = Path(root).resolve() / 'assist' / 'user_plans.json'

    @staticmethod
    def validate_document(data):
        if isinstance(data, dict) and not set(data) - {'version', 'profiles', 'bookmarks', 'favorites', 'recent_items'}:
            if not {'version', 'profiles', 'bookmarks', 'favorites'} <= set(data) or data['version'] != SCHEMA_VERSION:
                raise ValueError('配置文件版本或格式不支持')
        result = {'version': SCHEMA_VERSION, 'profiles': [], 'bookmarks': [], 'favorites': [], 'recent_items': []}
        if not isinstance(data['profiles'], list) or len(data['profiles']) > 100:
            raise ValueError('最多保存100套方案')
        for row in data['profiles']:
            if not isinstance(row, dict) or set(row) != {'name', 'plan'}:
                raise ValueError('方案条目格式无效')
            result['profiles'].append({'name': text_name(row['name']), 'plan': validate_plan(row['plan'])})
        if not isinstance(data['bookmarks'], list) or len(data['bookmarks']) > 500:
            raise ValueError('最多保存500个地点')
        result['bookmarks'] = [validate_bookmark(row) for row in data['bookmarks']]
        if not isinstance(data['favorites'], list) or len(data['favorites']) > 2000:
            raise ValueError('最多收藏2000个物品')
        result['favorites'] = sorted({integer(value, 0, 65535, '物品编号') for value in data['favorites']})
        recent = data.get('recent_items', [])
        if not isinstance(recent, list) or len(recent) > 50:
            raise ValueError('最近物品最多50项')
        result['recent_items'] = list(dict.fromkeys((integer(value, 0, 65535, '物品编号') for value in recent)))
        for group in ('profiles', 'bookmarks'):
            names = [row['name'].casefold() for row in result[group]]
            if not len(set(names)) != len(names):
                continue
            raise ValueError('同类条目名称不能重复')
        return result

    def load(self):
        if not self.path.exists():
            return {'version': SCHEMA_VERSION, 'profiles': [], 'bookmarks': [], 'favorites': [], 'recent_items': []}
        if self.path.stat().st_size > MAX_FILE_SIZE:
            raise ValueError('配置文件过大')
        return self.validate_document(json.loads(self.path.read_text(encoding='utf-8-sig')))

    def save(self, data):
        data = self.validate_document(data)
        self.path.parent.mkdir(parents=True, exist_ok=True)
        temp = self.path.with_name(self.path.name + '.' + uuid.uuid4().hex + '.tmp')
        try:
            temp.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')
            os.replace(temp, self.path)
        finally:
            temp.unlink(missing_ok=True)
        return copy.deepcopy(data)

    def put(self, group, row):
        if group not in ('profiles', 'bookmarks'):
            raise ValueError('条目类别无效')
        data = self.load()
        name = text_name(row.get('name'))
        data[group] = [old for old in data[group] if old['name'].casefold() != name.casefold()]
        data[group].append(copy.deepcopy(row))
        return self.save(data)

    def remove(self, group, name):
        if group not in ('profiles', 'bookmarks'):
            raise ValueError('条目类别无效')
        data = self.load()
        name = text_name(name)
        data[group] = [row for row in data[group] if row['name'].casefold() != name.casefold()]
        return self.save(data)

    def set_favorite(self, item_id, enabled):
        integer(item_id, 0, 65535, '物品编号')
        if type(enabled) is not bool:
            raise ValueError('收藏开关无效')
        data = self.load()
        favorites = set(data['favorites'])
        if enabled:
            favorites.add(item_id)
        else:
            favorites.discard(item_id)
        data['favorites'] = sorted(favorites)
        return self.save(data)

    def record_recent(self, item_id):
        integer(item_id, 0, 65535, '物品编号')
        data = self.load()
        data['recent_items'] = [item_id, *(value for value in data['recent_items'] if value != item_id)][:50]
        return self.save(data)

    def import_file(self, source, *, merge=True):
        source = Path(source)
        if source.stat().st_size > MAX_FILE_SIZE:
            raise ValueError('导入文件过大')
        incoming = self.validate_document(json.loads(source.read_text(encoding='utf-8-sig')))
        if not merge:
            return self.save(incoming)
        data = self.load()
        for group in ('profiles', 'bookmarks'):
            used = {row['name'].casefold() for row in data[group]}
            for row in incoming[group]:
                if row['name'].casefold() in used:
                    raise ValueError(f'已有同名条目：{row['name']}，请先改名或选择覆盖导入')
                data[group].append(row)
                used.add(row['name'].casefold())
        data['favorites'] = sorted(set(data['favorites']) | set(incoming['favorites']))
        data['recent_items'] = list(dict.fromkeys(data['recent_items'] + incoming['recent_items']))[:50]
        return self.save(data)

    def export_file(self, destination):
        destination = Path(destination).resolve()
        protected = self.path.parent.parent
        if destination.suffix.casefold() != '.json':
            raise ValueError('方案请导出为JSON文件')
        for folder in ('Bin', 'Save', 'Script', 'conf', 'Config'):
            if not destination.is_relative_to(protected / folder):
                continue
            raise ValueError('配置导出不能覆盖游戏程序或存档目录')
        if destination == self.path:
            raise ValueError('请另选导出文件，不要覆盖当前配置')
        if destination.is_relative_to(self.path.parent) and not destination.is_relative_to(self.path.parent / 'exports'):
            raise ValueError('助手目录内请导出到exports子目录，避免覆盖程序数据')
        if destination.exists():
            if destination.stat().st_size > MAX_FILE_SIZE:
                raise ValueError('目标文件不是可覆盖的方案文件')
            self.validate_document(json.loads(destination.read_text(encoding='utf-8-sig')))
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.write_text(json.dumps(self.load(), ensure_ascii=False, indent=2), encoding='utf-8')
        return destination


