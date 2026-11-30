"""Current 3.11.01 equipment affix schema and read-only identity snapshots.

No process is opened and no memory is written here. Native edit callers must
retain the backend's executable, actor, GM and request-thread gates, then repeat
the returned selector/context checks immediately before committing a change.
Schema is extracted from the installed common/itemaffix.bjt, never old source.
"""

from __future__ import annotations
import copy
import hashlib
import json
import struct
from game_services import _decode
from game_world import decode_quality
SERVER_SHA256 = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
CLIENT_SHA256 = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
EQUIPMENT_TYPES = frozenset((2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17))
MAX_STARS = 6
MAX_CONTEXT_RECORDS = 96
CONTEXT_TOTAL_KEY = 1
CONTEXT_ACTIVE_KEY = 21
SLOT_KEYS = tuple(range(2, 8))
SCHEMA_SCRIPT_SHA256 = 'e7228ada3174ea2eca3856ca4cc37cc0552834a38016120756ec1807bf192184'
AFFIX_DEFINITIONS = json.loads('[\n{"id":1,"type":9,"type_name":"ItemAffixEffAttackPoison","poses":[3,5,16],"range":true,"rate":10,"prefix":true,"format":"一定几率产生{vallow}-{valhigh}点毒素伤害，持续{dura}秒","name":"一定几率产生-点毒素伤害，持续秒","min":1,"max":16,"bounds":[{"index":0,"low":1,"high":3,"dura":6,"grade":0,"name":"腐败"},{"index":1,"low":2,"high":4,"dura":6,"grade":1,"name":"腐烂"},{"index":2,"low":3,"high":5,"dura":6,"grade":3,"name":"腐蚀"},{"index":3,"low":6,"high":12,"dura":6,"grade":6,"name":"剧毒"},{"index":4,"low":8,"high":16,"dura":6,"grade":7,"name":"瘟疫"}]},\n{"id":2,"type":10,"type_name":"ItemAffixEffNormalAttackEnhance","poses":[9],"range":true,"rate":80,"prefix":false,"format":"普攻伤害增加 {vallow}%%-{valhigh}%%","name":"普攻伤害增加 ","min":2,"max":22,"bounds":[{"index":0,"low":2,"high":5,"dura":0,"grade":0,"name":"锯齿"},{"index":1,"low":3,"high":7,"dura":0,"grade":1,"name":"致命"},{"index":2,"low":5,"high":9,"dura":0,"grade":2,"name":"恶毒"},{"index":3,"low":7,"high":12,"dura":0,"grade":3,"name":"残酷"},{"index":4,"low":9,"high":14,"dura":0,"grade":4,"name":"稳重"},{"index":5,"low":9,"high":16,"dura":0,"grade":5,"name":"野蛮"},{"index":6,"low":9,"high":18,"dura":0,"grade":4,"name":"绝情"},{"index":7,"low":9,"high":20,"dura":0,"grade":5,"name":"凶暴"},{"index":8,"low":10,"high":22,"dura":0,"grade":7,"name":"残忍"}]},\n{"id":3,"type":10,"type_name":"ItemAffixEffNormalAttackEnhance","poses":[6],"range":true,"rate":80,"prefix":false,"format":"普攻伤害增加 {vallow}%%-{valhigh}%%","name":"普攻伤害增加 ","min":2,"max":6,"bounds":[{"index":0,"low":2,"high":5,"dura":0,"grade":0,"name":"锯齿"},{"index":1,"low":3,"high":6,"dura":0,"grade":1,"name":"致命"}]},\n{"id":4,"type":11,"type_name":"ItemAffixEffNormalDefenceEnhance","poses":[2],"range":true,"rate":60,"prefix":false,"format":"防御强化增加 {vallow}%%-{valhigh}%%","name":"防御强化增加 ","min":2,"max":16,"bounds":[{"index":0,"low":2,"high":5,"dura":0,"grade":0,"name":"结实"},{"index":1,"low":3,"high":6,"dura":0,"grade":2,"name":"强壮"},{"index":2,"low":4,"high":8,"dura":0,"grade":3,"name":"光荣"},{"index":3,"low":5,"high":10,"dura":0,"grade":4,"name":"祝福"},{"index":4,"low":6,"high":12,"dura":0,"grade":5,"name":"崇高"},{"index":5,"low":7,"high":14,"dura":0,"grade":6,"name":"神圣"},{"index":6,"low":8,"high":16,"dura":0,"grade":7,"name":"神"}]},\n{"id":5,"type":11,"type_name":"ItemAffixEffNormalDefenceEnhance","poses":[7,14,15],"range":true,"rate":60,"prefix":false,"format":"防御强化增加 {vallow}%%-{valhigh}%%","name":"防御强化增加 ","min":1,"max":10,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":0,"name":"结实"},{"index":1,"low":2,"high":6,"dura":0,"grade":2,"name":"强壮"},{"index":2,"low":3,"high":10,"dura":0,"grade":6,"name":"神"}]},\n{"id":6,"type":12,"type_name":"ItemAffixEffAddAllMagicIce","poses":[4],"range":false,"rate":100,"prefix":true,"format":"水系技能等级增加 {val}","name":"水系技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"寒冷"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"冷冻"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":7,"type":13,"type_name":"ItemAffixEffDamageToMagic","poses":[9,3],"range":false,"rate":100,"prefix":false,"format":"{val}%% 伤害恢复至法力","name":"伤害恢复至法力","min":4,"max":12,"bounds":[{"index":0,"low":4,"high":12,"dura":0,"grade":3,"name":"奸诈"}]},\n{"id":8,"type":14,"type_name":"ItemAffixEffKillGetMagic","poses":[9,5],"range":true,"rate":100,"prefix":true,"format":"杀死怪物后取得 {vallow}-{valhigh} 点法力","name":"杀死怪物后取得 - 点法力","min":1,"max":10,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":3,"name":"成功"},{"index":1,"low":3,"high":10,"dura":0,"grade":6,"name":"优胜"}]},\n{"id":9,"type":15,"type_name":"ItemAffixEffAddAllMagicFire","poses":[4],"range":false,"rate":100,"prefix":true,"format":"火系技能等级增加 {val}","name":"火系技能等级增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":4,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":10,"type":18,"type_name":"ItemAffixEffAddAllMagicThunder","poses":[4],"range":false,"rate":100,"prefix":true,"format":"雷系技能等级增加 {val}","name":"雷系技能等级增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"电光"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"刺目"},{"index":2,"low":3,"high":4,"dura":0,"grade":7,"name":"巨雷"}]},\n{"id":11,"type":17,"type_name":"ItemAffixEffAddAllMagicDark","poses":[4],"range":false,"rate":100,"prefix":true,"format":"暗系技能等级增加 {val}","name":"暗系技能等级增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"阴霾"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"阴暗"},{"index":2,"low":3,"high":4,"dura":0,"grade":7,"name":"阴森"}]},\n{"id":12,"type":16,"type_name":"ItemAffixEffAddAllMagicBright","poses":[4],"range":false,"rate":100,"prefix":true,"format":"圣系技能等级增加 {val}","name":"圣系技能等级增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"光亮"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"闪耀"},{"index":2,"low":3,"high":4,"dura":0,"grade":7,"name":"光辉"}]},\n{"id":13,"type":19,"type_name":"ItemAffixEffAttackSpeed","poses":[9],"range":false,"rate":100,"prefix":true,"format":"攻击速度增加 {val}","name":"攻击速度增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"轻盈"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"轻舞"},{"index":2,"low":3,"high":4,"dura":0,"grade":7,"name":"飞扬"}]},\n{"id":14,"type":20,"type_name":"ItemAffixEffSuckHealth","poses":[3],"range":true,"rate":65,"prefix":false,"format":"一定几率窃取 {vallow}%%-{valhigh}%% 攻击伤害至生命","name":"一定几率窃取 - 攻击伤害至生命","min":2,"max":12,"bounds":[{"index":0,"low":2,"high":8,"dura":0,"grade":2,"name":"偷取"},{"index":1,"low":4,"high":10,"dura":0,"grade":5,"name":"窃取"},{"index":2,"low":6,"high":12,"dura":0,"grade":7,"name":"生命"}]},\n{"id":15,"type":23,"type_name":"ItemAffixEffAddMagicIceRoar","poses":[4],"range":false,"rate":100,"prefix":true,"format":"冰咆哮技能等级增加 {val}","name":"冰咆哮技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"寒冷"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"冷冻"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":16,"type":24,"type_name":"ItemAffixEffAddMagicIcePalm","poses":[4],"range":false,"rate":100,"prefix":true,"format":"寒冰掌技能等级增加 {val}","name":"寒冰掌技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"寒冷"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"冷冻"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":17,"type":25,"type_name":"ItemAffixEffAddMagicIceThrust","poses":[4],"range":false,"rate":100,"prefix":true,"format":"冰焰术技能等级增加 {val}","name":"冰焰术技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":5,"name":"寒冷"},{"index":1,"low":2,"high":2,"dura":0,"grade":6,"name":"冷冻"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":18,"type":26,"type_name":"ItemAffixEffAddMagicLieHuo","poses":[4],"range":false,"rate":100,"prefix":true,"format":"烈火剑法技能等级增加 {val}","name":"烈火剑法技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":19,"type":27,"type_name":"ItemAffixEffAddMagicSLieHuo","poses":[4],"range":false,"rate":100,"prefix":true,"format":"炙炎剑法技能等级增加 {val}","name":"炙炎剑法技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":4,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":20,"type":28,"type_name":"ItemAffixEffAddMagicFireBall","poses":[4],"range":false,"rate":100,"prefix":true,"format":"火球术技能等级增加 {val}","name":"火球术技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":21,"type":29,"type_name":"ItemAffixEffAddMagicLFireBall","poses":[4],"range":false,"rate":100,"prefix":true,"format":"大火球技能等级增加 {val}","name":"大火球技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":22,"type":30,"type_name":"ItemAffixEffAddMagicBurstFire","poses":[4],"range":false,"rate":100,"prefix":true,"format":"爆裂火焰技能等级增加 {val}","name":"爆裂火焰技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":23,"type":31,"type_name":"ItemAffixEffAddMagicFireWall","poses":[4],"range":false,"rate":100,"prefix":true,"format":"火墙技能等级增加 {val}","name":"火墙技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":24,"type":32,"type_name":"ItemAffixEffAddMagicSkyFire","poses":[4],"range":false,"rate":100,"prefix":true,"format":"灭天火技能等级增加 {val}","name":"灭天火技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":4,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":25,"type":33,"type_name":"ItemAffixEffAddMagicFireShower","poses":[4],"range":false,"rate":100,"prefix":true,"format":"火流星技能等级增加 {val}","name":"火流星技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":5,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":6,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":26,"type":34,"type_name":"ItemAffixEffAddMagicDragonBluster","poses":[4],"range":false,"rate":100,"prefix":true,"format":"火龙气焰技能等级增加 {val}","name":"火龙气焰技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":5,"name":"温暖"},{"index":1,"low":2,"high":2,"dura":0,"grade":6,"name":"炎热"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":27,"type":35,"type_name":"ItemAffixEffAddMagicThunder","poses":[4],"range":false,"rate":100,"prefix":true,"format":"雷电术技能等级增加 {val}","name":"雷电术技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"电光"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"刺目"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"巨雷"}]},\n{"id":28,"type":36,"type_name":"ItemAffixEffAddMagicPoison","poses":[4],"range":false,"rate":100,"prefix":true,"format":"施毒术技能等级增加 {val}","name":"施毒术技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"阴霾"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"阴暗"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"阴森"}]},\n{"id":29,"type":37,"type_name":"ItemAffixEffAddMagicBigPoison","poses":[4],"range":false,"rate":100,"prefix":true,"format":"索命毒雾技能等级增加 {val}","name":"索命毒雾技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":5,"name":"阴霾"},{"index":1,"low":2,"high":2,"dura":0,"grade":6,"name":"阴暗"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"阴森"}]},\n{"id":30,"type":38,"type_name":"ItemAffixEffAddMagicHellThunder","poses":[4],"range":false,"rate":100,"prefix":true,"format":"地狱雷光技能等级增加 {val}","name":"地狱雷光技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"寒冷"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"冷冻"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":31,"type":39,"type_name":"ItemAffixEffAddMagicFireCharm","poses":[4],"range":false,"rate":100,"prefix":true,"format":"灵魂火符技能等级增加 {val}","name":"灵魂火符技能等级增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":3,"name":"光亮"},{"index":1,"low":2,"high":2,"dura":0,"grade":5,"name":"闪耀"},{"index":2,"low":3,"high":3,"dura":0,"grade":7,"name":"光辉"}]},\n{"id":32,"type":40,"type_name":"ItemAffixEffMagicDrop","poses":[5,7],"range":false,"rate":80,"prefix":true,"format":"魔法掉落增加 {val}","name":"魔法掉落增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":3,"dura":0,"grade":2,"name":"得体"},{"index":1,"low":2,"high":4,"dura":0,"grade":5,"name":"偶然"}]},\n{"id":33,"type":41,"type_name":"ItemAffixEffMagicAttackEnhance","poses":[9],"range":true,"rate":75,"prefix":false,"format":"魔法攻击伤害增加 {vallow}%%-{valhigh}%%","name":"魔法攻击伤害增加 ","min":2,"max":22,"bounds":[{"index":0,"low":2,"high":5,"dura":0,"grade":0,"name":"锯齿"},{"index":1,"low":3,"high":7,"dura":0,"grade":1,"name":"致命"},{"index":2,"low":5,"high":9,"dura":0,"grade":2,"name":"恶毒"},{"index":3,"low":7,"high":12,"dura":0,"grade":3,"name":"残酷"},{"index":4,"low":9,"high":14,"dura":0,"grade":4,"name":"稳重"},{"index":5,"low":9,"high":16,"dura":0,"grade":5,"name":"野蛮"},{"index":6,"low":9,"high":18,"dura":0,"grade":4,"name":"绝情"},{"index":7,"low":9,"high":20,"dura":0,"grade":5,"name":"凶暴"},{"index":8,"low":10,"high":22,"dura":0,"grade":7,"name":"残忍"}]},\n{"id":34,"type":41,"type_name":"ItemAffixEffMagicAttackEnhance","poses":[6],"range":true,"rate":60,"prefix":false,"format":"魔法攻击伤害增加 {vallow}%%-{valhigh}%%","name":"魔法攻击伤害增加 ","min":2,"max":6,"bounds":[{"index":0,"low":2,"high":5,"dura":0,"grade":0,"name":"锯齿"},{"index":1,"low":3,"high":6,"dura":0,"grade":4,"name":"致命"}]},\n{"id":35,"type":42,"type_name":"ItemAffixEffSpiritAttackEnhance","poses":[9],"range":true,"rate":75,"prefix":false,"format":"精神力攻击伤害增加 {vallow}%%-{valhigh}%%","name":"精神力攻击伤害增加 ","min":2,"max":22,"bounds":[{"index":0,"low":2,"high":5,"dura":0,"grade":0,"name":"锯齿"},{"index":1,"low":3,"high":7,"dura":0,"grade":1,"name":"致命"},{"index":2,"low":5,"high":9,"dura":0,"grade":2,"name":"恶毒"},{"index":3,"low":7,"high":12,"dura":0,"grade":3,"name":"残酷"},{"index":4,"low":9,"high":14,"dura":0,"grade":4,"name":"稳重"},{"index":5,"low":9,"high":16,"dura":0,"grade":5,"name":"野蛮"},{"index":6,"low":9,"high":18,"dura":0,"grade":4,"name":"绝情"},{"index":7,"low":9,"high":20,"dura":0,"grade":5,"name":"凶暴"},{"index":8,"low":10,"high":22,"dura":0,"grade":7,"name":"残忍"}]},\n{"id":36,"type":42,"type_name":"ItemAffixEffSpiritAttackEnhance","poses":[6],"range":true,"rate":60,"prefix":false,"format":"精神力攻击伤害增加 {vallow}%%-{valhigh}%%","name":"精神力攻击伤害增加 ","min":2,"max":6,"bounds":[{"index":0,"low":2,"high":5,"dura":0,"grade":0,"name":"锯齿"},{"index":1,"low":3,"high":6,"dura":0,"grade":4,"name":"致命"}]},\n{"id":37,"type":43,"type_name":"ItemAffixEffLucky","poses":[3],"range":false,"rate":80,"prefix":true,"format":"幸运增加 {val}","name":"幸运增加","min":1,"max":3,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":2,"name":"手气"},{"index":1,"low":1,"high":2,"dura":0,"grade":2,"name":"运气"},{"index":2,"low":2,"high":3,"dura":0,"grade":5,"name":"幸运"}]},\n{"id":38,"type":44,"type_name":"ItemAffixEffCriticalAttack","poses":[16],"range":true,"rate":100,"prefix":false,"format":"暴击概率增加 {vallow}%%-{valhigh}%%","name":"暴击概率增加 ","min":1,"max":8,"bounds":[{"index":0,"low":1,"high":2,"dura":0,"grade":1,"name":"镍"},{"index":1,"low":2,"high":3,"dura":0,"grade":2,"name":"锡"},{"index":2,"low":3,"high":4,"dura":0,"grade":3,"name":"银"},{"index":3,"low":3,"high":6,"dura":0,"grade":5,"name":"钛"},{"index":4,"low":4,"high":8,"dura":0,"grade":6,"name":"铂"}]},\n{"id":39,"type":45,"type_name":"ItemAffixEffCriticalLimit","poses":[16],"range":true,"rate":100,"prefix":false,"format":"暴击上限增加 {vallow}%%-{valhigh}%%","name":"暴击上限增加 ","min":1,"max":8,"bounds":[{"index":0,"low":1,"high":4,"dura":0,"grade":1,"name":"愤怒"},{"index":1,"low":2,"high":6,"dura":0,"grade":4,"name":"怒气"},{"index":2,"low":3,"high":8,"dura":0,"grade":6,"name":"狂怒"}]},\n{"id":40,"type":46,"type_name":"ItemAffixEffAddMagicIceRoarDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"冰咆哮技能伤害增加 {vallow}%%-{valhigh}%%","name":"冰咆哮技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"寒冷"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"冷冻"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":41,"type":47,"type_name":"ItemAffixEffAddMagicIcePalmDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"寒冰掌技能伤害增加 {vallow}%%-{valhigh}%%","name":"寒冰掌技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"寒冷"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"冷冻"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":42,"type":48,"type_name":"ItemAffixEffAddMagicIceThrustDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"冰焰术技能伤害增加 {vallow}%%-{valhigh}%%","name":"冰焰术技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":5,"name":"寒冷"},{"index":1,"low":5,"high":15,"dura":0,"grade":6,"name":"冷冻"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"冰河"}]},\n{"id":43,"type":49,"type_name":"ItemAffixEffAddMagicLieHuoDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"烈火剑法技能伤害增加 {vallow}%%-{valhigh}%%","name":"烈火剑法技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":44,"type":50,"type_name":"ItemAffixEffAddMagicSLieHuoDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"炙炎剑法技能伤害增加 {vallow}%%-{valhigh}%%","name":"炙炎剑法技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":4,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":45,"type":51,"type_name":"ItemAffixEffAddMagicFireBallDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"火球术技能伤害增加 {vallow}%%-{valhigh}%%","name":"火球术技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":46,"type":52,"type_name":"ItemAffixEffAddMagicLFireBallDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"大火球技能伤害增加 {vallow}%%-{valhigh}%%","name":"大火球技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":47,"type":53,"type_name":"ItemAffixEffAddMagicBurstFireDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"爆裂火焰技能伤害增加 {vallow}%%-{valhigh}%%","name":"爆裂火焰技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":48,"type":54,"type_name":"ItemAffixEffAddMagicFireWallDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"火墙技能伤害增加 {vallow}%%-{valhigh}%%","name":"火墙技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":49,"type":55,"type_name":"ItemAffixEffAddMagicSkyFireDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"灭天火技能伤害增加 {vallow}%%-{valhigh}%%","name":"灭天火技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":4,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":50,"type":56,"type_name":"ItemAffixEffAddMagicFireShowerDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"火流星技能伤害增加 {vallow}%%-{valhigh}%%","name":"火流星技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":5,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":6,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":51,"type":57,"type_name":"ItemAffixEffAddMagicDragonBlusterDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"火龙气焰技能伤害增加 {vallow}%%-{valhigh}%%","name":"火龙气焰技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":5,"name":"温暖"},{"index":1,"low":5,"high":15,"dura":0,"grade":6,"name":"炎热"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"炙热"}]},\n{"id":52,"type":58,"type_name":"ItemAffixEffAddMagicThunderDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"雷电术技能伤害增加 {vallow}%%-{valhigh}%%","name":"雷电术技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"电光"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"刺目"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"巨雷"}]},\n{"id":53,"type":59,"type_name":"ItemAffixEffAddMagicPoisonDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"施毒术技能伤害增加 {vallow}%%-{valhigh}%%","name":"施毒术技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"阴霾"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"阴暗"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"阴森"}]},\n{"id":54,"type":60,"type_name":"ItemAffixEffAddMagicBigPoisonDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"索命毒雾技能伤害增加 {vallow}%%-{valhigh}%%","name":"索命毒雾技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":5,"name":"阴霾"},{"index":1,"low":5,"high":15,"dura":0,"grade":6,"name":"阴暗"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"阴森"}]},\n{"id":55,"type":61,"type_name":"ItemAffixEffAddMagicHellThunderDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"地狱雷光技能伤害增加 {vallow}%%-{valhigh}%%","name":"地狱雷光技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"光亮"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"闪耀"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"光辉"}]},\n{"id":56,"type":62,"type_name":"ItemAffixEffAddMagicFireCharmDam","poses":[4],"range":true,"rate":100,"prefix":false,"format":"灵魂火符技能伤害增加 {vallow}%%-{valhigh}%%","name":"灵魂火符技能伤害增加 ","min":1,"max":20,"bounds":[{"index":0,"low":1,"high":10,"dura":0,"grade":3,"name":"光亮"},{"index":1,"low":5,"high":15,"dura":0,"grade":5,"name":"闪耀"},{"index":2,"low":10,"high":20,"dura":0,"grade":7,"name":"光辉"}]},\n{"id":57,"type":63,"type_name":"ItemAffixEffAddExpr","poses":[5],"range":true,"rate":100,"prefix":false,"format":"消灭怪物后经验上升 {vallow}%%-{valhigh}%%","name":"消灭怪物后经验上升 ","min":5,"max":10,"bounds":[{"index":0,"low":5,"high":8,"dura":0,"grade":3,"name":"成长"},{"index":1,"low":6,"high":9,"dura":0,"grade":5,"name":"成熟"},{"index":2,"low":7,"high":10,"dura":0,"grade":7,"name":"独立"}]},\n{"id":58,"type":64,"type_name":"ItemAffixEffMagicHide","poses":[3],"range":false,"rate":100,"prefix":false,"format":"魔法躲避增加 {val}%%","name":"魔法躲避增加","min":1,"max":9,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":3,"name":"施法者"},{"index":1,"low":3,"high":7,"dura":0,"grade":5,"name":"术士"},{"index":2,"low":5,"high":9,"dura":0,"grade":7,"name":"大魔法师"}]},\n{"id":59,"type":65,"type_name":"ItemAffixEffPoisonHide","poses":[5],"range":false,"rate":100,"prefix":false,"format":"毒物躲避增加 {val}%%","name":"毒物躲避增加","min":1,"max":9,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":3,"name":"施法者"},{"index":1,"low":3,"high":7,"dura":0,"grade":5,"name":"术士"},{"index":2,"low":5,"high":9,"dura":0,"grade":7,"name":"大魔法师"}]},\n{"id":60,"type":66,"type_name":"ItemAffixEffPoisonRecovery","poses":[5,2],"range":false,"rate":100,"prefix":false,"format":"中毒恢复增加 {val}%%","name":"中毒恢复增加","min":10,"max":20,"bounds":[{"index":0,"low":10,"high":15,"dura":0,"grade":3,"name":"恢复"},{"index":1,"low":12,"high":17,"dura":0,"grade":5,"name":"抵抗"},{"index":2,"low":14,"high":20,"dura":0,"grade":7,"name":"免疫"}]},\n{"id":61,"type":67,"type_name":"ItemAffixEffStoneHide","poses":[5],"range":false,"rate":100,"prefix":false,"format":"石化躲避增加 {val}%%","name":"石化躲避增加","min":1,"max":9,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":3,"name":"施法者"},{"index":1,"low":3,"high":7,"dura":0,"grade":5,"name":"术士"},{"index":2,"low":5,"high":9,"dura":0,"grade":7,"name":"大魔法师"}]},\n{"id":62,"type":68,"type_name":"ItemAffixEffStoneRecovery","poses":[5,2],"range":false,"rate":100,"prefix":false,"format":"石化恢复增加 {val}%%","name":"石化恢复增加","min":10,"max":20,"bounds":[{"index":0,"low":10,"high":15,"dura":0,"grade":3,"name":"恢复"},{"index":1,"low":12,"high":17,"dura":0,"grade":5,"name":"抵抗"},{"index":2,"low":14,"high":20,"dura":0,"grade":7,"name":"免疫"}]},\n{"id":63,"type":69,"type_name":"ItemAffixEffFrozenHide","poses":[5],"range":false,"rate":100,"prefix":false,"format":"冷冻躲避增加 {val}%%","name":"冷冻躲避增加","min":1,"max":9,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":3,"name":"施法者"},{"index":1,"low":3,"high":7,"dura":0,"grade":5,"name":"术士"},{"index":2,"low":5,"high":9,"dura":0,"grade":7,"name":"大魔法师"}]},\n{"id":64,"type":70,"type_name":"ItemAffixEffFrozenRecovery","poses":[5,2],"range":false,"rate":100,"prefix":false,"format":"冷冻恢复增加 {val}%%","name":"冷冻恢复增加","min":10,"max":20,"bounds":[{"index":0,"low":10,"high":15,"dura":0,"grade":3,"name":"恢复"},{"index":1,"low":12,"high":17,"dura":0,"grade":5,"name":"抵抗"},{"index":2,"low":14,"high":20,"dura":0,"grade":7,"name":"免疫"}]},\n{"id":65,"type":71,"type_name":"ItemAffixEffAddMaxHP","poses":[2,7],"range":false,"rate":100,"prefix":true,"format":"最大生命值增加 {val}","name":"最大生命值增加","min":15,"max":50,"bounds":[{"index":0,"low":15,"high":30,"dura":0,"grade":3,"name":"精力"},{"index":1,"low":25,"high":40,"dura":0,"grade":5,"name":"生命"},{"index":2,"low":30,"high":50,"dura":0,"grade":7,"name":"活力"}]},\n{"id":66,"type":72,"type_name":"ItemAffixEffAddSuperSummonLv","poses":[4],"range":false,"rate":100,"prefix":true,"format":"上古神兽初始等级增加 {val}","name":"上古神兽初始等级增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":2,"dura":0,"grade":3,"name":"忠实"},{"index":1,"low":2,"high":3,"dura":0,"grade":5,"name":"忠诚"},{"index":2,"low":3,"high":4,"dura":0,"grade":6,"name":"伙伴"}]},\n{"id":67,"type":73,"type_name":"ItemAffixEffAddTigerSummonLv","poses":[4],"range":false,"rate":100,"prefix":true,"format":"白虎初始等级增加 {val}","name":"白虎初始等级增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":2,"dura":0,"grade":4,"name":"忠实"},{"index":1,"low":2,"high":3,"dura":0,"grade":6,"name":"忠诚"},{"index":2,"low":3,"high":4,"dura":0,"grade":7,"name":"伙伴"}]},\n{"id":68,"type":74,"type_name":"ItemAffixEffAddYueLingSummonLv","poses":[4],"range":false,"rate":100,"prefix":true,"format":"月灵初始等级增加 {val}","name":"月灵初始等级增加","min":1,"max":4,"bounds":[{"index":0,"low":1,"high":2,"dura":0,"grade":5,"name":"忠实"},{"index":1,"low":2,"high":3,"dura":0,"grade":6,"name":"忠诚"},{"index":2,"low":3,"high":4,"dura":0,"grade":7,"name":"伙伴"}]},\n{"id":69,"type":75,"type_name":"ItemAffixEffHPRecoverSpeed","poses":[7,2],"range":false,"rate":100,"prefix":false,"format":"生命恢复速度增加 {val}%%","name":"生命恢复速度增加","min":10,"max":40,"bounds":[{"index":0,"low":10,"high":25,"dura":0,"grade":3,"name":"自愈"},{"index":1,"low":15,"high":30,"dura":0,"grade":5,"name":"生气"},{"index":2,"low":20,"high":40,"dura":0,"grade":7,"name":"充沛"}]},\n{"id":70,"type":76,"type_name":"ItemAffixEffMPRecoverSpeed","poses":[14,15],"range":false,"rate":100,"prefix":false,"format":"法力恢复速度增加 {val}%%","name":"法力恢复速度增加","min":10,"max":40,"bounds":[{"index":0,"low":10,"high":25,"dura":0,"grade":3,"name":"魔力"},{"index":1,"low":15,"high":30,"dura":0,"grade":5,"name":"玄妙"},{"index":2,"low":20,"high":40,"dura":0,"grade":7,"name":"超尘"}]},\n{"id":71,"type":77,"type_name":"ItemAffixEffStruckRecover","poses":[2],"range":false,"rate":100,"prefix":false,"format":"快速打击恢复 {val}%%","name":"快速打击恢复","min":10,"max":40,"bounds":[{"index":0,"low":10,"high":20,"dura":0,"grade":2,"name":"真理"},{"index":1,"low":15,"high":25,"dura":0,"grade":3,"name":"平衡"},{"index":2,"low":20,"high":30,"dura":0,"grade":5,"name":"均衡"},{"index":3,"low":25,"high":35,"dura":0,"grade":6,"name":"稳定"},{"index":4,"low":30,"high":40,"dura":0,"grade":7,"name":"稳固"}]},\n{"id":72,"type":78,"type_name":"ItemAffixEffBright","poses":[3],"range":false,"rate":100,"prefix":true,"format":"照亮范围增加 {val}","name":"照亮范围增加","min":1,"max":6,"bounds":[{"index":0,"low":1,"high":1,"dura":0,"grade":2,"name":"明亮"},{"index":1,"low":2,"high":2,"dura":0,"grade":3,"name":"微光"},{"index":2,"low":3,"high":3,"dura":0,"grade":4,"name":"发光"},{"index":3,"low":4,"high":4,"dura":0,"grade":5,"name":"光明"},{"index":4,"low":5,"high":5,"dura":0,"grade":6,"name":"光彩"},{"index":5,"low":6,"high":6,"dura":0,"grade":7,"name":"太阳"}]},\n{"id":73,"type":79,"type_name":"ItemAffixEffSuckDamage","poses":[2],"range":false,"rate":50,"prefix":false,"format":"一定几率物理伤害吸收 {val}%%","name":"一定几率物理伤害吸收","min":1,"max":11,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":2,"name":"健康"},{"index":1,"low":3,"high":7,"dura":0,"grade":3,"name":"保护"},{"index":2,"low":5,"high":9,"dura":0,"grade":5,"name":"吸收"},{"index":3,"low":7,"high":11,"dura":0,"grade":7,"name":"永生"}]},\n{"id":74,"type":80,"type_name":"ItemAffixEffSuckMagicDamage","poses":[2],"range":false,"rate":50,"prefix":false,"format":"一定几率魔法伤害吸收 {val}%%","name":"一定几率魔法伤害吸收","min":1,"max":11,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":2,"name":"守卫"},{"index":1,"low":3,"high":7,"dura":0,"grade":3,"name":"哨兵"},{"index":2,"low":5,"high":9,"dura":0,"grade":5,"name":"守护"},{"index":3,"low":7,"high":11,"dura":0,"grade":7,"name":"否定"}]},\n{"id":75,"type":81,"type_name":"ItemAffixEffEnhancedDamage","poses":[16],"range":true,"rate":80,"prefix":true,"format":"一定几率增强伤害 {vallow}-{valhigh}","name":"一定几率增强伤害 ","min":1,"max":16,"bounds":[{"index":0,"low":1,"high":5,"dura":0,"grade":2,"name":"工匠"},{"index":1,"low":2,"high":6,"dura":0,"grade":3,"name":"狂怒"},{"index":2,"low":3,"high":7,"dura":0,"grade":4,"name":"伤残"},{"index":3,"low":4,"high":8,"dura":0,"grade":5,"name":"屠杀"},{"index":4,"low":6,"high":12,"dura":0,"grade":6,"name":"残杀"},{"index":5,"low":8,"high":16,"dura":0,"grade":6,"name":"宰杀"}]},\n{"id":76,"type":82,"type_name":"ItemAffixEffPetCritical","poses":[16],"range":false,"rate":100,"prefix":false,"format":"召唤兽暴击几率增加 {val}%%","name":"召唤兽暴击几率增加","min":5,"max":16,"bounds":[{"index":0,"low":5,"high":10,"dura":0,"grade":3,"name":"凝血"},{"index":1,"low":7,"high":12,"dura":0,"grade":4,"name":"品质"},{"index":2,"low":9,"high":14,"dura":0,"grade":6,"name":"愤怒"},{"index":3,"low":12,"high":16,"dura":0,"grade":7,"name":"破坏"}]},\n{"id":77,"type":83,"type_name":"ItemAffixEffPetCriticalLimit","poses":[16],"range":false,"rate":100,"prefix":false,"format":"召唤兽暴击上限增加 {val}%%","name":"召唤兽暴击上限增加","min":5,"max":16,"bounds":[{"index":0,"low":5,"high":10,"dura":0,"grade":3,"name":"价值"},{"index":1,"low":7,"high":12,"dura":0,"grade":4,"name":"快乐"},{"index":2,"low":9,"high":14,"dura":0,"grade":6,"name":"测量"},{"index":3,"low":12,"high":16,"dura":0,"grade":7,"name":"精灵"}]},\n{"id":78,"type":84,"type_name":"ItemAffixEffFiring","poses":[15],"range":true,"rate":33,"prefix":false,"format":"灭天火几率增加{vallow}%%-{valhigh}%%灼伤，伤害持续{dura}秒","name":"灭天火几率增加-灼伤，伤害持续秒","min":10,"max":35,"bounds":[{"index":0,"low":10,"high":20,"dura":5,"grade":4,"name":"发热"},{"index":1,"low":15,"high":25,"dura":5,"grade":5,"name":"发烫"},{"index":2,"low":20,"high":30,"dura":5,"grade":6,"name":"滚烫"},{"index":3,"low":25,"high":35,"dura":5,"grade":7,"name":"灼伤"}]},\n{"id":79,"type":85,"type_name":"ItemAffixEffIceBurst","poses":[15],"range":true,"rate":33,"prefix":false,"format":"攻击冷冻状态目标几率性造成{vallow}%%-{valhigh}%%冰暴效果","name":"攻击冷冻状态目标几率性造成-冰暴效果","min":150,"max":500,"bounds":[{"index":0,"low":150,"high":350,"dura":0,"grade":4,"name":"冰融"},{"index":1,"low":200,"high":400,"dura":0,"grade":5,"name":"冰化"},{"index":2,"low":250,"high":450,"dura":0,"grade":6,"name":"冰炸"},{"index":3,"low":300,"high":500,"dura":0,"grade":7,"name":"冰暴"}]}\n]')

