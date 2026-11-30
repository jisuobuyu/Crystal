"""Crystal backend for the GM panel: translate panel actions into @commands.

The panel keeps its original web UI and /api contract; only this adapter differs.
Capability ceiling is the Crystal server's chat-command set
(Server/MirObjects/PlayerObject.cs, 72 commands). Actions without a server-side
equivalent are reported explicitly instead of failing silently.
"""
from __future__ import annotations

import fnmatch
import json
import logging
import socket
import threading
import time
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path

from crystal_client import CrystalClient, GmApiError, GmApiUnavailable
from crystal_proxy import CrystalProxy, ProxyError

log = logging.getLogger("crystal.backend")

BACKUP_DIR = Path(__file__).resolve().parent.parent / "backups"
STATE_DIR = Path(__file__).resolve().parent.parent / "state"
PLANS_FILE = STATE_DIR / "user_plans.json"

# Player-castable spells (Shared/Enums.cs:Spell, monster-only entries excluded).
PLAYER_SPELLS = (
    "Fencing", "Slaying", "Thrusting", "HalfMoon", "ShoulderDash", "TwinDrakeBlade",
    "Entrapment", "FlamingSword", "LionRoar", "CrossHalfMoon", "BladeAvalanche",
    "ProtectionField", "Rage", "CounterAttack", "SlashingBurst", "Fury", "ImmortalSkin",
    "FireBall", "Repulsion", "ElectricShock", "GreatFireBall", "HellFire", "ThunderBolt",
    "Teleport", "FireBang", "FireWall", "Lightning", "FrostCrunch", "ThunderStorm",
    "MagicShield", "TurnUndead", "Vampirism", "IceStorm", "FlameDisruptor", "Mirroring",
    "FlameField", "Blizzard", "MagicBooster", "MeteorStrike", "IceThrust", "FastMove",
    "StormEscape", "Healing", "SpiritSword", "Poisoning", "SoulFireBall", "SummonSkeleton",
    "Hiding", "MassHiding", "SoulShield", "Revelation", "BlessedArmour", "EnergyRepulsor",
    "TrapHexagon", "Purification", "MassHealing", "Hallucination", "UltimateEnhancer",
    "SummonShinsu", "Reincarnation", "SummonHolyDeva", "Curse", "Plague", "PoisonCloud",
    "EnergyShield", "PetEnhancer", "HealingCircle", "FatalSword", "DoubleSlash", "Haste",
    "FlashDash", "LightBody", "HeavenlySword", "FireBurst", "Trap", "PoisonSword",
    "MoonLight", "MPEater", "SwiftFeet", "DarkBody", "Hemorrhage", "CrescentSlash",
    "MoonMist", "CatTongue", "Focus", "StraightShot", "DoubleShot", "ExplosiveTrap",
    "DelayedExplosion", "Meditation", "BackStep", "ElementalShot", "Concentration",
    "Stonetrap", "ElementalBarrier", "SummonVampire", "VampireShot", "SummonToad",
    "PoisonShot", "CrippleShot", "SummonSnakes", "NapalmShot", "OneWithNature",
    "BindingShot", "MentalState", "Blink", "Portal", "BattleCry",
)


class GMError(Exception):
    """User-facing failure; the panel shows the message as-is."""


@dataclass
class Action:
    build: callable
    message: str
    params: str = ""
    group: str = "gm"


SUPPORTED: dict[str, Action] = {}
UNSUPPORTED: dict[str, str] = {}


# Actions implemented inside the Crystal server (Server/MirEnvir/GmCommands.cs).
# These bypass chat entirely and work without a proxy.
def server_action(name: str, hint: str = ""):
    def wrapper(fn):
        SERVER_ACTIONS[name] = (fn, hint)
        return fn
    return wrapper


SERVER_ACTIONS: dict[str, tuple] = {}

# Actions served by the panel itself (bookmarks and saved setups live in GMHelper/state).
LOCAL_PLAN_ACTIONS = {"list_user_plans", "save_bookmark", "save_user_plan",
                     "apply_user_plan", "remove_user_entry"}


@server_action("set_level", "设置等级")
def _s_level(p):
    return "set_level", {"level": _int(p, "level", "value", minimum=1, maximum=65535)}


@server_action("add_exp", "增加经验")
def _s_exp(p):
    return "add_exp", {"amount": _int(p, "amount", "value", minimum=1)}


@server_action("add_gold", "增加金币")
def _s_gold(p):
    return "add_gold", {"amount": _int(p, "amount", "gold", "value", minimum=1)}


@server_action("give_item", "生成物品")
def _s_item(p):
    args = {}
    name = _opt_text(p, "name", "item", "item_name")
    if name:
        args["name"] = name
    elif p.get("item_id") not in (None, ""):
        args["item_id"] = _int(p, "item_id", minimum=0)
    else:
        raise GMError("缺少物品名或物品 ID")
    args["count"] = _int(p, "count", "quantity", "amount", default=1, minimum=1, maximum=10000)
    return "give_item", args


@server_action("spawn_monster", "生成怪物")
def _s_mob(p):
    args = {}
    name = _opt_text(p, "name", "monster", "monster_name")
    if name:
        args["name"] = name
    elif p.get("monster_id") not in (None, ""):
        args["monster_id"] = _int(p, "monster_id", minimum=0)
    else:
        raise GMError("缺少怪物名或怪物 ID")
    args["count"] = _int(p, "count", "quantity", "amount", default=1, minimum=1, maximum=50)
    return "spawn_monster", args


@server_action("teleport", "传送")
def _s_teleport(p):
    args = {}
    if p.get("map_id") not in (None, ""):
        args["map_id"] = _int(p, "map_id", minimum=0)
    elif p.get("map") not in (None, ""):
        args["map"] = p["map"]
    for key in ("x", "y"):
        if p.get(key) not in (None, ""):
            args[key] = _int(p, key, minimum=0, maximum=1000)
    if not args:
        raise GMError("请提供地图或坐标")
    return "teleport", args


@server_action("map_move", "切换地图")
def _s_map(p):
    if p.get("map_id") not in (None, ""):
        args = {"map_id": _int(p, "map_id", minimum=0)}
    else:
        args = {"map": _text(p, "map", "name", "map_name")}
    if p.get("x") is not None and p.get("y") is not None:
        args.update({"x": _int(p, "x"), "y": _int(p, "y")})
    return "map_move", args


@server_action("heal", "回满生命与魔法")
def _s_heal(p):
    return "heal", {}


@server_action("revive", "复活")
def _s_revive(p):
    return "revive", {}


@server_action("read_equipment", "读取装备")
def _s_read_equip(p):
    return "read_equipment", {}


@server_action("read_equipment_inventory", "读取背包")
def _s_read_bag(p):
    return "read_inventory", {}


@server_action("read_all_storage", "读取仓库")
def _s_read_storage(p):
    return "read_storage", {}


@server_action("expand_warehouse", "扩展仓库")
def _s_expand_storage(p):
    return "expand_warehouse", {}


@server_action("expand_backpack80", "扩展背包")
def _s_expand_bag(p):
    return "expand_backpack", {}


@server_action("set_exp_rate", "设置经验倍率")
def _s_exp_rate(p):
    return "set_exp_rate", {"multiplier": _int(p, "multiplier", "value", minimum=1, maximum=1000)}


