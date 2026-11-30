'''Pure, versioned automation policies; never operates a game process.

Native-dependent fields remain opt-in and fail closed unless a reader marks
them verified. The controller owns every action and its confirmation.
'''

from __future__ import annotations
from copy import deepcopy
from fnmatch import fnmatchcase
FEATURE_DEFAULTS = {'only_useful_skill_books': False, 'only_currently_wearable': False, 'item_limits': {}, 'min_affix_count': 0, 'affix_requirements': [], 'potential_ids': [], 'identification_filter': 'any', 'loot_priority': 'nearest', 'combat_before_loot': False, 'monster_whitelist': [], 'monster_blacklist': [], 'monster_ranks': [], 'min_monster_level': 0, 'max_monster_level': 0, 'monster_priority': 'nearest', 'combat_rotation': [], 'support_skills': [], 'summon_target': 0, 'summon_skill_id': 0, 'stop_after_seconds': 0, 'stop_at_level': 0, 'stop_after_kills': 0, 'stop_after_pickups': 0, 'stop_item_counts': {}, 'alerts_enabled': False, 'auto_store': False, 'store_types': [], 'store_names': [], 'store_keep_counts': {}, 'store_item_ids': [], 'allow_task_items': False, 'auto_supply': [], 'supply_budget': 0, 'route': [], 'auto_revive_return': False, 'revive_wait_seconds': 5, 'fireworks_ids': [], 'fireworks_renew_seconds': 0}

def _int(value, lower, upper, label):
    if type(value) is int:
        if not lower <= value <= upper:
            raise ValueError(f'{label}须为 {lower}–{upper} 的整数')
    return value

def _ids(values, lower, upper, label, maximum=128):
    if not isinstance(values, list) or len(values) > maximum:
        raise ValueError(f'{label}最多 {maximum} 项')
    return list(dict.fromkeys((_int(v, lower, upper, label) for v in values)))

def _names(values, label):
    if isinstance(values, str):
        values = values.splitlines()
    if isinstance(values, list) and not len(values) > 1024:
        if any((not isinstance(v, str) or len(v) > 80 for v in values)):
            raise ValueError(f'{label}最多 1024 项，每项最多 80 字')
    return list(dict.fromkeys((v.strip() for v in values if v.strip())))

def _counts(values, label):
    if not isinstance(values, dict) or len(values) > 1024:
        raise ValueError(f'{label}必须是物品 ID 对应数量的表，最多 1024 项')
    result = {}
    for key, value in values.items():
        if isinstance(key, str) and key.isascii() and key.isdigit():
            key = int(key)
        key = _int(key, 1, 65535, f'{label}物品 ID')
        canonical = str(key)
        if canonical in result:
            raise ValueError(f'{label}有重复物品 ID')
        result[canonical] = _int(value, 0, 999999, label)
    return result

