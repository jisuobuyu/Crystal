'''Searchable original-game tables and validated item bundles.'''

from __future__ import annotations
from collections import Counter
import copy
from content_data import DATA
SECTION_NAMES = {'crafting': '装备制作', 'refining': '装备炼制', 'potentials': '装备潜能', 'suits': '套装', 'titles': '江湖称号', 'quests': '任务阶段'}
LIFE_SKILL_NAMES = ('冶炼矿石', '冶炼木材', '冶炼布料', '冶炼宝石', '制作装备')

def query(section, text='', inventory=None, *, catalog=None, job=None, sex=None, quests=None):
    if section not in SECTION_NAMES or not isinstance(text, str) or len(text) > 200:
        raise ValueError('图鉴类别或搜索内容无效')
    folded = text.casefold().strip()
    rows = []
    for source in DATA[section]:
        if folded and folded not in str(source).casefold():
            continue
        row = copy.deepcopy(source)
        if section in ('crafting', 'refining'):
            for material in row['materials']:
                current = (inventory or {}).get(material['id'])
                material['owned'] = current if type(current) is int and current >= 0 else None
                material['missing'] = max(0, material['count'] - current) if material['owned'] is not None else None
        if section == 'suits':
            if catalog is not None and job is not None and sex is not None:
                try:
                    pass
                except ValueError as exc:
                    if str(exc) != '这套物品不适用于当前角色':
                        raise
                    desired = {}
                    row['ownership_warning'] = str(exc)
                try:
                    desired = {item['item_id']: item['quantity'] for item in suit_bundle(row['id'], catalog, job=job, sex=sex)}
                except ValueError as exc:
                    if str(exc) != '这套物品不适用于当前角色':
                        raise
                    desired = {}
                    row['ownership_warning'] = str(exc)
                for item in row['items']:
                    current = (inventory or {}).get(item['id'])
                    item['required_count'] = desired.get(item['id'], 0)
                    item['owned'] = current if type(current) is int and current >= 0 else None
                    item['missing'] = max(0, item['required_count'] - current) if item['owned'] is not None else None
                row['ownership_scope'] = '当前主背包；已穿戴与仓库物品未计入，此数字不表示已激活套装效果'
        if section == 'quests' and isinstance(quests, dict):
            step = quests.get('steps', {}).get(row['quest_id'])
            counter = quests.get('counters', {}).get(row['quest_id'])
            row['current_step'] = step
            row['current_counter'] = counter
            row['is_current'] = step is not None and row.get('step') == step
            if type(counter) is int:
                for key in ('xDescript', 'xRequire', 'xReward'):
                    if key in row:
                        row[key] = row[key].replace('{当前计数}', str(counter))
        rows.append(row)
        continue
    return rows

def selected_record(section, record_id):
    if section not in ('crafting', 'refining', 'suits', 'potentials', 'titles') or type(record_id) is not int:
        raise ValueError('图鉴选择无效')
    row = next((row for row in DATA[section] if row['id'] == record_id), None)
    if row is None:
        raise ValueError('图鉴中没有此条目')
    return copy.deepcopy(row)

def material_bundle(section, record_id, repetitions=1):
    if section in ('crafting', 'refining') and type(repetitions) is int:
        if not 1 <= repetitions <= 99:
            raise ValueError('材料组合参数无效')
    row = selected_record(section, record_id)
    counts = Counter()
    for material in row['materials']:
        counts[material['id']] += material['count'] * repetitions
    if any((value > 9999 for value in counts.values())):
        raise ValueError('材料数量过大')
    return [{'item_id': key, 'quantity': value, 'quality': 0} for key, value in sorted(counts.items())]

def suit_bundle(suit_id, catalog, *, job, sex):
    if type(job) is not int or job not in range(4) or type(sex) is not int or sex not in (1, 2):
        raise ValueError('请先确认当前角色职业和性别')
    rows = {row['id']: row for row in catalog}
    suit = selected_record('suits', suit_id)
    counts = Counter()
    for entry in suit['items']:
        row = rows.get(entry['id'])
        if row is None:
            raise ValueError('套装物品不在当前版本目录')
        jobs, required_sex = row.get('jobs'), row.get('sex')
        if not isinstance(jobs, list) or type(required_sex) is not int:
            raise ValueError('套装穿戴条件未确认')
        if job not in jobs or required_sex not in (0, sex):
            continue
        counts[entry['id']] += 1
    for item_id in counts:
        if rows[item_id].get('type') in (4, 5):
            counts[item_id] = max(2, counts[item_id])
    if not counts:
        raise ValueError('这套物品不适用于当前角色')
    return [{'item_id': key, 'quantity': value, 'quality': 0} for key, value in sorted(counts.items())]

def point_probabilities(weights):
    if isinstance(weights, list) and len(weights) == 8:
        if any((type(value) is not int or not 0 <= value <= 65535 for value in weights)):
            raise ValueError('请输入8个0–65535的极品附加点数权重')
    total = sum(weights)
    if total == 0:
        raise ValueError('权重不能全部为0')
    return [{'points': index + 1, 'weight': value, 'probability': value / total} for index, value in enumerate(weights)]

POINT_PRESETS = {'原版': DATA['point_weights'], '偏高点数': [0, 0, 1, 2, 4, 8, 16, 32], '最高8点': [0, 0, 0, 0, 0, 0, 0, 1], '均匀': [1] * 8}