@server_action("set_drop_rate", "设置爆率")
def _s_drop_rate(p):
    return "set_drop_rate", {"multiplier": _int(p, "multiplier", "value", minimum=1, maximum=1000)}


@server_action("repair_equipment", "修复装备耐久")
def _s_repair(p):
    return "repair_equipment", {}


@server_action("repair_all_items", "修复全部耐久")
def _s_repair_all(p):
    return "repair_equipment", {}


@server_action("remote_pickup", "远程拾取")
def _s_remote_pickup(p):
    return "remote_pickup", {"range": _int(p, "range", default=3, minimum=1, maximum=8)}


@server_action("identify_equipment", "鉴定装备")
def _s_identify(p):
    return "identify_equipment", {}


@server_action("identify_equipment_batch", "批量鉴定")
def _s_identify_batch(p):
    return "identify_equipment", {}


@server_action("set_pet_mode", "设置宠物模式")
def _s_pet_mode(p):
    return "set_pet_mode", {"mode": _int(p, "mode", "value", default=0, minimum=0, maximum=3)}


@server_action("return_previous_location", "返回上一次位置")
def _s_return(p):
    return "return_previous_location", {}


@server_action("configure_class_boosts", "应用强化设置")
def _s_boosts(p):
    params = {k: v for k, v in p.items() if not isinstance(v, (dict, list)) or k == "ring_parameters"}
    params["attack_interval_ms"] = _int(p, "attack_interval_ms", "ms", default=0, minimum=0, maximum=2000)
    params["move_speed"] = _int(p, "move_speed", default=0, minimum=0, maximum=10)
    return "configure_class_boosts", params


@server_action("set_attack_speed", "设置攻速间隔")
def _s_attack_speed(p):
    ms = _int(p, "ms", "attack_interval_ms", default=0, minimum=0, maximum=2000)
    return "set_attack_speed", {"attack_interval_ms": ms}


@server_action("broadcast", "全服广播")
def _s_broadcast(p):
    return "broadcast", {"message": _text(p, "message", "text")}


@server_action("kick_player", "踢下线")
def _s_kick(p):
    return "kick", {"name": _text(p, "name", "player", "target")}


@server_action("query_server", "读取服务端状态")
def _s_diag(p):
    return "diagnose", {}


@server_action("reset_skills", "清空全部技能")
def _s_reset_skills(p):
    return "reset_skills", {}


@server_action("read_content", "读取内容表统计")
def _s_read_content(p):
    return "read_content", {}


@server_action("learn_skill", "学习/升级技能")
def _s_learn_skill(p):
    args = {}
    if p.get("skill_id") not in (None, ""):
        args["skill_id"] = _int(p, "skill_id", minimum=1, maximum=255)
    else:
        args["name"] = _text(p, "skill", "name", "spell")
    args["level"] = _int(p, "level", default=3, minimum=1, maximum=3)
    return "learn_skill", args


@server_action("unlock_all_skills", "一键解锁本职业技能")
def _s_unlock_all(p):
    raw = p.get("level")
    level = 3
    if raw not in (None, "", "max"):
        try:
            level = max(1, min(3, int(raw)))
        except (TypeError, ValueError):
            level = 3
    return "unlock_all_skills", {"level": str(level)}


@server_action("clear_monsters", "清理怪物")
def _s_clear_monsters(p):
    return "clear_monsters", {"radius": _int(p, "radius", default=0, minimum=0, maximum=100)}


@server_action("recall_pets", "召回宠物")
def _s_recall_pets(p):
    return "recall_pets", {}


@server_action("drop_item", "丢一件物品到地上")
def _s_drop_item(p):
    args = {}
    name = _opt_text(p, "name", "item", "item_name")
    if name:
        args["name"] = name
    elif p.get("item_id") not in (None, ""):
        args["item_id"] = _int(p, "item_id", minimum=0)
    else:
        raise GMError("缺少物品名或物品 ID")
    args["count"] = _int(p, "count", "quantity", default=1, minimum=1, maximum=1000)
    return "drop_item", args


@server_action("give_bundle", "批量生成物品")
def _s_give_bundle(p):
    items = p.get("items")
    if not isinstance(items, list) or not items:
        raise GMError("items 必须是非空数组")
    if len(items) > 40:
        raise GMError("一次最多 40 个物品")
    return "give_bundle", {"items": items}


def register(name: str, message: str, params: str = "", group: str = "gm"):
    def wrapper(fn):
        SUPPORTED[name] = Action(fn, message, params, group)
        return fn
    return wrapper


def unsupported(name: str, hint: str):
    UNSUPPORTED[name] = hint


# --------------------------------------------------------------------- helpers
def _int(p: dict, *names, default=None, minimum=None, maximum=None) -> int:
    for name in names:
        if name in p and p[name] not in (None, ""):
            try:
                value = int(p[name])
            except (TypeError, ValueError):
                raise GMError(f"{name} 必须是整数")
            if minimum is not None and value < minimum:
                raise GMError(f"{name} 不能小于 {minimum}")
            if maximum is not None and value > maximum:
                raise GMError(f"{name} 不能大于 {maximum}")
            return value
    if default is None:
        raise GMError(f"缺少参数 {names[0]}")
    return default


def _text(p: dict, *names, required=True, default="") -> str:
    for name in names:
        value = p.get(name)
        if isinstance(value, str) and value.strip():
            return value.strip()
    if required:
        raise GMError(f"缺少参数 {names[0]}")
    return default


def _opt_text(p: dict, *names) -> str:
    return _text(p, *names, required=False)


def _player_prefix(p: dict, *extra_keys) -> str:
    name = _opt_text(p, "player", "target", *extra_keys)
    return f"{name} " if name else ""


# ----------------------------------------------------------------- GM actions
@register("set_level", "已请求设置等级", "level:int")
def _level(p):
    return f"@LEVEL {_int(p, 'level', 'value', minimum=1, maximum=65535)}"


@register("set_hero_level", "已请求设置英雄等级", "level:int, player?:str")
def _hero_level(p):
    return f"@LEVELHERO {_player_prefix(p)}{_int(p, 'level', minimum=1, maximum=65535)}"


@register("add_exp", "Crystal 无加经验命令，请改用 set_level", "value:int")
def _exp(p):
    raise GMError("Crystal 只有 @LEVEL（设置等级），没有加经验命令；请用 set_level")


@register("add_gold", "已请求发放金币", "amount:int")
def _gold(p):
    return f"@GIVEGOLD {_player_prefix(p)}{_int(p, 'amount', 'gold', 'value', minimum=1)}"


@register("add_pearls", "已请求发放元宝", "amount:int")
def _pearls(p):
    return f"@GIVEPEARLS {_player_prefix(p)}{_int(p, 'amount', 'value', minimum=1)}"


@register("add_credit", "已请求发放积分", "amount:int")
def _credit(p):
    return f"@GIVECREDIT {_player_prefix(p)}{_int(p, 'amount', 'value', minimum=1)}"


@register("give_item", "已请求生成物品", "name:str")
def _make(p):
    return f"@MAKE {_text(p, 'name', 'item', 'item_name')}"


