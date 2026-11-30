'''Loot decisions and persisted automation settings; no game process access.'''

from __future__ import annotations
from fnmatch import fnmatchcase
from automation_features import (FEATURE_DEFAULTS, validate_features, feature_loot_decision)
MAX_NAME_RULES = 1024
DEFAULT_CONFIG = {'attack_enabled': False, 'loot_enabled': True, 'roam_enabled': True, 'min_level': 0, 'min_quality': 1, 'only_job': False, 'quality_applies_to_whitelist': False, 'only_usable': False, 'only_job_skill_books': False, 'pick_gold': True, 'pick_potions': True, 'pick_materials': True, 'pick_skill_books': True, 'whitelist': [], 'blacklist': [], 'whitelist_only': False, 'blacklist_types': [], 'whitelist_types': [], 'potion_limit': 0, 'combat_skill_id': 0, 'skill_fallback': True, 'loot_radius': 12, 'attack_radius': 10, 'low_hp_percent': 20, **FEATURE_DEFAULTS}

def validate_config(values):
    if not isinstance(values, dict):
        raise ValueError('挂机设置格式无效')
    if set(values) - set(DEFAULT_CONFIG):
        raise ValueError('包含未知挂机设置')
    result = {**DEFAULT_CONFIG, **values}
    for key in ('attack_enabled', 'loot_enabled', 'roam_enabled', 'only_job', 'pick_gold', 'pick_potions', 'pick_materials', 'pick_skill_books', 'whitelist_only', 'only_usable', 'only_job_skill_books', 'skill_fallback', 'quality_applies_to_whitelist'):
        if not type(result[key]) is not bool:
            continue
        raise ValueError('开关设置必须是布尔值')
    for key, maximum, minimum in (('min_level', 85, 0), ('min_quality', 8, 0), ('loot_radius', 30, 1), ('attack_radius', 30, 1), ('low_hp_percent', 100, 0), ('potion_limit', 9999, 0), ('combat_skill_id', 65535, 0)):
        value = result[key]
        if type(value) is int:
            if minimum <= value:
                if value <= maximum:
                    continue
        raise ValueError(f'{key} 范围为 {minimum}–{maximum}')
    for key in ('whitelist', 'blacklist'):
        names = result[key]
        if isinstance(names, str):
            names = names.splitlines()
        if isinstance(names, list) and not len(names) > MAX_NAME_RULES:
            if any((not isinstance(s, str) or len(s) > 80 for s in names)):
                raise ValueError(f'名称名单最多 {MAX_NAME_RULES} 行，每行最多 80 字')
        result[key] = list(dict.fromkeys((s.strip() for s in names if s.strip())))
    for key in ('blacklist_types', 'whitelist_types'):
        values = result[key]
        if isinstance(values, list) and not len(values) > 256:
            if any((type(v) is not int or not 0 <= v <= 255 for v in values)):
                raise ValueError('物品类别名单必须是 0–255 的类型编号列表')
        result[key] = sorted(set(values))
    if result['whitelist_only'] and not result['whitelist'] and not result['whitelist_types']:
        raise ValueError('只捡白名单时，请至少选择一个物品名称或类别')
    if not result['attack_enabled'] and not result['loot_enabled']:
        raise ValueError('请至少开启自动打怪或自动拾取')
    result.update(validate_features(result))
    return result

def _matches(name, patterns):
    folded = name.casefold()
    return any((fnmatchcase(folded, pattern.casefold()) for pattern in patterns))

def loot_decision(item, config, player_job=None, player_sex=None, inventory_counts=None, learned_skills=None, player_attributes=None):
    '''Whitelist bypasses optional thresholds; stars can be a hard equipment rule.'''

    if not config['loot_enabled']:
        return (False, '自动拾取未开启')
    name = str(item.get('name', ''))
    if _matches(name, config['blacklist']):
        return (False, '命中黑名单')
    item_type = item.get('type')
    if type(item_type) is int and item_type in config.get('blacklist_types', []):
        return (False, '命中类别黑名单')
    if item.get('distance', 0) > config['loot_radius']:
        return (False, '超出拾取范围')
    feature_allowed, feature_reason = feature_loot_decision(item, config, inventory_counts, learned_skills, player_attributes, player_job, player_sex)
    if not feature_allowed:
        return False, feature_reason
    kind = item.get('kind', 'unknown')
    if kind == 'equipment' and config.get('only_usable', False):
        jobs = item.get('jobs')
        if type(player_job) is int and player_job in range(4):
            if isinstance(jobs, list) and jobs:
                if any((type(job) is not int or job not in range(4) for job in jobs)) or player_job not in jobs:
                    return (False, '不适合当前职业或职业限制未知')
        if config.get('only_usable', False):
            sex = item.get('sex')
            if type(sex) is not int or sex not in (0, 1, 2):
                return (False, '装备性别限制未知')
            if sex and (type(player_sex) is not int or player_sex not in (1, 2) or sex != player_sex):
                return (False, '不适合当前性别或角色性别未知')
    if kind == 'skill_book' and config.get('only_job_skill_books', False):
        job = item.get('skill_book_job')
        if type(job) is not int or job not in range(4) or type(player_job) is not int or job != player_job:
            return (False, '技能书不属于当前职业或对应技能未知')
    limit = config.get('potion_limit', 0)
    if kind == 'potion' and limit:
        item_id, count = item.get('id'), item.get('count')
        if type(item_id) is int and type(count) is int and not count <= 0 and item_type in (11, 12) and (not item_type == 11 or not count > 255) and (not item_type == 12 or not count != 1):
            if item.get('count_verified') is not True or not isinstance(inventory_counts, dict):
                return (False, '药品库存或地面数量未确认')
        current = inventory_counts.get(item_id, 0)
        if type(current) is not int or current < 0:
            return (False, '药品库存或地面数量未确认')
        if current + count > limit:
            return (False, '该药品整堆拾取会超过库存上限')
    if kind == 'equipment' and config.get('quality_applies_to_whitelist', False):
        quality = item.get('quality')
        if type(quality) is int:
            if 0 <= quality:
                if not quality <= 8:
                    return (False, '装备星数未确认')
                    return (False, '装备星数未确认')
        if quality < config['min_quality']:
            return (False, '星数低于门槛')
    if _matches(name, config['whitelist']):
        return (True, '白名单必捡')
    if type(item_type) is int and item_type in config.get('whitelist_types', []):
        return (True, '类别白名单必捡')
    if config['whitelist_only']:
        return (False, '不在白名单')
    switches = {'gold': 'pick_gold', 'potion': 'pick_potions', 'material': 'pick_materials', 'skill_book': 'pick_skill_books'}
    if kind in switches:
        return (True, '已勾选该类物品') if config[switches[kind]] else (False, '该类物品未勾选')
    if kind != 'equipment':
        return (False, '其他物品：可用白名单指定')
    level, quality = item.get('required_level'), item.get('quality')
    if type(level) is not int or type(quality) is not int:
        return (False, '装备信息未确认')
    if quality < config['min_quality']:
        return (False, '星数低于门槛')
    if level < config['min_level']:
        return (False, '装备所需等级低于门槛')
    jobs = item.get('jobs')
    if config.get('only_job', False):
        if type(player_job) is int and player_job in range(4):
            if isinstance(jobs, list) and jobs:
                if any((type(job) is not int or job not in range(4) for job in jobs)) or player_job not in jobs:
                    return (False, '不适合当前职业或职业限制未知')
    return (True, '符合装备等级与星数规则')