def _integer(value, minimum, maximum, name):
    if type(value) is int:
        if not minimum <= value <= maximum:
            raise ValueError(f'{name}需要是 {minimum}–{maximum} 的整数')
    return value

def _pointer(value, name):
    if 65536 <= value <= 2147483647:
        if value & 3:
            raise OSError(f'{name}指针异常，请重新读取装备')
    return value

def _records(memory, address, maximum=MAX_CONTEXT_RECORDS):
    '''Snapshot the current MSVC map<int,12B> without calling native getters.'''

    header = memory.read(address, 8)
    head, count = struct.unpack('<II', header)
    _pointer(head, '装备属性表')
    if count > maximum:
        raise OSError('装备属性表数量异常')
    sentinel = memory.read(head, 16)
    if sentinel[13] != 1:
        raise OSError('装备属性表哨兵与当前版本不一致')
    todo = [(struct.unpack_from('<I', sentinel, 4)[0], None, None)]
    seen, snapshots, rows = set(), [], []
    while todo:
        node, lower, upper = todo.pop()
        if node == head:
            continue
        _pointer(node, '装备属性节点')
        if node in seen or len(seen) >= count:
            raise OSError('读取装备时属性表已变化')
        seen.add(node)
        raw = memory.read(node, 28)
        if raw[13] != 0:
            raise OSError('装备属性节点布局异常')
        key, value = struct.unpack_from('<II', raw, 16)
        if lower is None or not key <= lower:
            if upper is not None and key >= upper:
                raise OSError('装备属性键顺序异常')
        rows.append({'key': key, 'value': value, 'rate': raw[25], 'dura': raw[24], 'range': raw[26], 'node': node})
        snapshots.append((node, raw))
        todo.append((struct.unpack_from('<I', raw, 0)[0], lower, key))
        todo.append((struct.unpack_from('<I', raw, 8)[0], key, upper))
    if len(rows) != count or memory.read(address, 8) != header or memory.read(head, 16) != sentinel:
        raise OSError('读取装备时属性表已变化')
    for node, raw in snapshots:
        if not memory.read(node, len(raw)) != raw:
            continue
        raise OSError('读取装备时属性值已变化')
    return sorted(rows, key=(lambda row: row['key']))