@register("give_bundle", "已请求批量生成物品", "items:[{name,count?}]")
def _bundle(p):
    items = p.get("items") or []
    if not isinstance(items, list) or not items:
        raise GMError("items 必须是非空数组")
    if len(items) > 40:
        raise GMError("一次最多 40 个物品")
    out = []
    for row in items:
        if isinstance(row, str):
            out.append(f"@MAKE {row}")
        elif isinstance(row, dict):
            out.append(f"@MAKE {_text(row, 'name', 'item')}")
        else:
            raise GMError("items 元素必须是字符串或对象")
    return out


@register("spawn_monster", "已请求生成怪物", "name:str, count?:int")
def _mob(p):
    name = _text(p, 'name', 'monster', 'monster_name')
    count = _int(p, 'count', 'amount', default=1, minimum=1, maximum=50)
    return f"@MOB {name}" + (f" {count}" if count > 1 else "")


@register("recall_pets", "已请求收回召唤物", "name?:str")
def _recall_mob(p):
    return f"@RECALLMOB {_opt_text(p, 'name', 'monster') or '鸡'}"


@register("clear_monsters", "已请求清理怪物", "")
def _clear_mob(p):
    return "@CLEARMOB"


@register("learn_skill", "已请求授予技能", "name:str, level?:int")
def _skill(p):
    name = _text(p, 'name', 'skill', 'spell')
    level = _int(p, 'level', default=3, minimum=1, maximum=3)
    return f"@GIVESKILL {name} {level}"


@register("unlock_all_skills", "已请求授予全部技能（分批发往服务器）", "level?:int")
def _unlock(p):
    level = _int(p, 'level', default=3, minimum=1, maximum=3)
    return [f"@GIVESKILL {name} {level}" for name in PLAYER_SPELLS]


@register("delete_skill", "已请求删除技能", "name:str, player?:str")
def _delete_skill(p):
    skill = _text(p, 'name', 'skill', 'spell')
    player = _opt_text(p, 'player', 'target')
    return f"@DELETESKILL {skill}" + (f" {player}" if player else "")


@register("teleport", "已请求原地传送", "x:int, y:int")
def _move(p):
    return f"@MOVE {_int(p, 'x', minimum=0, maximum=1000)} {_int(p, 'y', minimum=0, maximum=1000)}"


@register("map_move", "已请求切换地图", "map:str, x?:int, y?:int")
def _map(p):
    name = _text(p, 'map', 'name', 'map_name')
    x, y = p.get('x'), p.get('y')
    if x is not None and y is not None:
        return f"@MAPMOVE {name} {int(x)} {int(y)}".replace(" ", " ", 1)
    return f"@MAP {name}"


@register("move_to_player", "已请求传送到玩家身边", "name:str")
def _recall(p):
    return f"@RECALL {_text(p, 'name', 'player', 'target')}"


@register("goto_player", "已请求移动到玩家位置", "name:str")
def _goto(p):
    return f"@GOTO {_text(p, 'name', 'player', 'target')}"


@register("kill_player", "已请求击杀玩家", "name:str")
def _kill(p):
    return f"@KILL {_text(p, 'name', 'player', 'target')}"


@register("observe_player", "已请求观察玩家", "name:str")
def _observe(p):
    return f"@OBSERVE {_text(p, 'name', 'player', 'target')}"


@register("summon_hero", "已请求召唤英雄", "")
def _summon_hero(p):
    return "@SUMMONHERO"


@register("toggle_superman", "已请求切换无敌", "")
def _superman(p):
    return "@SUPERMAN"


@register("toggle_gamemaster", "已请求切换 GM 模式", "")
def _gamemaster(p):
    return "@GAMEMASTER"


@register("toggle_allow_trade", "已请求切换交易许可", "")
def _allow_trade(p):
    return "@ALLOWTRADE"


@register("toggle_ride", "已请求切换坐骑", "")
def _ride(p):
    return "@RIDE"


@register("set_rider_appearance", "已请求切换坐骑外观（RIDE 开关）", "")
def _rider(p):
    return "@RIDE"


@register("set_light", "已请求设置光照", "light:int")
def _light(p):
    return f"@SETLIGHT {_int(p, 'light', 'value', minimum=0, maximum=255)}"


@register("set_hair", "已请求设置发型", "hair?:int")
def _hair(p):
    hair = p.get('hair')
    return "@HAIR" + (f" {int(hair)}" if hair is not None else "")


@register("set_deco", "已请求放置装饰物", "image:int")
def _deco(p):
    return f"@DECO {_int(p, 'image', 'value')}"


@register("set_flag", "已请求设置标记", "flag:int")
def _flag(p):
    return f"@SETFLAG {_int(p, 'flag', 'value')}"


@register("set_timer", "已请求设置计时器", "key:str, seconds:int, type:int")
def _timer(p):
    return f"@SETTIMER {_text(p, 'key')} {_int(p, 'seconds', minimum=1)} {_int(p, 'type', default=0, minimum=0, maximum=255)}"


@register("set_quest", "已请求设置任务", "quest:str, state:int, player?:str")
def _quest(p):
    return f"@SETQUEST {_text(p, 'quest', 'name')} {_int(p, 'state', 'value')}"


@register("trigger", "已请求触发事件", "name:str, player?:str")
def _trigger(p):
    return f"@TRIGGER {_text(p, 'name')}" + (f" {_text(p, 'player')}" if p.get('player') else "")


@register("find_target", "已请求探测周围目标", "")
def _find(p):
    return "@FIND"


@register("query_time", "已请求服务器时间", "")
def _time(p):
    return "@TIME"


@register("roll_dice", "已请求掷骰", "")
def _roll(p):
    return "@ROLL"


@register("target_info", "已请求查看目标信息", "x?:int, y?:int")
def _info(p):
    if p.get('x') is not None and p.get('y') is not None:
        return f"@INFO {int(p['x'])} {int(p['y'])}"
    return "@INFO"


@register("clear_bag", "已请求清空背包", "")
def _clear_bag(p):
    return "@CLEARBAG"


@register("clear_buffs", "已请求清除增益", "")
def _clear_buffs(p):
    return "@CLEARBUFFS"


@register("expand_warehouse", "已请求扩展仓库（服务端扣金币）", "")
def _storage(p):
    return "@ADDSTORAGE"


@register("expand_backpack80", "已请求扩展背包（服务端扣金币）", "")
def _inventory(p):
    return "@ADDINVENTORY"


@register("revive", "已请求复活", "")
def _revive(p):
    return "@REVIVE"


@register("die", "已请求死亡", "")
def _die(p):
    return "@DIE"


@register("change_gender", "已请求切换性别", "")
def _gender(p):
    return "@CHANGEGENDER"


@register("reload_drops", "已请求重载爆率配置", "")
def _reload_drops(p):
    return "@RELOADDROPS"


@register("reload_npcs", "已请求重载 NPC 配置", "")
def _reload_npcs(p):
    return "@RELOADNPCS"


@register("raw_command", "已发送原始指令", "command:str")
def _raw(p):
    text = _text(p, 'command', 'text', 'message')
    if not text.startswith("@"):
        text = "@" + text
    if len(text) > 200:
        raise GMError("指令过长")
    return text


