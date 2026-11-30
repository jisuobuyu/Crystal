'''Named current-version items; actual use and buff settlement stay native.'''

FIREWORKS = {'id': 1665, 'name': '五彩礼花', 'effect': '经验加成，持续1小时'}, {'id': 1679, 'name': '高级五彩礼花', 'effect': '经验加成，持续1小时'}, {'id': 1676, 'name': '炫紫礼花', 'effect': '爆率加成，持续1小时'}, {'id': 1688, 'name': '高级炫紫礼花', 'effect': '爆率加成，持续1小时'}, {'id': 1677, 'name': '魔法礼花', 'effect': '魔法装备加成，持续1小时'}

def fireworks_catalog(items):
    '''Only expose a preset if both its current ID and name were verified.'''

    current = {row['id']: row for row in items}
    return [{**current[preset['id']], **preset} for preset in FIREWORKS if current.get(preset['id'], {}).get('name') == preset['name']]