def _find_context(memory, hero, context_id):
    '''Match current Hero::GetItemContext 48DEB0, returning node+14.'''

    address = hero + 17456
    header = memory.read(address, 8)
    head, count = struct.unpack('<II', header)
    _pointer(head, '角色装备属性表')
    if count > 512:
        raise OSError('角色装备属性表数量异常')
    sentinel = memory.read(head, 16)
    if sentinel[13] != 1:
        raise OSError('角色装备属性表布局异常')
    node = struct.unpack_from('<I', sentinel, 4)[0]
    visited, snapshots = set(), []
    found = 0
    while node != head:
        _pointer(node, '角色装备属性节点')
        if node in visited or len(visited) >= count:
            raise OSError('角色装备属性表已变化')
        visited.add(node)
        raw = memory.read(node, 20)
        snapshots.append((node, raw))
        if raw[13] != 0:
            raise OSError('角色装备属性节点异常')
        key = struct.unpack_from('<H', raw, 16)[0]
        if key == context_id:
            found = node + 20
            break
        node = struct.unpack_from('<I', raw, 0 if context_id < key else 8)[0]
    if memory.read(address, 8) != header or memory.read(head, 16) != sentinel:
        raise OSError('读取装备时角色属性表已变化')
    for node, raw in snapshots:
        if not memory.read(node, len(raw)) != raw:
            continue
        raise OSError('读取装备时角色属性节点已变化')
    return found

