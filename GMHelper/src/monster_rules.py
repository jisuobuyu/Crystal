'''Current native ranked-monster restrictions, independent of UI controls.'''

NO_AFFIX_MONSTERS = {14: '神兽', 29: '变异骷髅', 62: '上古神兽', 82: '圣兽'}

def affix_spawn_plan(monster_id, kind, affixes_only, pool_count=None):
    if type(affixes_only) is not bool:
        raise ValueError('词条怪开关必须为布尔值')
    if type(kind) is not int or kind not in (0, 1, 2):
        raise ValueError('请选择普通、精英或首领怪物')
    if not affixes_only:
        return {'operation': 5 if kind == 0 else 7 + kind, 'affixes_only': False, 'requested_affixes': None}
    if kind == 0:
        raise ValueError('只生成词条怪时，请选择精英或首领')
    if monster_id in NO_AFFIX_MONSTERS:
        raise ValueError(f'{NO_AFFIX_MONSTERS[monster_id]}属于原版特殊召唤兽，不能生成词条怪；请换一种怪物')
    if type(pool_count) is int:
        if not 1 <= pool_count <= 4096:
            raise ValueError('当前怪物词条表尚未确认，未发送生成请求')
    return {'operation': 7 + kind, 'affixes_only': True,
            'requested_affixes': (1, 2) if kind == 1 else (3, 4)}