# --------------------------------------------------- actions with no equivalent
for _name, _hint in {
    "heal": "Crystal 没有回血命令，可用 @SUPERMAN（无敌）或 @REVIVE",
    "open_service": "Crystal 服务端没有随身服务命令",
    "set_title": "Crystal 没有称号命令",
    "set_material_grade": "Crystal 没有材料品级概念",
    "set_point_weights": "Crystal 没有极品点数权重",
    "set_trial_points": "Crystal 没有试炼点",
    "set_daily_count": "Crystal 没有每日次数配置接口",
    "set_damage_multiplier": "Crystal 没有倍数伤害接口",
    "set_potion_saving": "Crystal 没有省药配置接口",
    "set_ring_parameters": "Crystal 没有戒指参数接口",
    "set_auto_reset": "Crystal 没有自动重置接口",
    "set_life_skill": "Crystal 没有生活技能",
    "set_appearance": "Crystal 只有 @HAIR / @RIDE / @DECO",
    "set_colors": "Crystal 没有颜色自定义命令",
    "set_speed": "Crystal 移速由客户端行走动画决定，服务端只能放宽校验，无法催促客户端",
    "set_normal_aggro": "Crystal 没有仇恨接口",
    "reset_class_boosts": "Crystal 没有职业加成系统",
    "automation_preview": "Crystal 没有服务端挂机接口",
    "pause_monster_waves": "Crystal 没有怪物波次系统",
    "resume_monster_waves": "Crystal 没有怪物波次系统",
    "stop_monster_waves": "Crystal 没有怪物波次系统",
    "reset_scene_weights": "Crystal 没有场景权重配置",
    "reset_world_weights": "Crystal 没有世界权重配置",
    "set_world_weight": "Crystal 没有世界权重配置",
    "set_scene_weight": "Crystal 没有场景权重配置",
    "create_challenge_room": "Crystal 没有挑战房间接口",
    "read_equipment": "Crystal 未向客户端暴露装备读取接口",
    "read_equipment_inventory": "Crystal 未向客户端暴露背包读取接口",
    "read_all_storage": "Crystal 未向客户端暴露仓库读取接口",
    "read_native_features": "Crystal 没有原生特性接口",
    "read_monster_tools": "Crystal 没有怪物工具接口",
    "read_fireworks_state": "Crystal 没有礼花系统",
    "read_online_shop": "Crystal 没有在线商城接口",
    "add_online_shop_item": "Crystal 没有在线商城接口",
    "remove_online_shop_item": "Crystal 没有在线商城接口",
    "edit_equipment_properties": "Crystal 未暴露装备属性写入接口",
    "write_equipment_affixes": "Crystal 未暴露词条写入接口",
    "transfer_identification": "Crystal 没有鉴定系统",
    "clone_equipment": "Crystal 未暴露装备复制接口",
    "undo_equipment": "Crystal 未暴露装备撤销接口",
    "batch_lock_equipment": "Crystal 没有装备锁定接口",
    "equipment_stock_operation": "Crystal 没有装备库存接口",
    "equipment_stock_batch": "Crystal 没有装备库存接口",
    "craft_recipe": "Crystal 没有合成配方接口",
    "open_chests": "Crystal 没有宝箱接口",
    "apply_class_template": "Crystal 没有职业模板系统",
    "write_equipment_affixes_batch": "Crystal 未暴露词条写入接口",
}.items():
    unsupported(_name, _hint)