def context_fingerprint(records):
    canonical = [[r['key'], r['value'], r['rate'], r['dura'], r['range']] for r in sorted(records, key=(lambda r: r['key']))]
    return hashlib.sha256(json.dumps(canonical, separators=(',', ':')).encode('ascii')).hexdigest()

def schema_for_item(item_type):
    '''Return only native definitions allowed on this equipment type.'''

    return copy.deepcopy([row for row in AFFIX_DEFINITIONS if item_type in row['poses']])

def _matching_schema(item_type, record):
    pass

def _slots_match(records, item_type, stars):
    '''Each occupied native slot identifies its parent definition and tier.'''

    by_key = {row['key']: row for row in records}
    used = set()
    for key in SLOT_KEYS[:stars]:
        record = by_key.get(key)
        if not record or record['range'] or not record['value']:
            return False
        definition_id, tier_index = record['value'] >> 16, record['value'] & 65535
        choices = [d for d in AFFIX_DEFINITIONS if d['id'] == definition_id if item_type in d['poses']]
        if len(choices) != 1:
            return False
        definition = choices[0]
        tiers = [b for b in definition['bounds'] if b['index'] == tier_index]
        effect = by_key.get(definition['type'])
        if len(tiers) != 1 or not effect or definition['type'] in used:
            return False
        used.add(definition['type'])
        if effect['range'] == int(definition['range']):
            if 0 <= effect['rate'] <= 100:
                if 0 <= effect['dura']:
                    if effect['dura'] <= 255:
                        continue
                    effect['rate']
                    return False
        return False
    return not any((by_key.get(k, {'value': 0})['value'] for k in SLOT_KEYS[stars:]))

