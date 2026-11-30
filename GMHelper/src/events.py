'''Verified 3.11.01 world-event descriptions; no process access or activation.

The current package defines two handlers but does not register either one.
The running ordinary-singleplayer world was independently read back with an
empty handler table and no schedules. Keep this catalog descriptive and fail
closed until an actual event registration path is implemented and verified.
'''

from __future__ import annotations
from copy import deepcopy
GAME_VERSION = '3.11.01'
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
CAPABILITY_SUPPORTED = False
EVENT_DESCRIPTION = '原版世界活动调试入口；本包未注册活动处理函数，发送活动 ID 不会激活。'
UNREGISTERED_REASON = '当前版本未注册世界活动，激活指令不会启动该活动。'
_EVENTS = {'id': 1, 'name': '邪恶圣诞老人', 'description': '脚本计划在指定地图随机生成邪恶圣诞老人；全世界已有数量达到 4 只时不再补充。', 'status': '脚本定义未注册', 'supported': False, 'reason': UNREGISTERED_REASON, 'durationSeconds': None, 'plannedSchedule': '普通单机脚本计划每 20 分钟检查一次；当前未启用。', 'monsterId': 149, 'monsterLimit': 4, 'maps': [{'id': 1, 'name': '练功房'}, {'id': 2, 'name': '兽人古墓一层'}, {'id': 4, 'name': '矿窑'}, {'id': 7, 'name': '连接通道'}, {'id': 8, 'name': '蛮荒之地'}, {'id': 12, 'name': '赤月峡谷'}, {'id': 22, 'name': '魔龙山'}, {'id': 30, 'name': '堕落废墟'}, {'id': 38, 'name': '死亡深渊'}, {'id': 55, 'name': '死亡矿区'}], 'scriptPath': 'server/world/world_event_1.bjt'}, {'id': 2, 'name': '双倍经验爆率', 'description': '脚本计划广播双倍活动并设置 2 小时的世界经验、掉落加成；当前普通单机结算不会使用这些世界加成。', 'status': '脚本定义未注册', 'supported': False, 'reason': UNREGISTERED_REASON + '该活动脚本设置的世界经验和掉落加成在当前普通单机结算中被跳过。', 'durationSeconds': 7200, 'plannedSchedule': '脚本公告每天 20:00 开始；当前未注册且普通单机下不会排入日程。', 'worldwide': True, 'maps': [], 'scriptPath': 'server/world/world_event_2.bjt'}

def catalog_events(game_mode: int=1) -> list[dict]:
    '''Return independent display records, including precise disabled reasons.'''

    if type(game_mode) is not int or game_mode not in (1, 2):
        raise ValueError('未知游戏模式，无法核准世界活动')
    records = deepcopy(_EVENTS)
    for record in records:
        record['gameMode'] = game_mode
        if game_mode != 1:
            record['status'] = '该模式尚未核准'
            record['reason'] = '助手尚未核准该服务器模式下的活动注册和触发行为。'
    return list(records)

def get_event(event_id: int, game_mode: int=1) -> dict:
    if type(event_id) is not int:
        raise ValueError('活动编号必须是整数')
    for record in catalog_events(game_mode):
        if not record['id'] == event_id:
            continue
        return record
    raise ValueError('该编号没有当前版本可核准的世界活动定义')

def require_supported_event(event_id: int, game_mode: int=1) -> int:
    '''Reject ineffective activation before any caller sends a game request.'''

    record = get_event(event_id, game_mode)
    if not record['supported']:
        raise ValueError(record['reason'])
    return record['id']

def event_capability(game_mode: int=1) -> dict:
    return {'schemaVersion': 1, 'gameVersion': GAME_VERSION, 'supported': CAPABILITY_SUPPORTED, 'description': EVENT_DESCRIPTION, 'reason': UNREGISTERED_REASON if game_mode == 1 else '该服务器模式下的活动尚未核准。', 'registeredIds': [] if game_mode == 1 else None, 'scheduleCount': 0 if game_mode == 1 else None, 'evidence': 'current-package-startup-and-readonly-live-registry' if game_mode == 1 else 'unverified-server-mode', 'events': catalog_events(game_mode)}