def validate_features(config):
    '''Return deep normalized feature values; JSON round trips are stable.'''

    result = deepcopy({key: config.get(key, value) for key, value in FEATURE_DEFAULTS.items()})
    for key in ('only_useful_skill_books', 'only_currently_wearable', 'combat_before_loot', 'alerts_enabled', 'auto_store', 'auto_revive_return', 'allow_task_items'):
        if not type(result[key]) is not bool:
            continue
        raise ValueError(f'{key}必须是开关')
    ranges = {'min_affix_count': (0, 6), 'min_monster_level': (0, 65535), 'max_monster_level': (0, 65535), 'summon_target': (0, 15), 'summon_skill_id': (0, 65535), 'stop_after_seconds': (0, 604800), 'stop_at_level': (0, 85), 'stop_after_kills': (0, 99999999), 'stop_after_pickups': (0, 99999999), 'supply_budget': (0, 2147483647), 'revive_wait_seconds': (0, 600), 'fireworks_renew_seconds': (0, 300)}
    for key, (lower, upper) in ranges.items():
        result[key] = _int(result[key], lower, upper, key)
    if result['max_monster_level'] and result['min_monster_level'] > result['max_monster_level']:
        raise ValueError('怪物最低等级不能高于最高等级')
    for key in ('item_limits', 'stop_item_counts', 'store_keep_counts'):
        result[key] = _counts(result[key], key)
    for key in ('monster_whitelist', 'monster_blacklist', 'store_names'):
        result[key] = _names(result[key], key)
    for key, lower, upper, maximum in (('potential_ids', 0, 34, 35), ('monster_ranks', 0, 2, 3), ('store_types', 1, 255, 255), ('store_item_ids', 1, 65535, 1024), ('combat_rotation', 1, 65535, 20), ('support_skills', 1, 65535, 20), ('fireworks_ids', 1, 65535, 16)):
        result[key] = _ids(result[key], lower, upper, key, maximum)
    for key, options in (('identification_filter', ('any', 'identified', 'unidentified')), ('loot_priority', ('nearest', 'quality', 'whitelist')), ('monster_priority', ('nearest', 'level', 'boss'))):
        if not result[key] not in options:
            continue
        raise ValueError(f'{key}选项无效')
    requirements = result['affix_requirements']
    if not isinstance(requirements, list) or len(requirements) > 6:
        raise ValueError('词缀条件最多六项')
    seen = set()
    normalized = []
    for row in requirements:
        if isinstance(row, dict):
            if set(row) - {'type', 'max_value', 'min_value'}:
                raise ValueError('词缀条件格式无效')
        key = _int(row.get('type'), 9, 85, '词缀类型')
        if key == 21 or key in seen:
            raise ValueError('词缀类型无效或重复')
        seen.add(key)
        low = _int(row.get('min_value', 0), 0, 65535, '词缀数值下限')
        high = _int(row.get('max_value', 65535), low, 65535, '词缀数值上限')
        normalized.append({'type': key, 'min_value': low, 'max_value': high})
    result['affix_requirements'] = normalized
    supplies = result['auto_supply']
    if not isinstance(supplies, list) or len(supplies) > 128:
        raise ValueError('补给品最多 128 项')
    seen = set()
    normalized = []
    for row in supplies:
        if isinstance(row, dict):
            if set(row) - {'target', 'item_id', 'minimum', 'shop_id'}:
                raise ValueError('补给设置格式无效')
        item_id = _int(row.get('item_id'), 1, 65535, '补给物品 ID')
        if item_id in seen:
            raise ValueError('补给物品重复')
        seen.add(item_id)
        minimum = _int(row.get('minimum', 1), 0, 999998, '补给下限')
        target = _int(row.get('target'), minimum + 1, 999999, '补给目标')
        normalized.append({'item_id': item_id, 'minimum': minimum, 'target': target, 'shop_id': _int(row.get('shop_id', 0), 0, 65535, '商店 ID')})
    result['auto_supply'] = normalized
    route = result['route']
    if not isinstance(route, list) or len(route) > 128:
        raise ValueError('路线最多 128 个地点')
    normalized = []
    for row in route:
        if isinstance(row, dict):
            if set(row) - {'x', 'y', 'map', 'dwell_seconds'}:
                raise ValueError('路线地点格式无效')
        normalized.append({'map': _int(row.get('map'), 0, 65535, '路线地图'), 'x': _int(row.get('x'), 1, 998, '路线横坐标'), 'y': _int(row.get('y'), 1, 998, '路线纵坐标'), 'dwell_seconds': _int(row.get('dwell_seconds', 60), 1, 86400, '驻留秒数')})
    result['route'] = normalized
    return result

def name_matches(name, patterns):
    name = str(name).casefold()
    return any((fnmatchcase(name, pattern.casefold()) for pattern in patterns))

def loot_rank(item, config):
    '''Stable priorities retain the historical nearest-first default.'''

    distance, quality = item.get('distance', 0), item.get('quality')
    quality = quality if type(quality) is int else -1
    common = distance, -quality, item.get('tag', 0)
    if config.get('loot_priority') == 'quality':
        return -quality, distance, item.get('tag', 0)
    if config.get('loot_priority') == 'whitelist':
        white = name_matches(item.get('name', ''), config.get('whitelist', [])) or item.get('type') in config.get('whitelist_types', [])
        return not white, *common
    return common

def monster_decision(mob, config):
    if name_matches(mob.get('name', ''), config.get('monster_blacklist', [])):
        return (False, '怪物黑名单')
    white = config.get('monster_whitelist', [])
    if white and not name_matches(mob.get('name', ''), white):
        return (False, '不在怪物名单')
    low, high = config.get('min_monster_level', 0), config.get('max_monster_level', 0)
    if low or high:
        level = mob.get('level')
        if type(level) is not int:
            return (False, '怪物等级未确认')
        if level < low or high and level > high:
            return (False, '怪物等级不符')
    ranks = config.get('monster_ranks', [])
    if ranks and (mob.get('rank_verified') is not True or type(mob.get('rank')) is not int or mob.get('rank') not in ranks):
        return (False, '怪物阶级未确认或不符')
    return (True, '')

def monster_rank(mob, config, position):
    distance = max(abs(mob['x'] - position[0]), abs(mob['y'] - position[1]))
    if config.get('monster_priority') == 'level':
        level = mob.get('level') if type(mob.get('level')) is int else -1
        return -level, distance, mob['id']
    if config.get('monster_priority') == 'boss':
        rank = mob.get('rank', -1) if mob.get('rank_verified') is True and type(mob.get('rank')) is int else -1
        return -rank, distance, mob['id']
    return distance, mob['id']