def _context_view(memory, hero, context_id, item_type):
    pointer = _find_context(memory, hero, context_id)
    if not pointer:
        return {'context_pointer': 0, 'records': [], 'affixes': [], 'stars': 0, 'active_count': 0, 'editable': False, 'can_create': False, 'warning': '装备的词缀记录缺失，请重新读取；暂不能编辑'}
    if memory.u32(pointer + 32) != context_id:
        raise OSError('装备词缀上下文标识异常')
    records = _records(memory, pointer)
    by_key = {row['key']: row for row in records}
    total = by_key.get(CONTEXT_TOTAL_KEY)
    active = by_key.get(CONTEXT_ACTIVE_KEY)
    if total and not total['range']:
        if not 0 <= total['value'] <= MAX_STARS:
            raise OSError('装备星数数据异常')
    if active and not active['range']:
        if not 0 <= active['value'] <= total['value']:
            raise OSError('装备已鉴定星数数据异常')
    effects = [row for row in records if row['key'] > 8 if row['key'] != CONTEXT_ACTIVE_KEY]
    slots_valid = _slots_match(records, item_type, total['value']) and len(effects) == total['value']
    affixes = []
    for index, row in enumerate(effects):
        matches = _matching_schema(item_type, row)
        low = row['value'] >> 16 if row['range'] else row['value']
        high = row['value'] & 65535 if row['range'] else row['value']
        definition = matches[0] if len(matches) == 1 else None
        text = definition['format'] if definition else f'未适配词缀 {row['key']}'
        text = text.replace('{vallow}', str(low)).replace('{valhigh}', str(high)).replace('{val}', str(low)).replace('{dura}', str(row['dura'])).replace('%%', '%')
        affixes.append({'type': row['key'], 'value': row['value'], 'low': low, 'high': high, 'range': bool(row['range']), 'rate': row['rate'], 'dura': row['dura'], 'active': index < active['value'], 'editable': definition is not None, 'definition_id': definition['id'] if definition else None, 'name': definition['name'] if definition else text, 'text': text})
        continue
    editable = slots_valid and all((row['editable'] for row in affixes))
    if editable:
        return {'context_pointer': pointer, 'records': records, 'affixes': affixes, 'stars': total['value'], 'active_count': active['value'], 'expected_context': context_fingerprint(records), 'editable': editable, 'can_create': False, 'warning': ''}
    return {'context_pointer': None, 'records': None, 'affixes': None, 'stars': None, 'active_count': None, 'expected_context': None, 'editable': None, 'can_create': None, 'warning': '词缀槽位或种类未适配，暂不能编辑'}