# ------------------------------------------------------------------- backend
class CrystalBackend:
    """Unified backend: server admin socket (preferred) + optional chat proxy.

    Order of dispatch for execute():
      1. actions implemented in the Crystal server (GmCommands.cs) -> admin socket
      2. actions expressible as @commands -> proxy injection (needs a live client)
      3. local-only actions (backup/diagnose/feedback)
      4. everything else -> explicit "not available" error
    """

    def __init__(self, root=None, listen=("127.0.0.1", 7500),
                 upstream=("127.0.0.1", 7000), gm_password: str | None = None,
                 gm_socket=None, gm_key: str | None = None, client_dir=None):
        self.root = Path(root) if root else Path.cwd()
        self.proxy = CrystalProxy(listen=listen, upstream=upstream, gm_password=gm_password)
        self.catalogs = {"items": [], "monsters": [], "skills": [], "maps": [],
                         "fireworks": [], "events": []}
        self._started_at = 0.0
        self._gm_socket = gm_socket            # (host, port) or None
        self._gm_key = gm_key or ""
        self._client = None                    # CrystalClient | False when unavailable
        self._next_retry = 0.0                 # back-off before retrying a failed socket
        self._catalog_loaded = False
        self._auto_state: dict = {"running": False, "paused": False, "loot": False,
                                  "attack": False, "mode": "", "started_at": 0.0}
        self._auto_cfg: dict = {}           # last full automation config from the panel
        self._loot_types: dict | None = None
        self._loot_thread = threading.Thread(target=self._loot_loop, name="gm-loot", daemon=True)
        self._loot_thread.start()
        self._client_dir = Path(client_dir) if client_dir else (
            Path(__file__).resolve().parent.parent.parent / "Build" / "Client" / "Release")
        BACKUP_DIR.mkdir(parents=True, exist_ok=True)

    # ---------------------------------------------------------- admin socket
    @property
    def socket_enabled(self) -> bool:
        return bool(self._gm_socket and self._gm_key)

    def _socket(self):
        """Lazily connect to the Crystal admin socket; returns None when unusable."""
        if not self.socket_enabled:
            return None
        if self._client:
            return self._client
        # a failed connection is retried after a short back-off (the server may restart)
        if self._client is False and time.time() < self._next_retry:
            return None
        host, port = self._gm_socket
        try:
            self._client = CrystalClient(host, port, self._gm_key).connect()
            log.info("已连接服务端管理接口 %s:%s", host, port)
        except GmApiUnavailable as exc:
            log.info("服务端管理接口不可用：%s", exc)
            self._client = False
            self._next_retry = time.time() + 5.0
        return self._client or None

    # ---------------------------------------------------------- life cycle
    def start_proxy(self) -> dict:
        try:
            self.proxy.start()
        except OSError as exc:
            raise GMError(f"代理端口启动失败：{exc}")
        self._started_at = time.monotonic()
        return self.refresh(message=f"代理已监听 {self.proxy.status()['listen']}，请让游戏客户端连接到该地址")

    def connect(self) -> dict:
        # Direct mode never touches the chat proxy: those are two independent transports.
        if self.socket_enabled:
            if self._socket() is None:
                raise GMError("服务端管理接口连接失败：请确认服务端已启动、StartGMService=True、GMServiceKey 一致（面板每 5 秒自动重试）")
            return self.refresh()

        if not self.proxy.status()["listening"]:
            self.start_proxy()
        snap = self.refresh()
        if not snap["connected"]:
            raise GMError("代理已就绪，但游戏客户端尚未接入；请把客户端连接地址改为代理端口")
        return snap

    def close(self) -> None:
        self.proxy.stop()

    # ------------------------------------------------------------ snapshot
    def refresh(self, message: str | None = None) -> dict:
        data: dict | None = None
        client = self._socket()
        if client is not None:
            try:
                data = client.snapshot()
            except GmApiUnavailable as exc:
                log.debug("socket snapshot failed: %s", exc)
                self._client = False
                self._next_retry = time.time() + 2.0
            except GmApiError as exc:
                # the socket is alive, there is just no actor to report yet
                if not self._catalog_loaded:
                    self._load_catalog()
                data = {}
                try:
                    data["rates"] = client.call("rates")
                except (GmApiError, GmApiUnavailable):
                    pass
                return self._socket_snapshot(data, str(exc), connected=False)
            else:
                return self._socket_snapshot(data, message)

        status = self.proxy.status()
        connected = bool(status["connected"]) and status["stage"] == "game"
        player = {
            "name": "Crystal", "job": 0,
            "level": status.get("level"), "exp": status.get("exp") or 0,
            "max_exp": status.get("max_exp") or 0,
            "hp": status.get("hp"), "max_hp": None,
            "mp": status.get("mp"), "max_mp": None,
            "gold": status.get("gold"), "bound_gold": 0,
            "map_id": status.get("map_id"), "map_title": status.get("map_title") or "",
            "x": status.get("x"), "y": status.get("y"), "bag_free": None,
        }
        return {
            "connected": connected,
            "stage": status["stage"],
            "player": player,
            "rates": (data or {}).get("rates") or {},
            "automation": self._automation_summary(),
            "automation_config": self._automation_config(),
            "class_boosts": {}, "combat_skills": {},
            "gm_enabled": bool(status.get("gm_enabled")),
            "actor_identity": ["crystal", status.get("map_id"), None],
            "message": message or ("已连接 Crystal 会话" if connected else
                                   ("服务端管理接口未连接（检查 StartGMService 与 GMServiceKey）"
                                    if self.socket_enabled else "等待游戏客户端接入代理")),
            "proxy": status,
        }

    def _socket_snapshot(self, data: dict, message: str | None = None, connected: bool = True) -> dict:
        player = (data or {}).get("player") or {}
        if not self._catalog_loaded:
            self._load_catalog()
        return {
            "connected": connected,
            "stage": "game",
            "mode": "socket",
            "player": player,
            "rates": (data or {}).get("rates") or {},
            "automation": self._automation_summary(bag_free=player.get("bag_free")),
            "automation_config": self._automation_config(),
            "class_boosts": (data or {}).get("class_boosts") or {},
            "combat_skills": {},
            "gm_enabled": True,
            "actor_identity": ["crystal", player.get("map_id"), player.get("name")],
            "message": message or (f"已连接服务端管理接口（{player.get('name', '?')}）" if connected
                                   else "服务端管理接口已连接，等待角色进入游戏"),
            "proxy": self.proxy.status(),
        }

    def ensure_catalog(self) -> None:
        """Load the item/monster/skill catalog once, when the admin socket is available."""
        if not self._catalog_loaded and self._socket() is not None:
            self._load_catalog()

    def _loot_type_map(self) -> dict:
        """Item name -> ItemType, used by the client to bucket drops."""
        if self._loot_types is not None:
            return self._loot_types
        types: dict[str, int] = {}
        for row in self.catalogs.get("items") or []:
            name = row.get("name")
            if isinstance(name, str) and name and name not in types:
                try:
                    types[name] = int(row.get("type") or 0)
                except (TypeError, ValueError):
                    types[name] = 0
        self._loot_types = types
        return types

    def _write_loot_rules(self) -> None:
        """Publish the panel's loot rules to Build/Client/Release/gm-loot.json."""
        if not self._loot_types and self._socket() is not None:
            self._load_catalog()
        cfg = self._auto_cfg or {}
        def flag(key, default=True):
            value = cfg.get(key, default)
            return bool(default if value is None else value)
        try:
            radius = int(cfg.get("loot_radius") or 2)
        except (TypeError, ValueError):
            radius = 2
        try:
            min_grade = int(cfg.get("min_quality") or 0)
        except (TypeError, ValueError):
            min_grade = 0
        rules = {
            "radius": max(0, min(6, radius)),
            "gold": flag("pick_gold"),
            "whitelist_only": bool(cfg.get("whitelist_only")),
            "whitelist": [s for s in (cfg.get("whitelist") or []) if isinstance(s, str) and s.strip()],
            "blacklist": [s for s in (cfg.get("blacklist") or []) if isinstance(s, str) and s.strip()],
            "min_grade": max(0, min(5, min_grade)),
            "buckets": {
                "potion": flag("pick_potions"),
                "material": flag("pick_materials"),
                "book": flag("pick_skill_books"),
                "equipment": flag("pick_equipment"),
            },
            "types": self._loot_type_map(),
        }
        path = self._client_dir / "gm-loot.json"
        try:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(json.dumps(rules, ensure_ascii=False), encoding="utf-8")
            log.info("已写入拾取规则 %s（%d 条物品类型）", path, len(rules["types"]))
        except OSError as exc:
            log.warning("写入拾取规则失败：%s", exc)

    def _load_catalog(self) -> None:
        client = self._socket()
        if client is None:
            return
        try:
            data = client.catalog() or {}
        except (GmApiError, GmApiUnavailable):
            return
        self.catalogs = {
            "items": data.get("items") or [],
            "monsters": data.get("monsters") or [],
            "skills": data.get("skills") or [],
            "maps": data.get("maps") or [],
            "fireworks": data.get("fireworks") or [],
            "events": data.get("events") or [],
            "affixes": data.get("affixes") or [],
            "awakes": data.get("awakes") or [],
            "quality_names": data.get("quality_names") or [],
        }
        self._catalog_loaded = True
        self._loot_types = None

    # ------------------------------------------------------------- execute
    def execute(self, action: str, **params) -> dict:
        if not isinstance(action, str) or not action:
            raise GMError("缺少 action")

        local = self._local_action(action, params)
        if local is not None:
            return local

        server = SERVER_ACTIONS.get(action)
        if server is not None and self._socket() is not None:
            return self._execute_server(action, server[0](params), server[1])

        spec = SUPPORTED.get(action)
        if spec is None and server is not None:
            raise GMError(f"{action} 需要服务端管理接口（请开启 StartGMService 并配置 GMServiceKey）")
        if spec is None:
            hint = UNSUPPORTED.get(action)
            if hint:
                raise GMError(f"{action} 未适配：{hint}")
            raise GMError(f"未知动作 {action}")

        commands = spec.build(params)
        if isinstance(commands, str):
            commands = [commands]
        commands = [c for c in commands if c]
        if not commands:
            raise GMError("没有生成任何指令")
        for command in commands:
            try:
                self.proxy.inject_chat(command)
            except ProxyError as exc:
                raise GMError(str(exc))
            if len(commands) > 1:
                time.sleep(0.02)

        time.sleep(0.3 if len(commands) == 1 else 0.5)
        snap = self.refresh(message=f"{spec.message}（{commands[0]}{'…' if len(commands) > 1 else ''}）")
        return {
            "message": snap["message"],
            "command": commands[0],
            "commands": commands,
            "count": len(commands),
            "confirmed": None,
            "snapshot": snap,
        }

    def _execute_server(self, action: str, call: tuple, hint: str) -> dict:
        client = self._socket()
        if client is None:
            raise GMError(f"{action} 需要服务端管理接口（请开启 StartGMService 并配置 GMServiceKey）")
        op, args = call
        try:
            data = client.execute(op, **args)
        except GmApiError as exc:
            raise GMError(str(exc))
        except GmApiUnavailable as exc:
            self._client = False
            self._next_retry = time.time() + 2.0
            raise GMError(f"服务端管理接口断开：{exc}")

        if op in ("configure_class_boosts", "set_attack_speed"):
            self._write_client_settings(int(args.get("attack_interval_ms") or 0),
                                        int(args.get("move_speed") or 0))

        message = (data or {}).get("message") or hint
        snap = self.refresh(message=message)
        return {
            "message": message,
            "command": op,
            "result": data,
            "confirmed": True,
            "snapshot": snap,
        }

    def _merge_client_settings(self, updates: dict) -> None:
        """Merge keys into the client's gm-settings.ini (read by GameScene.GmPollLocalSettings)."""
        path = self._client_dir / "gm-settings.ini"
        current: dict[str, str] = {}
        try:
            if path.exists():
                for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
                    if "=" in line:
                        key, _, value = line.partition("=")
                        current[key.strip()] = value.strip()
        except OSError:
            pass
        current.update({k: str(v) for k, v in updates.items()})
        try:
            path.parent.mkdir(parents=True, exist_ok=True)
            # Let Python translate "\n" to the platform line ending exactly once;
            # writing "\r\n" in text mode produced "\r\r\n" on Windows.
            text = "".join(str(k) + "=" + str(v) + "\n" for k, v in current.items())
            path.write_text(text, encoding="utf-8")
            log.info("已写入客户端设置 %s", path)
        except OSError as exc:
            log.warning("写入客户端设置失败：%s", exc)

    def _write_client_settings(self, attack_ms: int, move_level: int) -> None:
        # AnimSpeed is in hundredths (180 = 1.8x); 1.0 when movement is off.
        anim = 100 + min(200, move_level * 20) if move_level > 0 else 100
        self._merge_client_settings({"AttackSpeed": attack_ms, "MoveSpeed": move_level, "AnimSpeed": anim})

    def reset_client_automation(self) -> None:
        """Turn automation off when the panel starts, so a previous run cannot keep attacking."""
        self._merge_client_settings({"AutoLoot": 0, "AutoAttack": 0})

    def _automation(self, cfg: dict, note: str = "挂机配置已更新") -> dict:
        loot = bool(cfg.get("loot_enabled", self._auto_state.get("loot")))
        attack = bool(cfg.get("attack_enabled", self._auto_state.get("attack")))
        # Loot is taken by the panel through the admin socket so the full rule set
        # (affixes, identification, awakening, per-item limits) can be applied; the
        # client only keeps its attack automation.
        self._merge_client_settings({"AutoLoot": 0, "AutoAttack": 1 if attack else 0})

        state = self._auto_state
        state["loot"], state["attack"] = loot, attack
        if loot or attack:
            state["running"] = True
            state["paused"] = False
            state["mode"] = "combat_loot" if attack else "loot"
            state["started_at"] = state.get("started_at") or time.time()
        elif not state.get("paused"):
            state["running"] = False
            state["mode"] = ""
            state["started_at"] = 0.0

        enabled = [name for name, on in (("自动拾取", loot), ("自动打怪", attack)) if on]
        message = f"{note}：{'、'.join(enabled)}已开启" if enabled else f"{note}：自动功能已关闭"
        snap = self.refresh(message=message)
        return {"message": message, "confirmed": True, "automation": {"loot": loot, "attack": attack},
                "snapshot": snap}

    def _automation_config(self) -> dict:
        return {"loot_enabled": bool(self._auto_state.get("loot")),
                "attack_enabled": bool(self._auto_state.get("attack"))}

    def _automation_summary(self, bag_free=None) -> dict:
        state = self._auto_state
        running = bool(state.get("running"))
        mode = state.get("mode") or ""
        if not running:
            status = "就绪，点击上方「开始打怪 + 拾取」或「仅自动拾取」即可直接启动。"
        elif state.get("paused"):
            status = "已暂停"
        elif mode == "combat_loot":
            status = "自动打怪 + 自动拾取运行中"
        else:
            status = "仅自动拾取运行中（不会攻击任何目标）"
        return {
            "running": running,
            "paused": bool(state.get("paused")),
            "mode": mode,
            "status": status,
            "loot": bool(state.get("loot")),
            "attack": bool(state.get("attack")),
            "started_at": state.get("started_at") or 0.0,
            "bag_free": bag_free,
        }

    # ------------------------------------------------------------ loot engine
    BUCKET_FLAGS = {"potion": "pick_potions", "material": "pick_materials",
                    "book": "pick_skill_books", "equipment": "pick_equipment"}

    @staticmethod
    def _bucket_of(item_type: int) -> str:
        if item_type in (13, 15, 17, 27):
            return "potion"
        if item_type in (14, 16, 18, 33):
            return "material"
        if item_type == 20:
            return "book"
        if item_type in (1, 2, 4, 5, 6, 7, 8, 9, 10, 11, 12, 19, 22, 23, 24, 25, 26):
            return "equipment"
        return ""

    @staticmethod
    def _match_name(pattern, name: str) -> bool:
        pat = (pattern or "").strip().lower()
        if not pat:
            return False
        text = (name or "").lower()
        if "*" not in pat and "?" not in pat:
            return pat == text or pat in text
        return fnmatch.fnmatchcase(text, pat)

    def _loot_accept(self, row: dict, cfg: dict, bag_counts: dict) -> bool:
        """Apply the panel's loot rules to one scanned ground item."""
        name = row.get("name") or ""
        if row.get("kind") == "gold":
            return bool(cfg.get("pick_gold", True))
        if not row.get("mine", True) or not row.get("can_gain", True):
            return False
        if any(self._match_name(p, name) for p in (cfg.get("blacklist") or [])):
            return False

        whitelisted = any(self._match_name(p, name) for p in (cfg.get("whitelist") or []))
        if cfg.get("whitelist_only") and not whitelisted:
            return False

        bucket = self._bucket_of(int(row.get("type") or 0))
        if not whitelisted:
            flag = self.BUCKET_FLAGS.get(bucket)
            if flag and cfg.get(flag) is False:
                return False
            min_grade = int(cfg.get("min_quality") or 0)
            if bucket == "equipment" and min_grade and int(row.get("grade") or 0) < min_grade:
                return False

        ident = cfg.get("identification_filter") or "any"
        identified = bool(row.get("identified", True))
        if ident == "identified" and not identified:
            return False
        if ident == "unidentified" and identified:
            return False

        min_affix = int(cfg.get("min_affix_count") or 0)
        if min_affix and int(row.get("affix_count") or 0) < min_affix:
            return False

        requirements = cfg.get("affix_requirements") or []
        if requirements:
            stats = {int(a.get("stat", -1)): int(a.get("value") or 0)
                     for a in (row.get("affixes") or []) if isinstance(a, dict)}
            for req in requirements:
                if not isinstance(req, dict):
                    continue
                stat = int(req.get("type", -1))
                low = int(req.get("min_value") or 0)
                high = int(req.get("max_value") if req.get("max_value") is not None else 65535)
                value = stats.get(stat)
                if value is None or value < low or value > high:
                    return False

        potentials = cfg.get("potential_ids") or []
        if potentials:
            try:
                wanted = {int(x) for x in potentials}
            except (TypeError, ValueError):
                wanted = set()
            if wanted and int(row.get("awake") or 0) not in wanted:
                return False

        limits = cfg.get("item_limits") or {}
        if limits:
            item_id = row.get("item_id")
            limit = limits.get(str(item_id))
            if limit is not None:
                held = int(bag_counts.get(str(item_id)) or 0)
                if held >= int(limit):
                    return False

        return True

    def _loot_loop(self) -> None:
        while True:
            try:
                state = self._auto_state
                if state.get("running") and state.get("loot") and not state.get("paused"):
                    self._loot_tick()
            except Exception as exc:
                log.debug("挂机拾取失败：%s", exc)
            time.sleep(0.8)

    def _loot_tick(self) -> int:
        client = self._socket()
        if client is None:
            return 0
        cfg = self._auto_cfg or {}
        try:
            radius = int(cfg.get("loot_radius") or 2)
        except (TypeError, ValueError):
            radius = 2
        radius = max(1, min(6, radius))
        try:
            data = client.execute("loot_scan", radius=radius) or {}
        except (GmApiError, GmApiUnavailable) as exc:
            log.debug("loot_scan 失败：%s", exc)
            return 0

        rows = data.get("items") or []
        if not rows:
            return 0
        bag_counts = {str(k): v for k, v in (data.get("bag_counts") or {}).items()}
        bag_free = data.get("bag_free")
        picked = 0
        picked_names: list[str] = []
        for row in rows:
            if picked >= 8 or (bag_free is not None and int(bag_free) <= 0):
                break
            if not self._loot_accept(row, cfg, bag_counts):
                continue
            try:
                client.execute("pickup_item", x=row.get("x"), y=row.get("y"),
                               unique_id=str(row.get("unique_id") or ""))
            except (GmApiError, GmApiUnavailable) as exc:
                log.debug("拾取 %s 失败：%s", row.get("name"), exc)
                continue
            picked += 1
            picked_names.append(str(row.get("friendly") or row.get("name") or "?"))
            item_id = row.get("item_id")
            if item_id is not None:
                key = str(item_id)
                bag_counts[key] = int(bag_counts.get(key) or 0) + int(row.get("count") or 1)
            if bag_free is not None:
                bag_free = int(bag_free) - 1
        if picked:
            log.info("按规则拾取 %d 件地面物品：%s", picked, "、".join(picked_names))
        return picked

    # ------------------------------------------------------------- user plans
    def _plans_load(self) -> dict:
        try:
            data = json.loads(PLANS_FILE.read_text(encoding="utf-8"))
            if isinstance(data, dict):
                return data
        except (OSError, ValueError):
            pass
        return {}

    def _plans_save(self, data: dict) -> None:
        try:
            STATE_DIR.mkdir(parents=True, exist_ok=True)
            PLANS_FILE.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
        except OSError as exc:
            raise GMError(f"写入方案文件失败：{exc}")

    def _plans_view(self) -> dict:
        data = self._plans_load()
        def rows(key):
            group = data.get(key)
            if not isinstance(group, dict):
                return []
            return [dict(value, name=name) for name, value in sorted(group.items())
                    if isinstance(value, dict)]
        return {"bookmarks": rows("bookmarks"), "profiles": rows("profiles")}

    def _plans_action(self, action: str, params: dict) -> dict:
        data = self._plans_load()
        for key in ("bookmarks", "profiles"):
            if not isinstance(data.get(key), dict):
                data[key] = {}

        if action == "list_user_plans":
            view = self._plans_view()
            return {"message": f"收藏 {len(view['bookmarks'])} 个地点、{len(view['profiles'])} 套方案",
                    "plans": view, "snapshot": self.refresh()}

        if action == "save_bookmark":
            name = _text(params, "name")
            snap = self.refresh()
            player = snap.get("player") or {}
            if not snap.get("connected") or not player.get("map_id"):
                raise GMError("请先连接游戏并进入地图，再收藏当前位置")
            data["bookmarks"][name] = {
                "map": player.get("map_id"),
                "map_title": player.get("map_title") or "",
                "x": player.get("x"),
                "y": player.get("y"),
                "note": _opt_text(params, "note"),
                "saved_at": datetime.now().isoformat(timespec="seconds"),
            }
            self._plans_save(data)
            return {"message": f"已收藏地点「{name}」", "plans": self._plans_view(), "snapshot": snap}

        if action == "save_user_plan":
            name = _text(params, "name")
            snap = self.refresh()
            boosts = snap.get("class_boosts") or {}
            cfg = snap.get("automation_config") or (snap.get("automation") or {}).get("config") or {}
            data["profiles"][name] = {
                "attack_interval_ms": boosts.get("attack_interval_ms") or 0,
                "move_speed": boosts.get("move_speed") or 0,
                "exp_rate": (snap.get("rates") or {}).get("exp") or 1,
                "drop_rate": (snap.get("rates") or {}).get("drop") or 1,
                "loot_enabled": bool(cfg.get("loot_enabled")),
                "attack_enabled": bool(cfg.get("attack_enabled")),
                "saved_at": datetime.now().isoformat(timespec="seconds"),
            }
            self._plans_save(data)
            return {"message": f"已保存方案「{name}」", "plans": self._plans_view(), "snapshot": snap}

        if action == "remove_user_entry":
            group = _opt_text(params, "group") or "profiles"
            if group not in ("bookmarks", "profiles"):
                raise GMError("group 只能是 bookmarks 或 profiles")
            name = _text(params, "name")
            if name not in data[group]:
                raise GMError(f"{group} 中没有「{name}」")
            del data[group][name]
            self._plans_save(data)
            return {"message": f"已删除「{name}」", "plans": self._plans_view(), "snapshot": self.refresh()}

        if action == "apply_user_plan":
            name = _text(params, "name")
            profile = data["profiles"].get(name)
            if not isinstance(profile, dict):
                raise GMError(f"没有名为「{name}」的方案")
            applied = []
            errors = []
            def run(label, act, values):
                try:
                    self.execute(act, **values)
                    applied.append(label)
                except (GMError, GmApiError, GmApiUnavailable) as exc:
                    errors.append(f"{label}：{exc}")
            if profile.get("attack_interval_ms"):
                run("攻速", "set_attack_speed", {"ms": int(profile["attack_interval_ms"])})
            if profile.get("move_speed"):
                run("移速", "configure_class_boosts", {"attack_interval_ms": int(profile.get("attack_interval_ms") or 0),
                                                       "move_speed": int(profile["move_speed"])})
            if profile.get("exp_rate"):
                run("经验倍率", "set_exp_rate", {"multiplier": int(profile["exp_rate"])})
            if profile.get("drop_rate"):
                run("爆率", "set_drop_rate", {"multiplier": int(profile["drop_rate"])})
            if profile.get("loot_enabled") or profile.get("attack_enabled"):
                run("挂机", "configure_automation", {"config": {
                    "loot_enabled": bool(profile.get("loot_enabled")),
                    "attack_enabled": bool(profile.get("attack_enabled")),
                }})
            message = f"已应用方案「{name}」：{'、'.join(applied)}" if applied else f"方案「{name}」没有可应用的设置"
            if errors:
                message += "；失败：" + "；".join(errors)
            return {"message": message, "applied": applied, "errors": errors,
                    "plans": self._plans_view(), "snapshot": self.refresh()}

        return {"message": f"未知方案操作：{action}", "plans": self._plans_view()}

    # --------------------------------------------------------- local actions
    def _local_action(self, action: str, params: dict):
        if action in LOCAL_PLAN_ACTIONS:
            return self._plans_action(action, params)
        if action in ("configure_automation", "configure_automation_hot"):
            cfg = params.get("config") if isinstance(params.get("config"), dict) else params
            self._auto_cfg.update(cfg or {})
            self._write_loot_rules()
            # Saving rules must never restart automation that the user stopped: the
            # switches only take effect while a run is already in progress.
            if not self._auto_state.get("running") or self._auto_state.get("paused"):
                snap = self.refresh(message="规则已保存（当前未挂机，开关保持不变）")
                return {"message": "规则已保存（当前未挂机，开关保持不变）", "confirmed": True,
                        "automation": {"loot": False, "attack": False}, "snapshot": snap}
            return self._automation(cfg or {}, note="挂机规则已热更新")
        if action == "start_automation":
            # mode "loot" = pick up only; anything else attacks as well.
            mode = str(params.get("mode") or "combat_loot")
            cfg = params.get("config") if isinstance(params.get("config"), dict) else {}
            loot = bool(cfg.get("loot_enabled", True))
            attack = mode != "loot"
            note = "已开始挂机（打怪 + 拾取）" if attack else "已开始挂机（仅自动拾取）"
            return self._automation({"loot_enabled": loot, "attack_enabled": attack}, note=note)
        if action == "stop_automation":
            self._auto_state["paused"] = False
            self._auto_state["resume"] = None
            return self._automation({"loot_enabled": False, "attack_enabled": False}, note="已停止挂机")
        if action == "pause_automation":
            if not self._auto_state.get("running"):
                raise GMError("当前没有在挂机")
            self._auto_state["resume"] = {"loot": self._auto_state.get("loot"),
                                          "attack": self._auto_state.get("attack")}
            self._auto_state["paused"] = True
            result = self._automation({"loot_enabled": False, "attack_enabled": False}, note="已暂停挂机")
            self._auto_state["running"] = True
            self._auto_state["paused"] = True
            return result
        if action == "resume_automation":
            resume = self._auto_state.get("resume") or {"loot": True, "attack": False}
            return self._automation({"loot_enabled": bool(resume.get("loot")),
                                     "attack_enabled": bool(resume.get("attack"))}, note="已继续挂机")
        if action == "backup":
            return self._backup(params)
        if action == "list_backups":
            return {"message": f"共 {len(self._backups())} 个本地备份", "backups": self._backups(),
                    "snapshot": self.refresh()}
        if action == "restore_backup":
            return self._restore(params)
        if action in ("enable_gm", "disable_gm"):
            message = ("直连模式通过服务端管理接口操作，本来就具备全部权限，"
                       "不需要游戏内 GM 模式（gm_enabled 恒为 true）")
            return {"message": message, "confirmed": True, "snapshot": self.refresh(message=message)}
        if action == "diagnose":
            return self._diagnose()
        if action == "feedback":
            return self._feedback(params)
        return None

    def _backup(self, params: dict) -> dict:
        stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
        payload = {"created": stamp, "snapshot": self.refresh(), "params": params}
        path = BACKUP_DIR / f"crystal-{stamp}.json"
        path.write_text(json.dumps(payload, ensure_ascii=False, indent=1), encoding="utf-8")
        return {"message": f"已保存本地快照 {path.name}", "path": str(path),
                "files": len(self._backups()), "snapshot": self.refresh()}

    def _backups(self) -> list[dict]:
        rows = []
        for path in sorted(BACKUP_DIR.glob("crystal-*.json"), reverse=True):
            try:
                meta = json.loads(path.read_text(encoding="utf-8"))
                snap = meta.get("snapshot") or {}
                rows.append({"name": path.name, "created": meta.get("created", ""),
                             "level": snap.get("player", {}).get("level"),
                             "map": snap.get("player", {}).get("map_title", "")})
            except (OSError, ValueError):
                continue
        return rows[:50]

    def _restore(self, params: dict) -> dict:
        name = _text(params, "name", "file")
        path = (BACKUP_DIR / name).resolve()
        if BACKUP_DIR.resolve() not in path.parents or not path.is_file():
            raise GMError("找不到该备份")
        snap = json.loads(path.read_text(encoding="utf-8")).get("snapshot") or {}
        return {"message": "Crystal 服务端没有回档接口，备份仅作对照；面板快照已回放到备份时点",
                "restored": name, "snapshot": snap if snap.get("connected") is not None else self.refresh()}

    def _diagnose(self) -> dict:
        status = self.proxy.status()
        upstream_ok, upstream_error = False, None
        try:
            with socket.create_connection((self.proxy.upstream[0], self.proxy.upstream[1]), timeout=1.5):
                upstream_ok = True
        except OSError as exc:
            upstream_error = str(exc)
        checks = [
            {"name": "代理监听", "ok": status["listening"], "detail": status["listen"]},
            {"name": "客户端接入", "ok": bool(status["client"]), "detail": status["client"] or "未接入"},
            {"name": "已进入游戏", "ok": status["stage"] == "game", "detail": status["stage"]},
            {"name": "GM 授权", "ok": bool(status["gm_enabled"]), "detail": "已注入 @LOGIN" if status["gm_enabled"] else "未授权"},
            {"name": "上游服务端可达", "ok": upstream_ok, "detail": upstream_error or status["upstream"]},
        ]
        summary = "全部正常" if all(c["ok"] for c in checks) else "存在异常项"
        return {"message": f"诊断完成：{summary}", "checks": checks, "proxy": status,
                "capabilities": self.capabilities(), "snapshot": self.refresh()}

    def _feedback(self, params: dict) -> dict:
        text = _text(params, "message", "text", "content")
        path = BACKUP_DIR / "feedback.jsonl"
        with path.open("a", encoding="utf-8") as stream:
            stream.write(json.dumps({"at": datetime.now().isoformat(timespec="seconds"), "text": text},
                                    ensure_ascii=False) + "\n")
        return {"message": "已记录反馈", "path": str(path), "snapshot": self.refresh()}

    # ---------------------------------------------------------- capabilities
    def capabilities(self) -> dict:
        socket_ok = bool(self.socket_enabled)
        supported = set(SUPPORTED) | set(LOCAL_PLAN_ACTIONS)
        unsupported = dict(UNSUPPORTED)
        for name in LOCAL_PLAN_ACTIONS:
            unsupported.pop(name, None)
        if socket_ok:
            supported |= set(SERVER_ACTIONS)
            for name in SERVER_ACTIONS:
                unsupported.pop(name, None)
        return {
            "modes": {"socket": socket_ok, "proxy": bool(self.proxy.status()["listening"])},
            "server_actions": sorted(SERVER_ACTIONS) if socket_ok else [],
            "supported": sorted(supported),
            "unsupported": unsupported,
            "groups": {name: sorted(a for a, s in SUPPORTED.items() if s.group == name)
                       for name in sorted({s.group for s in SUPPORTED.values()})},
            "params": {name: spec.params for name, spec in sorted(SUPPORTED.items())},
        }