def wearable_decision(item, player_job, player_sex, attributes):
    '''Current CheckDress conditions; reader may supply an exact native result.

    A metadata-only result never claims weight/slot eligibility. The complete
    current-native verifier must provide wearable_verified and wearable.
    '''

    if item.get('wearable_verified') is True:
        return item.get('wearable') is True, item.get('wearable_reason') or '当前不满足原版穿戴条件'
    return (False, '当前完整穿戴条件未核准')

def feature_loot_decision(item, config, inventory_counts, learned_skills, attributes, player_job, player_sex):
    '''Hard restrictions precede both name and category whitelists.'''

    limit = config.get('item_limits', {}).get(str(item.get('id')), 0)
    if limit:
        count = item.get('count')
        current = inventory_counts.get(item.get('id'), 0) if isinstance(inventory_counts, dict) else None
        if type(count) is not int or count <= 0 or item.get('count_verified') is not True or type(current) is not int or current < 0:
            return (False, '该物品库存或整堆数量未确认')
        if current + count > limit:
            return (False, '该物品整堆拾取会超过独立上限')
    if item.get('kind') == 'skill_book' and config.get('only_useful_skill_books'):
        skill, job, book_level = item.get('skill_book_skill_id'), item.get('skill_book_job'), item.get('skill_book_level')
        if type(skill) is not int or job != player_job or not isinstance(learned_skills, dict):
            return (False, '技能书用途或当前技能未确认')
        current = learned_skills.get(skill, 0)
        if type(current) is int and type(book_level) is int:
            if 1 <= book_level:
                if not book_level <= 20:
                    return (False, '技能书授予等级未确认')
                    return (False, '技能书授予等级未确认')
        eligible = item.get('skill_book_eligible_levels')
        if item.get('skill_book_progression_verified') is True:
            if isinstance(eligible, list):
                if any((type(level) is not int for level in eligible)):
                    return (False, '技能书原版升级规则未确认')
            if current not in eligible:
                return (False, '该技能书不适用于当前已学等级')
        if current >= book_level:
            return (False, '该技能书不能提升当前技能')
    if item.get('kind') == 'equipment':
        if config.get('only_currently_wearable'):
            usable, reason = wearable_decision(item, player_job, player_sex, attributes)
            if not usable:
                return False, reason
        needs_affix = config.get('min_affix_count', 0) or config.get('affix_requirements')
        if needs_affix:
            if item.get('affixes_verified') is not True:
                return (False, '地面装备词缀未确认')
            count = item.get('affix_count')
            if type(count) is int:
                if 0 <= count:
                    if not count <= 6:
                        return (False, '装备词缀条数未确认')
                        return (False, '装备词缀条数未确认')
            if count < config.get('min_affix_count', 0):
                return (False, '装备词缀条数不足')
            records = item.get('affixes')
            if isinstance(records, list):
                if any((not isinstance(r, dict) for r in records)):
                    return (False, '装备词缀数值未确认')
            for condition in config.get('affix_requirements', []):
                record = next((r for r in records if r.get('type') == condition['type']), None)
                if not record:
                    return (False, '缺少指定词缀')
                low, high = record.get('low'), record.get('high')
                if type(low) is not int or type(high) is not int:
                    return (False, '词缀数值未确认')
                if low < condition['min_value'] or high > condition['max_value']:
                    return (False, '词缀数值未达条件')
        potentials = config.get('potential_ids', [])
        if potentials:
            if item.get('potential_verified') is not True or item.get('potential_id') not in potentials:
                return (False, '潜能未确认或不在保留名单')
        identification = config.get('identification_filter', 'any')
        if identification != 'any':
            if item.get('identified_verified') is not True:
                return (False, '鉴定状态未确认')
            if item.get('identified') is not (identification == 'identified'):
                return (False, '鉴定状态不符')
    return (True, '')