def _empty_context_view(item_type):
    '''An unbound item can receive a first legal affix via native creation.

    Quality is separate from this context. A nonzero but missing context is
    intentionally excluded: creation must never replace an existing binding.
    '''

    can_create = bool(schema_for_item(item_type))
    if can_create:
        return {'context_pointer': 0, 'records': [], 'affixes': [], 'stars': 0, 'active_count': 0, 'editable': False, 'can_create': can_create, 'expected_context': context_fingerprint([]), 'warning': ''}
    return {'context_pointer': None, 'records': None, 'affixes': None, 'stars': None, 'active_count': None, 'editable': None, 'can_create': None, 'expected_context': None, 'warning': '当前游戏未给这个部位配置词缀，暂不能新增'}

def read_equipment(memory, hero, server_base=None, catalog=None):
    """Read the current actor's main bag, matching GetBagItemByTag 46A390.

    Returned selectors include the item ID/type/context ID and the entire
    canonical context snapshot; the native broker must revalidate all of them.
    Worn equipment is intentionally excluded from this bag editing entry.
    """

    base = memory.u32(hero) - 1690372 if server_base is None else server_base
    if 65536 <= base <= 2147483647:
        if base & 4095 or memory.u32(hero) != base + 1690372:
            raise OSError('装备读取对象与当前版本不一致')
    if memory.u32(hero + 12) != 1:
        raise OSError('装备读取对象不是当前角色')
    if memory.read(base + 435088, 5) != bytes.fromhex('558bec5153'):
        raise OSError('装备背包布局与当前版本不一致')
    identity = memory.read(hero, 16)
    header = memory.read(hero + 388, 12)
    start, end, capacity = struct.unpack('<III', header)
    if start or end or capacity:
        _pointer(start, '角色背包')
    if start <= end <= capacity:
        if (end - start) % 96 or (capacity - start) % 96:
            raise OSError('角色背包布局异常')
    count = (end - start) // 96
    if count > 1024 or (capacity - start) // 96 > 4096:
        raise OSError('角色背包容量异常')
    values = catalog.values() if isinstance(catalog, dict) else catalog or []
    by_id = {row['id']: row for row in values}
    keys = {'id': memory.u32(base + 1894996), 'type': memory.u8(base + 1894931), 'context': memory.u32(base + 1894940), 'quality': struct.unpack('<H', memory.read(base + 1894928, 2))[0]}
    from equipment_native import decode_item_properties, read_codec_keys
    property_keys = read_codec_keys(memory, base)
    raw = memory.read(start, end - start) if end > start else b''
    rows, tags = [], set()
    for index in range(count):
        item = raw[index * 96:(index + 1) * 96]
        encoded = bool(item[86] & 1)
        kind = _decode(item[36], keys['type']) if encoded else item[36]
        tag = struct.unpack_from('<I', item, 92)[0]
        if kind == 0:
            continue
        if not tag or tag in tags:
            raise OSError('背包物品唯一标识异常')
        tags.add(tag)
        if kind not in EQUIPMENT_TYPES:
            continue
        item_id = struct.unpack_from('<I', item)[0]
        packed_context = struct.unpack_from('<I', item, 76)[0]
        quality = struct.unpack_from('<H', item, 84)[0]
        if encoded:
            item_id = _decode(item_id, keys['id'])
            packed_context = _decode(packed_context, keys['context'])
            quality = _decode(quality, keys['quality'])
        context_id = packed_context & 65535
        name = by_id.get(item_id, {}).get('name') or f'装备 {item_id}'
        view = _context_view(memory, hero, context_id, kind) if context_id else _empty_context_view(kind)
        row = {'tag': tag, 'id': item_id, 'item_id': item_id, 'name': name, 'type': kind, 'item_type': kind, 'bag_index': index, 'quality': decode_quality(quality), 'context_id': context_id, 'packed_context': packed_context, 'item_pointer': start + index * 96, **view}
        row['properties'] = decode_item_properties(item, kind, property_keys)
        properties = row['properties']
        legacy_valid = properties['legacy_identify_active'] <= properties['legacy_identify_count']
        properties['legacy_identify_verified'] = legacy_valid
        properties['identified_verified'] = legacy_valid and (context_id == 0 or view['editable'])
        properties['identified'] = properties['legacy_identify_active'] == properties['legacy_identify_count'] and view['active_count'] == view['stars'] if properties['identified_verified'] else None
        row['selector'] = {'tag': tag, 'item_id': item_id, 'item_type': kind, 'context_id': context_id, 'context_pointer': view['context_pointer'], 'owner': hero, 'owner_handler': struct.unpack_from('<I', identity, 4)[0], 'bag_index': index, 'item_pointer': start + index * 96, 'packed_context': packed_context, 'expected_packed_context': packed_context, 'expected_context_id': context_id, 'initial_context': context_id == 0, 'raw_item_context': struct.unpack_from('<I', item, 76)[0], 'raw_item_snapshot': item.hex(), 'encoded': encoded, 'raw_item_id': struct.unpack_from('<I', item)[0], 'raw_item_type': item[36], 'expected_context': view.get('expected_context'), 'expected_records': [{k: r[k] for k in ('key', 'value', 'rate', 'dura', 'range')} for r in view['records']]}
        rows.append(row)
        continue
    if memory.read(hero, 16) != identity or memory.read(hero + 388, 12) != header:
        raise OSError('读取装备时角色或背包已变化')
    if raw and memory.read(start, len(raw)) != raw:
        raise OSError('读取装备时背包已变化，请重新读取')
    return {'verified': True, 'hero': hero, 'handler': struct.unpack_from('<I', identity, 4)[0], 'items': rows, 'schema': copy.deepcopy(AFFIX_DEFINITIONS), 'warning': ''}

def _requested_value(edit, ranged, minimum, maximum):
    if ranged:
        if 'value' in edit:
            if 'low' in edit or 'high' in edit:
                raise ValueError('词缀固定数值与区间不能同时填写')
            low = high = _integer(edit['value'], minimum, maximum, '词缀数值')
        else:
            low = _integer(edit.get('low'), minimum, maximum, '词缀下限')
            high = _integer(edit.get('high'), minimum, maximum, '词缀上限')
        if low > high:
            raise ValueError('词缀下限不能大于上限')
        return low << 16 | high, low, high
    if 'low' in edit or 'high' in edit:
        raise ValueError('这条词缀需要填写一个数值')
    value = _integer(edit.get('value'), minimum, maximum, '词缀数值')
    return value, value, value

def _validate_legacy_edit(request, equipment=None):
    '''Validate current-schema edits/additions and the complete readback state.

    ``equipment`` must be a fresh read_equipment result or selected row.
    Additions accept definition_id, optional zero-based tier_index, and value or
    low/high. An omitted tier chooses the first tier containing the requested
    values. Existing rate/dura/range and slot IDs are retained by ordinary edits.
    '''

    if not isinstance(request, dict):
        raise ValueError('装备修改参数格式错误')
    if set(request) - {'tag', 'edits', 'additions', 'activate_all', 'expected_item', 'expected_context'}:
        raise ValueError('装备修改包含未支持参数')
    tag = _integer(request.get('tag'), 1, 4294967295, '装备标识')
    if not isinstance(equipment, dict):
        raise ValueError('请先重新读取本人背包装备')
    if 'items' in equipment:
        found = [r for r in equipment['items'] if r['tag'] == tag]
        if len(found) != 1:
            raise ValueError('选中的装备已不在本人背包，请重新读取')
        equipment = found[0]
    initial_context = equipment.get('can_create') is True
    if equipment.get('tag') != tag or not equipment.get('editable') and not initial_context:
        raise ValueError('这件装备当前不能编辑词缀')
    expected = request.get('expected_context')
    if not isinstance(expected, str) or expected != equipment.get('expected_context'):
        raise ValueError('装备词缀已变化，请重新读取后再修改')
    selector = equipment.get('selector', {})
    if initial_context:
        if equipment.get('context_id') != 0 or equipment.get('context_pointer') != 0 or equipment.get('records') != [] or equipment.get('affixes') != [] or equipment.get('stars') != 0 or equipment.get('active_count') != 0 or selector.get('context_id') != 0 or selector.get('context_pointer') != 0 or selector.get('initial_context') is not True or selector.get('expected_records') != [] or expected != context_fingerprint([]) or not schema_for_item(equipment.get('type')):
            raise ValueError('装备的首次词缀状态尚未确认，请重新读取')
        packed = _integer(selector.get('expected_packed_context'), 0, 4294967295, '装备原词缀绑定')
        raw_context = _integer(selector.get('raw_item_context'), 0, 4294967295, '装备原属性')
        if packed & 65535 or packed != selector.get('packed_context') or packed != equipment.get('packed_context') or selector.get('expected_context_id') != 0:
            raise ValueError('装备已绑定词缀，请重新读取后再修改')
    if initial_context or 'expected_item' in request:
        item_snapshot = request.get('expected_item')
        if not isinstance(item_snapshot, str) or len(item_snapshot) != 192 or item_snapshot != selector.get('raw_item_snapshot'):
            raise ValueError('装备属性已变化，请重新读取后再修改')
        try:
            raw_item = bytes.fromhex(item_snapshot)
        except ValueError as exc:
            raise ValueError('装备属性快照未确认，请重新读取') from exc
        if len(raw_item) != 96:
            raise ValueError('装备属性快照未确认，请重新读取')
        if initial_context and (struct.unpack_from('<I', raw_item, 76)[0] != raw_context or struct.unpack_from('<I', raw_item, 92)[0] != tag or struct.unpack_from('<I', raw_item)[0] != selector.get('raw_item_id') or raw_item[36] != selector.get('raw_item_type')):
            raise ValueError('装备原属性快照与当前物品不一致，请重新读取')
    activate = request.get('activate_all', False)
    if type(activate) is not bool:
        raise ValueError('激活全部词缀参数必须是开关')
    edits = request.get('edits', [])
    additions = request.get('additions', [])
    if isinstance(edits, list) and isinstance(additions, list):
        if len(edits) + len(additions) > MAX_STARS or not edits and not additions and not activate:
            raise ValueError('请选择需要修改或新增的词缀')
    if len(additions) > 1:
        raise ValueError('一次只能新增一条词缀，请保存后重新读取再添加')
    if initial_context:
        if edits or len(additions) != 1:
            raise ValueError('没有现有词缀的装备需要先新增一条词缀')
    stars_after = equipment['stars'] + len(additions)
    if stars_after > MAX_STARS:
        raise ValueError('一件装备最多六条词缀，已无空余星槽')
    records = {r['key']: r for r in equipment['records']}
    normalized, seen = [], set()
    for edit in edits:
        if isinstance(edit, dict):
            if set(edit) - {'low', 'high', 'type', 'value'}:
                raise ValueError('词缀修改参数格式错误')
        key = _integer(edit.get('type'), 9, 85, '词缀种类')
        if key in seen or key not in records or key == CONTEXT_ACTIVE_KEY:
            raise ValueError('只可修改当前装备已有的不同词缀')
        seen.add(key)
        record = records[key]
        matching = _matching_schema(equipment['type'], record)
        if len(matching) != 1:
            raise ValueError('这条词缀尚未适配当前装备部位')
        definition = matching[0]
        allowed = [b for b in definition['bounds'] if b['dura'] == record['dura']]
        minimum, maximum = min((b['low'] for b in allowed)), max((b['high'] for b in allowed))
        value, _, _ = _requested_value(edit, record['range'], minimum, maximum)
        normalized.append({'type': key, 'key': key, 'value': value, 'expected_value': record['value'], 'rate': record['rate'], 'dura': record['dura'], 'range': record['range'], 'min': minimum, 'max': maximum, 'definition_id': definition['id']})
        continue
    normalized_additions = []
    for index, addition in enumerate(additions):
        if isinstance(addition, dict):
            if set(addition) - {'low', 'high', 'value', 'tier_index', 'definition_id'}:
                raise ValueError('新增词缀参数格式错误')
        definition_id = _integer(addition.get('definition_id'), 1, 79, '词缀定义')
        choices = [d for d in AFFIX_DEFINITIONS if d['id'] == definition_id if equipment['type'] in d['poses']]
        if len(choices) != 1:
            raise ValueError('当前装备部位不能使用这条词缀')
        definition = choices[0]
        key = definition['type']
        if key in records or key in seen:
            raise ValueError('装备已有同类词缀，请直接修改现有数值')
        seen.add(key)
        value, low, high = _requested_value(addition, definition['range'], definition['min'], definition['max'])
        tiers = [b for b in definition['bounds'] if b['low'] <= low if low <= high if high <= b['high']]
        if 'tier_index' in addition:
            tier_index = _integer(addition['tier_index'], 0, 65535, '词缀档位')
            tiers = [b for b in tiers if b['index'] == tier_index]
        if not tiers:
            raise ValueError('新增词缀数值必须落在同一个合法档位内')
        tier = tiers[0]
        slot_key = SLOT_KEYS[equipment['stars'] + index]
        slot = records.get(slot_key)
        if slot and (slot['value'] or slot['range'] or slot['rate'] or slot['dura']):
            raise ValueError('装备空余星槽已变化，请重新读取')
        normalized_additions.append({'type': key, 'key': key, 'value': value, 'range': int(definition['range']), 'rate': definition['rate'], 'dura': tier['dura'], 'min': tier['low'], 'max': tier['high'], 'definition_id': definition_id, 'tier_index': tier['index'], 'slot_key': slot_key, 'slot_value': definition_id << 16 | tier['index'], 'expected_slot_value': 0, 'slot_existed': slot is not None})
        continue
    active_after = stars_after if activate else equipment['active_count']
    after = {r['key']: {k: r[k] for k in ('key', 'value', 'rate', 'dura', 'range')} for r in equipment['records']}
    for edit in normalized:
        after[edit['key']]['value'] = edit['value']
    for addition in normalized_additions:
        key = addition['key']
        after[key] = {k: addition[k] for k in ('key', 'value', 'rate', 'dura', 'range')}
        slot_key = addition['slot_key']
        after[slot_key] = {'key': slot_key, 'value': addition['slot_value'], 'rate': 0, 'dura': 0, 'range': 0}
    if initial_context:
        after[CONTEXT_TOTAL_KEY] = {'key': CONTEXT_TOTAL_KEY, 'value': stars_after, 'rate': 0, 'dura': 0, 'range': 0}
        after[CONTEXT_ACTIVE_KEY] = {'key': CONTEXT_ACTIVE_KEY, 'value': active_after, 'rate': 0, 'dura': 0, 'range': 0}
    else:
        after[CONTEXT_TOTAL_KEY]['value'] = stars_after
        after[CONTEXT_ACTIVE_KEY]['value'] = active_after
    after_records = sorted(after.values(), key=(lambda r: r['key']))
    return {**copy.deepcopy(equipment['selector']), 'edits': normalized, 'additions': normalized_additions, 'stars_after': stars_after, 'active_count': active_after, 'expected_active_count': equipment['active_count'], 'stars': equipment['stars'], 'activate_all': activate, 'expected_after_records': after_records, 'expected_after_context': context_fingerprint(after_records)}

def decode_context_records(records, item_type):
    """Decode an already verified Context snapshot without opening a process.

    This is shared by bag and ground-item readers. Ownership, map address and
    concurrent-read verification remain the calling reader's responsibility.
    Unknown types, duplicate keys and malformed slot metadata fail closed.
    """

    if not isinstance(records, list) or len(records) > MAX_CONTEXT_RECORDS:
        raise ValueError('装备词缀记录格式错误')
    keys = set()
    canonical = []
    for record in records:
        if not isinstance(record, dict):
            raise ValueError('装备词缀记录格式错误')
        value = {k: _integer(record.get(k), 0, 4294967295 if k in ('key', 'value') else 1 if k == 'range' else 255, '装备词缀记录') for k in ('key', 'value', 'rate', 'dura', 'range')}
        if value['key'] in keys:
            raise ValueError('装备词缀键重复')
        keys.add(value['key'])
        canonical.append(value)
    by_key = {r['key']: r for r in canonical}
    total, active = by_key.get(1), by_key.get(21)
    if total and active and not total['range'] and not active['range']:
        if 0 <= total['value'] <= MAX_STARS:
            if 0 <= active['value'] <= total['value']:
                if not _slots_match(canonical, item_type, total['value']):
                    raise ValueError('装备词缀槽位与当前版本不一致')
    effects = sorted((r for r in canonical if r['key'] > 8 if r['key'] != 21), key=(lambda r: r['key']))
    if len(effects) != total['value']:
        raise ValueError('装备词缀数量与槽位不一致')
    affixes = []
    for index, record in enumerate(effects):
        definitions = _matching_schema(item_type, record)
        if len(definitions) != 1:
            raise ValueError('装备含未适配词缀')
        definition = definitions[0]
        slot = next((r for r in canonical if r['key'] in SLOT_KEYS if r['value'] >> 16 == definition['id']), None)
        affixes.append({'type': record['key'], 'definition_id': definition['id'], 'tier_index': slot['value'] & 65535, 'value': record['value'], 'low': record['value'] >> 16 if record['range'] else record['value'], 'high': record['value'] & 65535 if record['range'] else record['value'], 'range': bool(record['range']), 'rate': record['rate'], 'dura': record['dura'], 'active': index < active['value']})
    return {'verified': True, 'affix_count': total['value'], 'active_count': active['value'], 'affixes': affixes, 'expected_context': context_fingerprint(canonical)}

def _resolve_equipment(request, equipment):
    if not isinstance(equipment, dict):
        raise ValueError('请先重新读取本人背包装备')
    if 'items' in equipment:
        found = [r for r in equipment['items'] if r.get('tag') == request.get('tag')]
        if len(found) != 1:
            raise ValueError('选中的装备已不在本人背包，请重新读取')
        return found[0]
    return equipment