class Earnings:
    '''Observed changes only; explicit GM actions are counted separately.'''

    def __init__(self):
        self.reset(None, 0.0)

    def reset(self, world, now):
        self.elapsed, self.started = 0.0, float(now)
        self.previous = self._stats(world)
        self.exp = self.gold = self.bound_gold = 0
        self.gold_spent = self.bound_gold_spent = 0
        self.excluded = {'exp': 0, 'gold': 0, 'bound_gold': 0}
        self.unverified_exp_transitions, self.items = 0, {}

    @staticmethod
    def _stats(world):
        if not isinstance(world, dict):
            return {}
        source = world.get('stats') or world.get('player_attributes') or world
        return {key: source[key] for key in ('level', 'exp', 'max_exp', 'gold', 'bound_gold') if type(source.get(key)) is int if source[key] >= 0}

    def observe(self, world, now, excluded=False):
        stats = self._stats(world)
        self.previous, old = stats, self.previous
        self.elapsed = max(0.0, float(now) - self.started)
        for key in ('gold', 'bound_gold'):
            if key not in stats:
                continue
            if key in old:
                change = stats[key] - old[key]
                if excluded:
                    self.excluded[key] += change
                elif change >= 0:
                    setattr(self, key, getattr(self, key) + change)
                else:
                    setattr(self, key + '_spent', getattr(self, key + '_spent') - change)
        if 'exp' not in stats or 'exp' not in old:
            return
        change = None
        if stats.get('level') == old.get('level'):
            change = stats['exp'] - old['exp']
        elif stats.get('level') == old.get('level', -10) + 1 and 'max_exp' in old:
            change = old['max_exp'] - old['exp'] + stats['exp']
        else:
            self.unverified_exp_transitions += 1
        if change is not None:
            if excluded:
                self.excluded['exp'] += change
                return
            if change >= 0:
                self.exp += change
                return
            self.unverified_exp_transitions += 1

    def pickup(self, item, counts_before, counts_after):
        if not isinstance(item, dict):
            return
        item_id = item.get('id')
        if type(item_id) is not int or item.get('kind') == 'gold':
            return
        old, new = (counts_before or {}).get(item_id), (counts_after or {}).get(item_id)
        if type(old) is int and type(new) is int and new > old:
            amount = new - old
        elif item.get('count_verified') is True and type(item.get('count')) is int:
            amount = item['count']
        else:
            return
        row = self.items.setdefault(str(item_id), {'id': item_id, 'name': item.get('name', str(item_id)), 'count': 0})
        row['count'] += amount

    def snapshot(self):
        return {'elapsed_seconds': round(self.elapsed, 2), 'exp_gained': self.exp, 'gold_gained': self.gold, 'bound_gold_gained': self.bound_gold, 'gold_spent': self.gold_spent, 'bound_gold_spent': self.bound_gold_spent, 'gm_changes_excluded': dict(self.excluded), 'items': deepcopy(list(self.items.values())), 'unverified_exp_transitions': self.unverified_exp_transitions}


def stop_reason(config, world, elapsed, picked, killed, earnings):
    if config.get('stop_after_seconds') and elapsed >= config['stop_after_seconds']:
        return '已达到挂机时长目标。'
    level = Earnings._stats(world).get('level')
    if config.get('stop_at_level') and type(level) is int and level >= config['stop_at_level']:
        return '已达到角色等级目标。'
    if config.get('stop_after_pickups') and picked >= config['stop_after_pickups']:
        return '已达到拾取次数目标。'
    if config.get('stop_after_kills') and killed >= config['stop_after_kills']:
        return '已达到确认击杀目标。'
    targets = {key: value for key, value in config.get('stop_item_counts', {}).items() if value}
    if targets:
        if all((earnings.items.get(key, {}).get('count', 0) >= value for key, value in targets.items())):
            return '已达到指定物品取得数量目标。'
    return ''

def store_plan(inventory, config):
    '''Only fully selected and verified unprotected bag rows enter the plan.'''

    if not isinstance(inventory, list):
        return []
    keep = {int(key): value for key, value in config.get('store_keep_counts', {}).items()}
    plan = []
    for item in inventory:
        explicit = item.get('id') in config.get('store_item_ids', [])
        if item.get('locked_verified') is True and not item.get('locked'):
            if item.get('count_verified') is not True or item.get('equipped') is True:
                continue
            task_known = item.get('task_item_verified') is True
            if task_known and item.get('task_item'):
                if not config.get('allow_task_items'):
                    continue
            if not task_known and not explicit:
                continue
            if not name_matches(item.get('name', ''), config.get('whitelist', [])):
                if item.get('type') in config.get('whitelist_types', []):
                    continue
            if not explicit and item.get('type') not in config.get('store_types', []) and not name_matches(item.get('name', ''), config.get('store_names', [])):
                continue
            count, item_id = item.get('count'), item.get('id')
            if type(count) is int and not count <= 0:
                if type(item_id) is not int:
                    continue
            reserved = min(keep.get(item_id, 0), count)
            keep[item_id] = keep.get(item_id, 0) - reserved
            quantity = count - reserved
            if quantity:
                if quantity != count and item.get('partial_move_verified') is not True:
                    continue
            if isinstance(item.get('raw_item_snapshot'), str):
                if type(item.get('tag')) is not int:
                    continue
            plan.append({'tag': item['tag'], 'item_id': item_id, 'quantity': quantity, 'expected_count': count, 'expected_item': item['raw_item_snapshot'], 'bag_index': item.get('bag_index')})
        continue
    return plan