def _canonical_affix(specification, item_type, existing=None):
    allowed = {'low', 'dura', 'high', 'rate', 'value', 'tier_index', 'definition_id'}
    if not isinstance(specification, dict) or set(specification) - allowed:
        raise ValueError('词缀参数包含未知字段')
    definition_id = specification.get('definition_id', existing.get('definition_id') if existing else None)
    _integer(definition_id, 1, 79, '词缀定义')
    choices = [d for d in AFFIX_DEFINITIONS if d['id'] == definition_id if item_type in d['poses']]
    if len(choices) != 1:
        raise ValueError('当前装备部位不能使用这条词缀')
    definition = choices[0]
    value_spec = dict(specification)
    if not any((k in value_spec for k in ('value', 'low', 'high'))):
        if existing is None:
            raise ValueError('请填写词缀数值')
        if definition['range']:
            value_spec.update(low=existing['low'], high=existing['high'])
        else:
            value_spec['value'] = existing['value']
    value, low, high = _requested_value(value_spec, definition['range'], definition['min'], definition['max'])
    tiers = [b for b in definition['bounds'] if b['low'] <= low if low <= high if high <= b['high']]
    if 'tier_index' in specification:
        tier_index = _integer(specification['tier_index'], 0, 65535, '词缀档位')
        tiers = [b for b in tiers if b['index'] == tier_index]
    elif existing is not None:
        retained = [b for b in tiers if b['index'] == existing.get('tier_index')]
        if retained:
            tiers = retained
    if not tiers:
        raise ValueError('词缀数值必须落在所选合法档位内')
    tier = tiers[0]
    rate = _integer(specification.get('rate', existing['rate'] if existing else definition['rate']), 0, 100, '触发概率')
    dura = _integer(specification.get('dura', existing['dura'] if existing else tier['dura']), 0, 255, '持续秒数')
    return {'key': definition['type'], 'type': definition['type'], 'value': value, 'low': low, 'high': high, 'range': int(definition['range']), 'rate': rate, 'dura': dura, 'definition_id': definition_id, 'tier_index': tier['index'], 'slot_value': definition_id << 16 | tier['index'], 'min': tier['low'], 'max': tier['high']}

def validate_edit(request, equipment=None):
    '''Validate one immutable single-item transaction.

    Legacy value/edit and single-append requests retain their existing broker.
    Deletion, replacement, complete templates, tier/meta edits or multi-append
    use a complete native staging Context and one map swap on the Hero thread.
    The caller must still verify the full native result and submit save.
    '''

    if not isinstance(request, dict):
        raise ValueError('装备修改参数格式错误')
    advanced = {'deletions', 'active_count', 'replacements', 'final_affixes'}
    allowed = {'tag', 'edits', 'additions', 'activate_all', 'expected_item', 'expected_context'} | advanced
    if set(request) - allowed:
        raise ValueError('装备修改包含未支持参数')
    if any((not isinstance(request.get(k, []), list) for k in ('edits', 'additions', 'deletions', 'replacements'))):
        raise ValueError('词缀修改参数格式错误')
    selected = _resolve_equipment(request, equipment)
    needs_rebuild = bool(set(request) & advanced) or len(request.get('additions', [])) > 1
    needs_rebuild |= any((isinstance(e, dict) and set(e) & {'dura', 'rate', 'tier_index'} for e in request.get('edits', [])))
    needs_rebuild |= any((isinstance(e, dict) and set(e) & {'rate', 'dura'} for e in request.get('additions', [])))
    for r in selected.get('affixes', []):
        definitions = [d for d in AFFIX_DEFINITIONS if d['id'] == r.get('definition_id')]
        if not definitions:
            continue
        if r.get('rate') == definitions[0]['rate']:
            if r.get('dura') not in {b['dura'] for b in definitions[0]['bounds']}:
                needs_rebuild = True
    if not needs_rebuild:
        return _validate_legacy_edit(request, equipment)
    identity_request = {k: request[k] for k in ('tag', 'expected_context', 'expected_item') if k in request}
    identity_request['activate_all'] = True
    if selected.get('can_create'):
        definitions = schema_for_item(selected.get('type'))
        if not definitions:
            raise ValueError('当前装备部位未配置词缀')
        first = definitions[0]
        identity_request['additions'] = [{'definition_id': first['id'], 'tier_index': first['bounds'][0]['index'], 'value': first['bounds'][0]['low']}]
    _validate_legacy_edit(identity_request, selected)
    raw_item = request.get('expected_item')
    if raw_item != selected.get('selector', {}).get('raw_item_snapshot'):
        raise ValueError('完整编辑需要装备原属性快照，请重新读取')
    original_records = selected['records']
    if context_fingerprint(original_records) != selected.get('expected_context'):
        raise ValueError('装备完整词缀快照未确认')
    known_keys = {1, 21, *SLOT_KEYS, *(r['type'] for r in selected['affixes'])}
    if any((r['key'] not in known_keys for r in original_records)):
        raise ValueError('装备包含未知字段，完整编辑暂不能修改')
    current = {r['type']: copy.deepcopy(r) for r in decode_context_records(original_records, selected['type'])['affixes']} if original_records else {}
    edits, additions = request.get('edits', []), request.get('additions', [])
    deletions, replacements = request.get('deletions', []), request.get('replacements', [])
    if any((not isinstance(v, list) for v in (edits, additions, deletions, replacements))):
        raise ValueError('词缀修改参数格式错误')
    activate = request.get('activate_all', False)
    if type(activate) is not bool:
        raise ValueError('激活全部词缀参数必须是开关')
    if 'final_affixes' in request:
        if edits or additions or deletions or replacements or not isinstance(request['final_affixes'], list):
            raise ValueError('整件模板不能与逐条修改同时提交')
        final = [_canonical_affix(s, selected['type']) for s in request['final_affixes']]
    else:
        seen = set()
        for key in deletions:
            _integer(key, 9, 85, '删除词缀种类')
            if key not in current or key in seen:
                raise ValueError('只可删除装备已有的不同词缀')
            seen.add(key)
            del current[key]
        for replacement in replacements:
            if not isinstance(replacement, dict) or 'type' not in replacement:
                raise ValueError('请选择需要替换的原词缀')
            old_key = _integer(replacement['type'], 9, 85, '替换词缀种类')
            if old_key not in current or old_key in seen:
                raise ValueError('只可替换装备已有的不同词缀')
            seen.add(old_key)
            new = _canonical_affix({k: v for k, v in replacement.items() if k != 'type'}, selected['type'])
            del current[old_key]
            if new['key'] in current:
                raise ValueError('替换后的同类词缀已存在')
            current[new['key']] = new
        for edit in edits:
            if not isinstance(edit, dict) or 'type' not in edit:
                raise ValueError('词缀修改参数格式错误')
            key = _integer(edit['type'], 9, 85, '词缀种类')
            if key not in current or key in seen:
                raise ValueError('只可修改装备已有的不同词缀')
            seen.add(key)
            current[key] = _canonical_affix({k: v for k, v in edit.items() if k != 'type'}, selected['type'], current[key])
        for specification in additions:
            new = _canonical_affix(specification, selected['type'])
            if new['key'] in current:
                raise ValueError('装备已有同类词缀')
            current[new['key']] = new
        final = current.values()
    if not len(final) > MAX_STARS:
        if len({r['key'] for r in final}) != len(final):
            raise ValueError('一件装备最多六条不同种类的词缀')
    if not edits and not additions and not deletions and not replacements and 'final_affixes' not in request and not activate and 'active_count' not in request:
        raise ValueError('请选择需要修改的词缀')
    final.sort(key=(lambda r: r['key']))
    count = len(final)
    active = count if activate else request.get('active_count', min(selected['active_count'], count))
    _integer(active, 0, count, '激活词缀数量')
    if activate and 'active_count' in request and request['active_count'] != count:
        raise ValueError('激活全部词缀与指定数量不一致')
    after = [{'key': 1, 'value': count, 'rate': 0, 'dura': 0, 'range': 0}, {'key': 21, 'value': active, 'rate': 0, 'dura': 0, 'range': 0}]
    for index, effect in enumerate(final):
        after.append({'key': SLOT_KEYS[index], 'value': effect['slot_value'], 'rate': 0, 'dura': 0, 'range': 0})
        after.append({k: effect[k] for k in ('key', 'value', 'rate', 'dura', 'range')})
    after.sort(key=(lambda r: r['key']))
    return {**copy.deepcopy(selected['selector']), 'edits': [], 'additions': [], 'rebuild_context': True, 'final_affixes': final, 'initial_context': selected['context_id'] == 0, 'stars': selected['stars'], 'stars_after': count, 'expected_active_count': selected['active_count'], 'active_count': active, 'activate_all': activate, 'expected_after_records': after, 'expected_after_context': context_fingerprint(after)}

# WARNING: Decompyle incomplete
