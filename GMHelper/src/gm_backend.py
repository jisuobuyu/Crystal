'''Version-checked local GM backend for BackMir 3.11.01 FullVersion@704.'''

from __future__ import annotations
import ctypes as C
from contextlib import nullcontext
from ctypes import wintypes as W
import hashlib
import json
import logging
from pathlib import Path
import re
import socket
import struct
import threading
import time
from win32_memory import (ProcessMemory, processes, modules, k32, _check)
from gm_transport import ClientTransport
from gm_backup import create_backup
from gm_presets import (UserPlans, capture_plan, plan_operations, validate_plan, BOOST_KEYS)
from gm_diagnostics import diagnose, feedback_bundle
from gm_restore import BackupManager
from content_catalog import (query as query_content, material_bundle, suit_bundle, point_probabilities)
from gm_extensions import ServerExtensions, SummonLifecycleBusy
from rate_extensions import RateExtensions, default_rates
from game_world import GameWorld, decode_quality
from game_navigation import GameNavigation
from game_actions import GameActions
from automation import Automation, distance
from monster_waves import MonsterWaves, validate_wave_config
from fireworks import fireworks_catalog
from events import (catalog_events, event_capability, EVENT_DESCRIPTION)
from game_services import (read_repair, read_client_repair, REPAIR_OPERATION, REPAIR_MODES)
from client_services import (open_identify, read_warehouse, read_expanded_warehouse)
from storage_extensions import StorageExtensions, default_storage
from monster_rules import affix_spawn_plan
from class_boosts import (ClassBoostExtensions, default_boosts, HOOKS as BOOST_HOOKS)
from attack_speed_boost import (validate_attack_interval, MIN_ATTACK_INTERVAL_MS, MAX_ATTACK_INTERVAL_MS)
CLIENT_SHA = '296ffd484090bf8b1f5b09a65f9bba82ca071e4e6fb39c4783572c3d718c6967'
SERVER_SHA = '53dd301ebe8c9cc763f1d649231f46ecf4b9a714b318d907e18fa211854c4e69'
BASE = 4194304

class GMError(RuntimeError):
    pass

def _number(value, minimum, maximum, label):
    if isinstance(value, bool):
        raise GMError(label + '需要填写整数')
    try:
        result = int(value)
    except (TypeError, ValueError):
        raise GMError(label + '需要填写整数') from None
    if str(value).strip() not in (str(result), '+' + str(result)) and not isinstance(value, int):
        raise GMError(label + '需要填写整数')
    if not minimum <= result <= maximum:
        raise GMError(f'{label}范围是 {minimum}–{maximum}')
    return result

def _words(low, high):
    return high << 16 | low

class MEMORY_BASIC_INFORMATION(C.Structure):
    _fields_ = [('BaseAddress', C.c_void_p), ('AllocationBase', C.c_void_p), ('AllocationProtect', W.DWORD), ('RegionSize', C.c_size_t), ('State', W.DWORD), ('Protect', W.DWORD), ('Type', W.DWORD)]

k32.VirtualQueryEx.argtypes = [W.HANDLE, C.c_void_p, C.POINTER(MEMORY_BASIC_INFORMATION), C.c_size_t]
k32.VirtualQueryEx.restype = C.c_size_t
k32.OpenFileMappingW.argtypes = [W.DWORD, W.BOOL, W.LPCWSTR]
k32.OpenFileMappingW.restype = W.HANDLE
k32.MapViewOfFile.argtypes = [W.HANDLE, W.DWORD, W.DWORD, W.DWORD, C.c_size_t]
k32.MapViewOfFile.restype = C.c_void_p
k32.UnmapViewOfFile.argtypes = [C.c_void_p]
k32.UnmapViewOfFile.restype = W.BOOL
k32.CreateMutexW.argtypes = [C.c_void_p, W.BOOL, W.LPCWSTR]
k32.CreateMutexW.restype = W.HANDLE

def _singleplayer_endpoint():
    handle = _check(k32.OpenFileMappingW(4, False, 'bm_smem'), '未找到单机服务端，请进入单机角色')
    view = None
    try:
        view = _check(k32.MapViewOfFile(handle, 4, 0, 0, 32), '读取单机连接信息失败')
        text = C.string_at(view, 32).split(b'\x00', 1)[0].decode('ascii')
        match = re.fullmatch('127\\.0\\.0\\.1:(\\d+)@?', text)
        if not match:
            raise GMError('助手只支持本机单机模式')
        port = int(match.group(1))
        if not 1 <= port <= 65535:
            raise GMError('单机连接端口异常')
    finally:
        if view:
            k32.UnmapViewOfFile(view)
        k32.CloseHandle(handle)
    return port

def _verify_loopback(client_pid, server_pid, port):
    api = C.WinDLL('iphlpapi', use_last_error=True).GetExtendedTcpTable
    api.argtypes = [C.c_void_p, C.POINTER(W.DWORD), W.BOOL, W.ULONG, C.c_int, W.ULONG]
    api.restype = W.DWORD
    size = W.DWORD(0)
    api(None, C.byref(size), False, 2, 5, 0)
    data = C.create_string_buffer(size.value)
    code = api(data, C.byref(size), False, 2, 5, 0)
    if code:
        raise GMError('无法核对游戏的本机连接')
    count = struct.unpack_from('<I', data.raw)[0]
    if 4 + count * 24 > size.value:
        raise GMError('连接信息格式异常')
    client_ok, server_ok = False, False
    for index in range(count):
        state, local_ip, local_port, remote_ip, remote_port, pid = struct.unpack_from('<6I', data.raw, 4 + 24 * index)
        local = socket.inet_ntoa(struct.pack('<I', local_ip))
        remote = socket.inet_ntoa(struct.pack('<I', remote_ip))
        if pid == server_pid and state == 2 and socket.ntohs(local_port & 65535) == port and local == '127.0.0.1':
            server_ok = True
        if pid != client_pid:
            continue
        if state == 5:
            if local == remote == '127.0.0.1':
                if socket.ntohs(remote_port & 65535) == port:
                    client_ok = True
    if not client_ok or not server_ok:
        raise GMError('未确认客户端连接本机单机服务端，已停止连接')

def _read_gm_env(memory):
    """Read only the named gmcode setting from the game's own environment."""

    try:
        query = C.WinDLL('ntdll').NtQueryInformationProcess
    except (OSError, AttributeError):
        raise GMError('无法读取当前服务端授权配置，已停止授权') from None
    query.argtypes = [W.HANDLE, C.c_int, C.c_void_p, W.ULONG, C.POINTER(W.ULONG)]
    query.restype = W.LONG
    returned = W.ULONG()
    if C.sizeof(C.c_void_p) == 4:
        class PROCESS_BASIC_INFORMATION(C.Structure):
            _fields_ = [('ExitStatus', W.LONG), ('PebBaseAddress', C.c_void_p), ('AffinityMask', C.c_size_t), ('BasePriority', W.LONG), ('UniqueProcessId', C.c_size_t), ('InheritedFromUniqueProcessId', C.c_size_t)]

        info = PROCESS_BASIC_INFORMATION()
        status = query(memory.handle, 0, C.byref(info), C.sizeof(info), C.byref(returned))
        peb_address = info.PebBaseAddress
        expected_length = C.sizeof(info)
    else:
        peb = C.c_size_t()
        status = query(memory.handle, 26, C.byref(peb), C.sizeof(peb), C.byref(returned))
        peb_address = peb.value
        expected_length = C.sizeof(peb)
    if not status < 0 and returned.value == expected_length:
        if peb_address:
            if not 0 < peb_address <= 4294967276:
                raise GMError('无法读取当前服务端授权配置，已停止授权')
    params = memory.u32(peb_address + 16)
    if not 0 < params <= 4294967220:
        raise GMError('无法读取服务端授权设置')
    environment = memory.u32(params + 72)
    if 0 < environment <= 4294967294:
        if environment & 1:
            raise GMError('无法读取服务端授权设置')
    mbi = MEMORY_BASIC_INFORMATION()
    if k32.VirtualQueryEx(memory.handle, environment, C.byref(mbi), C.sizeof(mbi)) != C.sizeof(mbi):
        raise GMError('无法读取服务端授权设置')
    region_base = mbi.BaseAddress or 0
    region_end = region_base + mbi.RegionSize
    if mbi.State == 4096 and not mbi.Protect & 257:
        if 0 < region_base:
            if region_base <= environment:
                if not environment < region_end <= 4294967296:
                    raise GMError('无法读取服务端授权设置')
    available = min(65536, region_end - environment) & -2
    if available < 4:
        raise GMError('无法读取服务端授权设置')
    text = memory.read(environment, available).decode('utf-16-le', errors='replace')
    if '\x00\x00' not in text:
        raise GMError('服务端授权设置不完整，已停止授权')
    text = text.split('\x00\x00', 1)[0]
    for entry in text.split('\x00'):
        key, sep, value = entry.partition('=')
        if not sep:
            continue
        if not key.casefold() == 'gmcode':
            continue
        return region_end

from equipment_affixes import (read_equipment, validate_edit, SCHEMA_SCRIPT_SHA256)
from affix_extensions import OPERATION as AFFIX_OPERATION
from equipment_native import (EquipmentNativeBroker, validate_item_edit, validate_identify, validate_transfer, validate_clone, read_stock_inventory, validate_stock_operation, read_codec_keys, read_storage_inventory, validate_storage_transfer, make_crafting_request, make_talent_stone_request, TALENT_STONE_RECIPES)
from player_damage_boost import validate_damage_percent
from equipment_workbench import EquipmentHistory
from native_features import NativeFeatures, SUPPORTED_ACTIONS as NATIVE_ACTIONS

class BackMirGM:
    def __init__(self, game_root):
        self.root = Path(game_root).resolve()
        self.client = self.server = self.transport = None
        self.extensions = None
        self.rates = None
        self._rate_warning = ''
        self.class_boosts = None
        self._boost_warning = ''
        self._movement_native_identity = None
        self._previous_location = None
        self.storage = None
        self.affix_broker = None
        self.native_features = None
        self.equipment_history = EquipmentHistory()
        self._recording_undo = False
        self.client_info = self.server_info = None
        self.pid = self.server_pid = None
        self._lock = threading.RLock()
        self._mutex = None
        self._backup_path = None
        self._settings = {}
        self.world = self.navigation = self.actions = None
        self.automation = Automation(self.root, self)
        self.monster_waves = MonsterWaves(self)
        self.user_plans = UserPlans(self.root)
        self._automation_read_failures = 0
        self.catalogs = {name: [] for name in ('items', 'monsters', 'skills', 'maps', 'fireworks', 'events')}
        self.capabilities = ['enable_gm', 'disable_gm', 'backup', 'set_level', 'give_item', 'spawn_monster', 'teleport', 'set_exp_rate', 'set_drop_rate', 'set_life_skill', 'set_quest', 'set_appearance', 'set_colors', 'set_light', 'set_auto_reset', 'set_material_grade', 'set_world_weight', 'set_scene_weight', 'reset_world_weights', 'reset_scene_weights', 'add_exp', 'add_gold', 'heal', 'learn_skill', 'unlock_all_skills', 'show_world_weights', 'show_scene_weights', 'set_speed', 'configure_automation', 'configure_automation_combat', 'automation_preview', 'start_automation', 'stop_automation', 'repair_equipment', 'open_service', 'expand_warehouse', 'configure_class_boosts', 'reset_class_boosts', 'set_attack_speed', 'set_normal_aggro', 'read_equipment', 'write_equipment_affixes']
        self.capabilities.extend(['list_user_plans', 'save_user_plan', 'apply_user_plan', 'save_bookmark', 'remove_user_entry', 'import_user_plans', 'export_user_plans', 'diagnose', 'feedback', 'list_backups', 'restore_backup', 'read_content', 'give_bundle', 'set_point_weights', 'pause_automation', 'resume_automation', 'configure_automation_hot'])
        self.capabilities.extend(['edit_equipment_properties', 'read_native_features', 'set_ring_parameters', *NATIVE_ACTIONS])
        self.capabilities.extend(['batch_lock_equipment', 'identify_equipment', 'undo_equipment', 'transfer_identification'])
        self.capabilities.extend(['read_item_collection', 'set_favorite', 'read_point_weights', 'clone_equipment', 'read_online_shop', 'add_online_shop_item', 'remove_online_shop_item', 'read_equipment_inventory', 'equipment_stock_operation'])
        self.capabilities.append('return_previous_location')
        self.capabilities.extend(['read_monster_tools', 'start_monster_waves', 'stop_monster_waves', 'pause_monster_waves', 'resume_monster_waves'])
        self.capabilities.append('read_fireworks_state')
        self.capabilities.extend(['read_all_storage', 'equipment_storage_transfer', 'set_damage_multiplier', 'identify_equipment_batch', 'craft_recipe', 'set_potion_saving', 'write_equipment_affixes_batch', 'repair_expanded_equipment'])
        self.capabilities.append('equipment_stock_batch')

    def _cv(self, static):
        return self.client_info['base'] + static - BASE

    def _sv(self, static):
        return self.server_info['base'] + static - BASE

    def _switch_root(self, new_root: Path):
        resolved = Path(new_root).resolve()
        if resolved == self.root:
            return
        self.root = resolved
        self.automation = Automation(self.root, self)
        self.user_plans = UserPlans(self.root)

    def _load_catalog(self):
        import sys
        candidates = [self.root / 'assist' / 'catalog.json']
        origin = Path(sys.executable).resolve().parent if getattr(sys, 'frozen', False) else Path(__file__).resolve().parent
        candidates.extend([origin / 'assist' / 'catalog.json', origin / 'catalog.json'])
        meipass = getattr(sys, '_MEIPASS', None)
        if meipass:
            candidates.extend([Path(meipass) / 'assist' / 'catalog.json', Path(meipass) / 'catalog.json'])
        for path in candidates:
            if path.is_file():
                return json.loads(path.read_text(encoding='utf-8'))
        raise GMError('找不到名称目录 catalog.json，请确认已完整解压分享包（保留 assist 文件夹）')

    def _scan_running_games(self):
        by_bin = {}
        access_denied = False
        for pid, name in processes():
            low = name.lower()
            if low not in ('backmir.exe', 'gamesvr.exe'):
                continue
            try:
                module_info = modules(pid)
            except OSError:
                access_denied = True
                continue
            info = module_info.get(low)
            if not info or not info.get('path'):
                continue
            bin_dir = Path(info['path']).resolve().parent
            by_bin.setdefault(bin_dir, {}).setdefault(low, []).append((pid, info, module_info))
        return by_bin, access_denied

    def connect(self):
        with self._lock:
            self.close()
            if self.rates:
                raise GMError('上次倍率入口尚未恢复，请稍后重连；仍失败时重启游戏。')
            if self.class_boosts:
                raise GMError('上次职业强化入口尚未恢复，请稍后重连；仍失败时重启游戏。')
            self._backup_path = None
            self._settings = {}
            self._rate_warning = ''
            self._boost_warning = ''
            self._movement_native_identity = None
            self._previous_location = None
        try:
            by_bin, access_denied = self._scan_running_games()
            target_bin = (self.root / 'Bin').resolve()
            found = by_bin.get(target_bin, {})
            if any((len(found.get(name, [])) != 1 for name in ('backmir.exe', 'gamesvr.exe'))):
                valid_roots = [(bin_dir, pair) for bin_dir, pair in by_bin.items() if len(pair.get('backmir.exe', [])) == 1 if len(pair.get('gamesvr.exe', [])) == 1 if bin_dir.name.lower() == 'bin']
                if len(valid_roots) == 1:
                    detected_bin, found = valid_roots[0]
                    self._switch_root(detected_bin.parent)
                    target_bin = detected_bin
                else:
                    if len(valid_roots) > 1:
                        raise GMError('检测到多个同时运行的单机游戏窗口，请只保留一个游戏窗口后再连接')
                    if access_denied:
                        raise GMError('权限不足（拒绝访问）：游戏可能是以管理员身份运行的，请右键「以管理员身份运行」本助手')
                    if not (self.root / 'Bin' / 'BackMir.exe').is_file():
                        raise GMError(f'未检测到运行中的游戏，且当前目录（{self.root}）下没有 Bin/BackMir.exe。请先启动单机游戏并进入角色，或将本助手放到游戏根目录。')
                    raise GMError('未检测到运行中的单机游戏（BackMir.exe 与 GameSvr.exe）。请先启动游戏并进入角色后再点连接。')
        except Exception as exc:
            self.close()
            if isinstance(exc, GMError):
                raise
            raise GMError(str(exc)) from exc
        for file, expected in ('BackMir.exe', CLIENT_SHA), ('GameSvr.exe', SERVER_SHA):
            file_path = self.root / 'Bin' / file
            if not file_path.is_file():
                raise GMError(f'缺少游戏核心文件：{file_path}')
            actual = hashlib.sha256(file_path.read_bytes()).hexdigest()
            if not actual != expected:
                continue
            raise GMError(f'游戏文件 {file} 与已适配的 3.11.01 FullVersion@704 不一致（当前 {actual[:8]}，预期 {expected[:8]}），请确认使用对应版本游戏客户端')
        self.pid, self.client_info, self.client_modules = found['backmir.exe'][0]
        self.server_pid, self.server_info, self.server_modules = found['gamesvr.exe'][0]
        game = self.client.u32(self._cv(7901724))
        if not game or self.client.u32(game + 376) != 1:
            raise GMError('已检测到游戏，但尚未进入单机角色；请在游戏内登录角色后再点连接')
        _verify_loopback(self.pid, self.server_pid, _singleplayer_endpoint())
        C.set_last_error(0)
        self._mutex = _check(k32.CreateMutexW(None, False, 'Local\\BackMirGM_' + str(self.pid)), '创建助手连接失败')
        if C.get_last_error() == 183:
            k32.CloseHandle(self._mutex)
            self._mutex = None
            raise GMError('这个游戏已经连接另一个 GM 助手，请先关闭它')
        catalog = self._load_catalog()
        if catalog.get('exeSha256') != CLIENT_SHA:
            raise GMError('名称目录 catalog.json 与当前游戏版本不匹配')
        try:
            self.catalogs = {key: list(catalog[key]) for key in ('items', 'monsters', 'skills', 'maps')}
        except Exception as exc:
            self.close()
            if isinstance(exc, GMError):
                raise
            raise GMError(str(exc)) from exc
        try:
            self.catalogs['items'] = [row for row in self.catalogs['items'] if row.get('name', '').strip('?？ ')]
        except Exception as exc:
            self.close()
            if isinstance(exc, GMError):
                raise
            raise GMError(str(exc)) from exc
        try:
            self.catalogs['monsters'] = [row for row in self.catalogs['monsters'] if row['id'] < 10000]
            self.catalogs['fireworks'] = fireworks_catalog(self.catalogs['items'])
            self.catalogs['events'] = catalog_events(self.server.u32(self._sv(6155108)))
        except Exception as exc:
            self.close()
            if isinstance(exc, GMError):
                raise
            raise GMError(str(exc)) from exc
        try:
            self._ids = {key: {row['id'] for row in rows} for key, rows in self.catalogs.items()}
            self.world = GameWorld(self.client, self.client_info['base'], self.catalogs['items'])
            self.navigation = GameNavigation(self.client, self.client_info['base'])
            recovered_rates = self._recover_rates()
            recovered_boosts = self._recover_boosts()
            snapshot = self.refresh()
            snapshot['message'] = '已连接本机单机角色。GM 功能先开启 GM，挂机拾取可直接使用。'
            if recovered_rates:
                snapshot['message'] += ' 已清理上次助手遗留的倍率代码，现为 1 倍；请重新设置倍率。'
            elif self._rate_warning:
                snapshot['message'] += ' 倍率状态尚未确认，请查看角色页提示。'
            if recovered_boosts:
                snapshot['message'] += ' 已恢复上次助手遗留的职业强化入口；强化需重新开启。'
            elif self._boost_warning:
                snapshot['message'] += ' 职业强化入口尚未确认，请查看技能页提示。'
        except Exception as exc:
            self.close()
            if isinstance(exc, GMError):
                raise
            raise GMError(str(exc)) from exc
        return snapshot

    def _player_and_hero(self):
        if not self.client or not self.server or not self.client.alive() or not self.server.alive():
            raise GMError('游戏已退出，请重新连接')
        player = self.client.u32(self._cv(7901792))
        if not player:
            raise GMError('没有活动角色，请进入角色后连接')
        handler = self.client.u32(player + 44)
        if handler == 0 or handler == 4294967295:
            raise GMError('角色尚未完成登录')
        candidates = struct.unpack('<16I', self.server.read(self._sv(6085088), 64))
        hero = None
        for pointer in candidates:
            if not pointer:
                continue
            if self.server.u32(pointer) != self._sv(5884676):
                continue
            if self.server.u32(pointer + 4) != handler:
                continue
            if self.server.u32(pointer + 12) != 1:
                continue
            if hero:
                raise GMError('角色状态不唯一，已停止操作')
            hero = pointer
        if not hero:
            raise GMError('角色尚未在本机服务端就绪，请稍后重新连接')
        return player, hero, handler

    def refresh(self):
        with self._lock:
            pass
        try:
            player, hero, handler = self._player_and_hero()
            name = self.client.read(player + 108, 20).split(b'\x00', 1)[0].decode('gbk', errors='replace')
            level = struct.unpack('<H', self.client.read(player + 188, 2))[0]
            job = self.client.u8(player + 1886)
            if 1 <= level <= 85:
                if job not in range(4):
                    raise GMError('当前角色状态不符合版本布局，已停止操作')
        except GMError:
            raise
        except Exception as exc:
            raise GMError('读取角色状态失败：' + str(exc)) from exc
        try:
            stats = {key: self.client.u32(player + offset) for key, offset in {'max_hp': 164, 'hp': 168, 'max_mp': 172, 'mp': 176, 'max_exp': 180, 'exp': 184, 'gold': 2152, 'bound_gold': 2156}.items()}
            skill_data = self.server.u32(hero + 17056)
            first_id = (2, 29, 56, 83)[job]
        except GMError:
            raise
        except Exception as exc:
            raise GMError('读取角色状态失败：' + str(exc)) from exc
        stats['skills'] = [{'id': row['id'], 'level': self.server.u8(skill_data + (row['id'] - first_id) * 8 + 4)} for row in self.catalogs['skills'] if row['job'] == job] if skill_data else []
        boosts = self._boost_status((player, hero, handler))
        try:
            try:
                pass
            except OSError:
                stats['life_skills'] = None
        except GMError:
            raise
        except Exception as exc:
            raise GMError('读取角色状态失败：' + str(exc)) from exc
        finally:
            if not None:
                pass
            return
        try:
            try:
                stats['life_skills'] = [{'index': index, 'level': self.server.u8(hero + offset), 'experience': struct.unpack('<H', self.server.read(hero + offset + 2, 2))[0]} for index, offset in enumerate((17234, 17238, 17242, 17246, 17250))]
            except OSError:
                stats['life_skills'] = None
        except GMError:
            raise
        except Exception as exc:
            raise GMError('读取角色状态失败：' + str(exc)) from exc
        finally:
            if not None:
                pass
            return
        combat = self._combat_state(player, hero, job, stats['skills'], boosts=boosts)
        stats['native_move_speed'] = self.client.u8(player + 135)
        stats['move_speed'] = boosts['move_speed'] if boosts.get('verified') is True and type(boosts.get('move_speed')) is int else boosts['move_speed'] if 1 <= boosts['move_speed'] <= 10 else stats['native_move_speed']
        repair = read_repair(self.server, hero, self.catalogs['items'])
        repair['client'] = read_client_repair(self.client, player, self.catalogs['items'], self.client_info['base'])
        expanded = read_expanded_warehouse(self.client, self.client_info['base'])
        storage = self.storage.snapshot(hero, handler) if self.storage else default_storage()
        pages = self.server.u8(hero + 386)
        player_pages = self.client.u8(player + 2808)
        expanded.update(pages=pages, player_pages=player_pages, authorized=storage['active'], remote=storage)
        if 0 <= pages <= 6:
            if player_pages != pages:
                expanded['verified'] = False
                expanded['warning'] = '扩展仓库页数尚未同步或不符合当前版本，请刷新后操作。'
            elif storage.get('warning'):
                expanded['warning'] = storage['warning']
        # FIXME(rec): 此处字节码为编译器生成的异常表收尾（SWAP 2 / CALL 2 / POP_TOP），反编译器误还原为调用，已移除
        return {'connected': True, 'gm_enabled': bool(self.server.u8(hero + 372)), 'actor_identity': (player, hero, handler), 'previous_location': dict(self._previous_location['location']) if self._previous_location and tuple(self._previous_location['identity']) == (player, hero, handler) else None, 'pid': self.pid, 'server_pid': self.server_pid, 'player': {'name': name, 'id': handler, 'level': level, 'job': job, 'job_name': ('战士', '法师', '道士', '刺客')[job], **stats}, 'capabilities': list(self.capabilities), 'settings': dict(self._settings), 'combat_skills': combat['skills'], 'combat_status': combat.get('warning', ''), 'rates': self._rate_status(hero, handler), 'class_boosts': boosts, 'events_status': event_capability(self.server.u32(self._sv(6155108))), 'services': {'repair': repair, 'warehouse': read_warehouse(self.client, self.client_info['base']), 'expanded_warehouse': expanded}, 'backup_path': str(self._backup_path) if self._backup_path else None, 'automation': self.automation.snapshot(), 'automation_config': dict(self.automation.config), 'monster_waves': self.monster_waves.snapshot()}

    def _release_rates(self):
        '''Keep ownership until cleanup succeeds; retry transient patch failures.'''

        if not self.rates:
            return
        failure = None
        for _ in range(3):
            try:
                self.rates.close()
                self.rates = None
            except Exception as exc:
                failure = exc
                continue
            return
        self._rate_warning = '倍率入口尚未完全恢复，当前生效值未知；请稍后重连。'
        raise GMError(self._rate_warning + ' ' + str(failure)) from failure

    def _recover_rates(self):
        """Called only after this connection holds the game's exclusive mutex."""

        if self.rates:
            self._release_rates()
        _, hero, handler = self._player_and_hero()
        try:
            self.rates = RateExtensions(self.server_pid, self.server_info['base'], hero, handler)
            recovered = self.rates.recover_owned()
            self._rate_warning = ''
            if recovered:
                logging.info('已识别并清理本助手遗留的倍率代码；原版入口已恢复，倍率为 1。')
        except Exception as exc:
            self._rate_warning = str(exc)
            try:
                self._release_rates()
            except Exception:
                logging.exception('重连时遗留倍率入口恢复失败')
            if self.rates:
                raise GMError('倍率清理尚未完成，已保留恢复状态；请重启游戏后再连接。') from exc
        return recovered

    def _rate_status(self, hero, handler):
        try:
            if self.rates:
                return self.rates.snapshot(hero, handler)
            native = self.server.read(self._sv(RateExtensions.EXP_SITE), 5) == RateExtensions.EXP_ORIGINAL and self.server.read(self._sv(RateExtensions.DROP_ENTRY), 5) == RateExtensions.DROP_ORIGINAL
            if native:
                return default_rates()
            warning = getattr(self, '_rate_warning', '') or '倍率入口存在未识别修改，当前生效值未知；请重启游戏后重连。'
        except Exception as exc:
            warning = '倍率入口尚未验证：' + str(exc)
        return {**default_rates(), 'verified': False, 'warning': warning}

    def _release_boosts(self):
        owner = getattr(self, 'class_boosts', None)
        if owner is None:
            return
        failure = None
        for _ in range(3):
            try:
                owner.close()
                self.class_boosts = None
                self._boost_warning = ''
            except Exception as exc:
                failure = exc
                continue
            return
        self._boost_warning = '职业强化入口尚未完全恢复，状态未确认；请稍后重连。'
        raise GMError(self._boost_warning + ' ' + str(failure)) from failure

    def _recover_boosts(self):
        '''Only after exclusive mutex ownership; unknown entries remain untouched.'''

        if getattr(self, 'class_boosts', None):
            self._release_boosts()
        player, hero, handler = self._player_and_hero()
        try:
            self.class_boosts = ClassBoostExtensions(self.pid, self.client_info['base'], self.server_pid, self.server_info['base'], player, hero, handler, summon_cleanup=self._drain_boost_summons, summon_start=self._start_boost_summons)
            recovered = self.class_boosts.recover_owned()
            self._boost_warning = ''
            if recovered:
                logging.info('已完整识别并恢复本助手遗留的职业强化入口。')
        except Exception as exc:
            self._boost_warning = str(exc)
            if getattr(self, 'class_boosts', None):
                try:
                    self._release_boosts()
                except Exception as cleanup:
                    self._boost_warning = str(exc) + '；' + str(cleanup)
                    raise GMError(self._boost_warning) from exc
            self._boost_warning = str(exc)
        return recovered

    def _start_boost_summons(self, owner):
        return self._summon_lifecycle_request(owner, 253)

    def _drain_boost_summons(self, owner):
        return self._summon_lifecycle_request(owner, 252)

    def _summon_lifecycle_request(self, owner, operation):
        '''Initialize/drain sidecar slots on the original native request thread.'''

        identity = owner.actors['client'], owner.actors['server'], owner.handler
        if self._player_and_hero() != identity:
            raise GMError('召唤清理角色已切换，不会对新角色发送请求')
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        header = owner.pages['server'] + owner.DATA_OFFSET
        self.extensions.bind_summon_cleanup(header)
        try:
            deadline = time.monotonic() + 3
            try:
                self._extended(operation, expected_identity=identity)
                self.extensions.unbind_summon_cleanup()
                return
            except SummonLifecycleBusy:
                if time.monotonic() >= deadline:
                    raise
                time.sleep(0.02)
            finally:
                self.extensions.unbind_summon_cleanup()
        finally:
            self.extensions.unbind_summon_cleanup()

    def _boost_status(self, identity):
        try:
            owner = getattr(self, 'class_boosts', None)
            if owner:
                return owner.snapshot(identity)
            for spec in BOOST_HOOKS:
                memory = self.server if spec.side == 'server' else self.client
                address = self._sv(spec.va) if spec.side == 'server' else self._cv(spec.va)
                if memory.read(address, len(spec.original)) == spec.original:
                    continue
                raise OSError(getattr(self, '_boost_warning', '') or '职业强化入口存在未识别修改')
            return default_boosts()
        except Exception as exc:
            return {**default_boosts(), 'verified': False, 'warning': str(exc)}

    def _current_boost_parameters(self, before):
        state = before.get('class_boosts') or {}
        if state.get('verified') is True:
            if any((key not in state for key in BOOST_KEYS)):
                raise GMError(state.get('warning') or '当前强化参数状态未完整确认，请重新连接')
        try:
            pass
        except ValueError as exc:
            raise GMError('当前强化参数状态无效，请重新连接：' + str(exc)) from exc
        try:
            validate_plan({'boosts': {key: state[key] for key in BOOST_KEYS}})
        except ValueError as exc:
            raise GMError('当前强化参数状态无效，请重新连接：' + str(exc)) from exc
        return state

    def _configure_boosts(self, before, params):
        identity = tuple(before['actor_identity'])
        self._require_actor(before)
        self._current_boost_parameters(before)
        no_durability = params.get('no_durability', False)
        warrior_fire = params.get('warrior_fire', False)
        no_mana = params.get('no_mana', False)
        no_skill_cooldown = params.get('no_skill_cooldown', False)
        no_potion_cost = params.get('no_potion_cost', (before.get('class_boosts') or {}).get('no_potion_cost', False))
        ring_values = {key: params.get(key, False) for key in ('ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport', 'normal_damage')}
        ring_values['normal_aggro'] = params.get('normal_aggro', (before.get('class_boosts') or {}).get('normal_aggro', False))
        ring_parameters = params.get('ring_parameters', (before.get('class_boosts') or {}).get('ring_parameters', {}))
        if ring_parameters is None:
            ring_parameters = {}
        if any((type(v) is not bool for v in (no_durability, warrior_fire, no_mana, no_skill_cooldown, no_potion_cost, *ring_values.values()))):
            raise GMError('职业强化开关设置无效')
        limit = _number(params.get('summon_limit', 0), 0, 15, '召唤数量上限')
        interval = validate_attack_interval(_number(params.get('attack_interval_ms', 0), 0, MAX_ATTACK_INTERVAL_MS, '攻击与施法间隔'))
        move_speed = _number(params.get('move_speed', (before.get('class_boosts') or {}).get('move_speed', 0)), 0, 10, '持续移动速度')
        damage_percent = validate_damage_percent(_number(params.get('damage_percent', (before.get('class_boosts') or {}).get('damage_percent', 0)), 0, 10000, '人物伤害百分比'))
        job = before['player']['job']
        if warrior_fire:
            if job != 0:
                raise GMError('刀刀烈火仅适用于战士')
            if not any((row['id'] == 6 and row['level'] > 0 for row in before['player']['skills'])):
                raise GMError('请先学习本职业的烈火剑法，再开启刀刀烈火')
        if limit and job != 2:
            raise GMError('召唤数量强化仅适用于道士')
        owner = getattr(self, 'class_boosts', None)
        if owner and (owner.actors['client'], owner.actors['server'], owner.handler) != identity:
            self._release_boosts()
            owner = None
        if owner is None:
            self._recover_boosts()
            owner = self.class_boosts
            if owner is None:
                raise GMError(self._boost_warning or '职业强化入口尚未确认')
        with self.automation.preserve_gm_action():
            if move_speed and self._movement_native_identity != identity:
                self._restore_native_movement(before, owner)
            state = owner.configure(no_durability=no_durability, warrior_fire=warrior_fire, no_mana=no_mana, summon_limit=limit, attack_interval_ms=interval, move_speed=move_speed, no_skill_cooldown=no_skill_cooldown, ring_parameters=ring_parameters, damage_percent=damage_percent, no_potion_cost=no_potion_cost, **ring_values)
        self._require_actor(before)
        snapshot = self.refresh()
        actual = snapshot.get('class_boosts') or {}
        if actual.get('verified') is not True:
            raise GMError(actual.get('warning') or '职业强化最终读回尚未确认，请重新连接')
        expected = {'no_durability': no_durability, 'warrior_fire': warrior_fire, 'no_mana': no_mana, 'summon_limit': limit, 'attack_interval_ms': interval, 'move_speed': move_speed, 'no_skill_cooldown': no_skill_cooldown, 'ring_parameters': ring_parameters, 'damage_percent': damage_percent, 'no_potion_cost': no_potion_cost, **ring_values}
        if any((actual.get(key) != value for key, value in expected.items())):
            raise GMError('职业强化最终读回与请求不一致，请查看当前生效状态')
        if interval == (before.get('class_boosts') or {}).get('attack_interval_ms', 0):
            if no_skill_cooldown != (before.get('class_boosts') or {}).get('no_skill_cooldown', False):
                self.automation._next_skill_at = 0.0
        logging.info('GM action=configure_class_boosts flags=%s', {key: actual[key] for key in expected})
        if actual['active']:
            return {'message': '职业强化已按两端原生入口读回确认。', 'snapshot': snapshot}
        return {'message': '职业强化已关闭，原版入口已恢复。', 'snapshot': snapshot}

    def _set_normal_aggro(self, before, params):
        """Change the character's aggro option using complete actual read-back."""

        enabled = params.get('enabled')
        if type(enabled) is not bool:
            raise GMError('正常引怪开关设置无效')
        state = self._current_boost_parameters(before)
        if state.get('verified') is not True:
            raise GMError(state.get('warning') or '当前强化状态尚未确认，请重新连接')
        flags = ('no_durability', 'warrior_fire', 'no_mana', 'no_skill_cooldown', 'ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport', 'normal_damage', 'normal_aggro', 'no_potion_cost')
        if any((type(state.get(key)) is not bool for key in flags)):
            raise GMError('当前强化开关状态未完整确认，请重新连接')
        numbers = ('summon_limit', 'attack_interval_ms', 'move_speed', 'damage_percent')
        if any((type(state.get(key)) is not int for key in numbers)):
            raise GMError('当前强化参数状态未完整确认，请重新连接')
        if 0 <= state['summon_limit'] <= 15:
            if 0 <= state['move_speed'] <= 10:
                if state['attack_interval_ms'] != 0:
                    if not MIN_ATTACK_INTERVAL_MS <= state['attack_interval_ms'] <= MAX_ATTACK_INTERVAL_MS:
                        raise GMError('当前强化参数状态无效，请重新连接')
        preserved = {key: state[key] for key in (*flags, *numbers)}
        preserved['ring_parameters'] = state.get('ring_parameters', {})
        validate_damage_percent(state['damage_percent'])
        preserved['normal_aggro'] = enabled
        result = self._configure_boosts(before, preserved)
        actual = result['snapshot']['class_boosts']['normal_aggro']
        result['message'] = '正常引怪已开启，GM 免索敌已关闭，状态已读回确认；其他已生效强化保留。' if actual else '正常引怪已关闭，恢复原版 GM 免索敌，状态已读回确认；其他已生效强化保留。'
        return result

    def _set_attack_speed(self, before, params):
        '''Adjust only this read-back interval, preserving other class boosts.'''

        state = self._current_boost_parameters(before)
        if state.get('verified') is not True:
            raise GMError(state.get('warning') or '当前职业强化状态尚未确认，请重新连接')
        preserved = {key: state.get(key) for key in ('no_durability', 'warrior_fire', 'no_mana', 'summon_limit', 'ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport', 'normal_damage')}
        preserved['move_speed'] = state.get('move_speed', 0)
        preserved['no_skill_cooldown'] = state.get('no_skill_cooldown', False)
        preserved['normal_aggro'] = state.get('normal_aggro', False)
        preserved['ring_parameters'] = state.get('ring_parameters', {})
        preserved['damage_percent'] = state.get('damage_percent', 0)
        preserved['attack_interval_ms'] = params.get('attack_interval_ms', 0)
        result = self._configure_boosts(before, preserved)
        actual = result['snapshot']['class_boosts']['attack_interval_ms']
        if actual:
            result['message'] = f'攻击与施法间隔已设为 {actual} 毫秒（理论约 {1000 / actual:.2f} 次/秒），两端已确认；实际节奏受帧率和动作影响。'
            return result
        result['message'] = '攻击与施法间隔已恢复原版，其他已开启的职业强化和持续移动速度保留。'
        return result

    def _set_movement_speed(self, before, params):
        state = self._current_boost_parameters(before)
        if state.get('verified') is not True:
            raise GMError(state.get('warning') or '当前职业强化状态尚未确认，请重新连接')
        preserved = {key: state.get(key) for key in ('no_durability', 'warrior_fire', 'no_mana', 'summon_limit', 'ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport', 'normal_damage', 'attack_interval_ms')}
        preserved['move_speed'] = _number(params.get('speed'), 0, 10, '持续移动速度')
        preserved['no_skill_cooldown'] = state.get('no_skill_cooldown', False)
        preserved['normal_aggro'] = state.get('normal_aggro', False)
        preserved['ring_parameters'] = state.get('ring_parameters', {})
        preserved['damage_percent'] = state.get('damage_percent', 0)
        if not preserved['move_speed']:
            if self._movement_native_identity != tuple(before['actor_identity']):
                with self.automation.preserve_gm_action():
                    self._restore_native_movement(before, self.class_boosts)
        result = self._configure_boosts(before, preserved)
        actual = result['snapshot']['class_boosts']['move_speed']
        result['message'] = f'移动速度已持续设为 {actual}；切图、换装备后继续生效，其他强化保留。' if actual else '移动速度已恢复原版属性，其他已开启的强化保留。'
        return result

    def _restore_native_movement(self, before, owner):
        '''Migrate the legacy raw speed once, using the native request thread.'''

        identity = self._require_actor(before)
        actual = owner.snapshot() if owner else self._boost_status(identity)
        if actual.get('verified') is not True or actual.get('move_speed') != 0:
            raise GMError(actual.get('warning') or '原生移动属性尚未确认，请先关闭全部强化')
        result = self._extended(251, 0, expected_identity=identity)
        speed = result.get('native_speed') if isinstance(result, dict) else None
        if type(speed) is int:
            if not 0 <= speed <= 255:
                raise GMError('原生移动速度重算结果尚未确认')
        self._wait((lambda snapshot: snapshot['player'].get('native_move_speed') == speed))
        self._require_actor(before)
        self._movement_native_identity = identity

    def _gm_code(self):
        pointer = self.server.u32(self._sv(6156064))
        text = self.server.cstring(pointer, 128, 'ascii') if pointer else _read_gm_env(self.server)
        if not text:
            config = (self.root / 'conf' / 'cfg.ini').read_text(encoding='gbk', errors='replace')
            match = re.search('(?im)^\\s*gmcode\\s*=\\s*([^;\\r\\n]*)', config)
            text = match.group(1).strip() if match else '123456'
        match = re.match('\\s*([+-]?\\d+)', text)
        code = int(match.group(1)) if match else 0
        if not 1 <= code <= 2147483647:
            raise GMError('服务端 GM 授权码无效，已停止授权')
        return code

    def _send(self, operation, parameter=0, expected_identity=None):
        identity = self._player_and_hero()
        if expected_identity is not None and identity != expected_identity:
            raise GMError('角色已切换，已停止向新角色发送操作，请重新选择当前角色')
        _, _, handler = identity
        if not self.transport:
            self.transport = ClientTransport(self.pid, self.client_info['base'], self.client_modules)
        if operation == 27:
            self._stop_for_scene_change('activate_event')
        return self.transport.send(handler, operation, parameter)

    def _game_actions(self):
        if not self.transport:
            self.transport = ClientTransport(self.pid, self.client_info['base'], self.client_modules)
        if not self.actions:
            self.actions = GameActions(self.transport)
        return self.actions

    def read_world(self):
        player, hero, handler = self._player_and_hero()
        weight_attributes = {}
        if self.automation.config.get('only_currently_wearable'):
            try:
                from game_navigation import read_weapon_weight_limit
                weight_attributes = read_weapon_weight_limit(self.server, self.server_info['base'], hero)
            except (OSError, ValueError, RuntimeError):
                weight_attributes = {}
        world = self.world.read(config=self.automation.config, player_attributes=weight_attributes)
        navigation = self.navigation.read()
        if world['handler'] != handler or navigation['scene_ptr'] != world['scene_ptr'] or navigation['map_id'] != world['map_id']:
            raise GMError('场景正在切换，请重新读取')
        current = navigation['player']
        world.update({'x': current['x'], 'y': current['y'], 'hp': current['hp'], 'max_hp': current['max_hp'], 'job': self.client.u8(player + 1886), 'objects': navigation['objects'], 'monsters': [{**row, 'friendly': not row['attackable']} for row in navigation['monsters']], 'moving': current['moving'], 'locked': current['locked'], 'destination': (current['destination_x'], current['destination_y']), 'map_blocked': navigation['map_blocked'], 'width': navigation['width'], 'height': navigation['height']})
        world['bag_signature'] += f':{self.client.u32(player + 2152)}:{self.client.u32(player + 2156)}'
        world['combat_state'] = self._combat_state(player, hero, world['job'])
        stats = {key: self.client.u32(player + offset) for key, offset in {'hp': 168, 'max_hp': 164, 'mp': 176, 'max_mp': 172, 'exp': 184, 'max_exp': 180, 'gold': 2152, 'bound_gold': 2156}.items()}
        stats['level'] = struct.unpack('<H', self.client.read(player + 188, 2))[0]
        try:
            skill_data = self.server.u32(hero + 17056)
            first_id = (2, 29, 56, 83)[world['job']]
        except (OSError, ValueError, RuntimeError):
            world['learned_skills'] = {}
            world['learned_skills_verified'] = False
        world['learned_skills'] = {row['id']: self.server.u8(skill_data + (row['id'] - first_id) * 8 + 4) for row in self.catalogs['skills'] if row['job'] == world['job']} if skill_data else {}
        world['learned_skills_verified'] = bool(skill_data)
        world.update(stats)
        world['stats'] = stats
        world.setdefault('player_attributes', {}).update(level=stats['level'])
        if self.automation.config.get('monster_ranks') or self.automation.config.get('monster_priority') == 'boss':
            from game_navigation import read_monster_ranks
            world['monsters'] = read_monster_ranks(self.server, self.server_info['base'], hero, world['monsters'], map_id=world['map_id'])
        if self.automation.config.get('support_skills'):
            try:
                from combat_skills import read_support_state
                world['support_state'] = read_support_state(self.server, self.server_info['base'], hero, hp=world['hp'], max_hp=world['max_hp'])
            except (OSError, ValueError, RuntimeError) as exc:
                world['support_state'] = {}
                world['support_warning'] = str(exc)
        if self.automation.config.get('summon_target'):
            world['pets'] = self._pet_state((player, hero, handler))
        if self.automation.config.get('fireworks_ids'):
            try:
                from game_world import read_fireworks_state
                world['fireworks_state'] = read_fireworks_state(self.server, self.server_info['base'], hero)
            except (OSError, ValueError, RuntimeError) as exc:
                world['fireworks_state'] = {'verified': False, 'groups': [], 'warning': str(exc)}
        if self._player_and_hero() != (player, hero, handler):
            raise GMError('读取过程中角色发生变化，请重新读取')
        for item in world['items']:
            item['distance'] = distance((world['x'], world['y']), (item['x'], item['y']))
        return world

    def _pet_state(self, identity):
        try:
            owner = getattr(self, 'class_boosts', None)
            if owner and owner.installed:
                state = owner.snapshot(identity)
                if state.get('verified') is not True:
                    raise GMError(state.get('warning') or '召唤数量未确认')
                count = state.get('pet_count')
            else:
                raw = self.server.read(identity[1] + 17072, 12)
                count = sum((bool(pointer) for pointer in struct.unpack('<3I', raw)))
                if self.server.read(identity[1] + 17072, 12) != raw:
                    raise GMError('读取过程中召唤槽发生变化')
            if self._player_and_hero() == identity and type(count) is int:
                if not 0 <= count <= 15:
                    raise GMError('召唤数量或角色未确认')
            return {'verified': True, 'count': count}
        except (OSError, ValueError, RuntimeError) as exc:
            return {'verified': False, 'count': None, 'warning': str(exc)}

    def _combat_state(self, player, hero, job, learned=None, *, boosts=None):
        try:
            from combat_skills import read_combat_state, apply_skill_timing
            if type(job) is not int or job not in range(4):
                raise ValueError('当前职业读取失败')
            if learned is None:
                skill_data = self.server.u32(hero + 17056)
                first_id = (2, 29, 56, 83)[job]
                learned = [{'id': row['id'], 'level': self.server.u8(skill_data + (row['id'] - first_id) * 8 + 4)} for row in self.catalogs['skills'] if row['job'] == job] if skill_data else []
        except (OSError, ValueError, RuntimeError) as exc:
            return {'mp': None, 'job': job, 'skills': [], 'verified': False, 'warning': '自动施法信息尚未确认：' + str(exc)}
        state = read_combat_state(self.client, self.client_info['base'], player, self.catalogs['skills'], learned)
        if boosts is None:
            owner = getattr(self, 'class_boosts', None)
            boosts = owner.snapshot() if owner else {}
        return apply_skill_timing(state, boosts)

    def skill_options(self):
        player, hero, _ = self._player_and_hero()
        return self._combat_state(player, hero, self.client.u8(player + 1886))['skills']

    def stop_actions(self):
        player, _, _ = self._player_and_hero()
        self._game_actions().stop(player)
        self._send(59, 0)
        def cancelled(_):
            _, hero, _ = self._player_and_hero()
            return self.server.u8(hero + 17572) == 0

        self._wait(cancelled)

    def automation_identity(self):
        return self._player_and_hero()

    def automation_feature_support(self):
        keys = ('wearability', 'ground_affixes', 'potential', 'identified', 'monster_ranks', 'store_items', 'supply', 'fireworks', 'route', 'revive_return', 'support_cast')
        result = dict.fromkeys(keys, False)
        try:
            _, hero, _ = self._player_and_hero()
            gm = bool(self.server.u8(hero + 372))
            result.update(wearability=True, ground_affixes=True, support_cast=True, monster_ranks=True, potential=True, identified=True, store_items=gm, supply=gm, fireworks=gm and self.server.u32(self._sv(6155108)) in (0, 1), route=gm, revive_return=gm)
        except (OSError, RuntimeError, ValueError, AttributeError):
            pass
        return result

    def _stop_for_scene_change(self, action):
        reasons = {'teleport': '传送', 'set_quest': '修改任务', 'activate_event': '触发活动'}
        if self.automation.running:
            self.automation.stop(f'{reasons[action]}可能改变场景，挂机已停止；请确认位置后重新启动。')

    def navigate(self, x, y):
        player, _, _ = self._player_and_hero()
        self._game_actions().navigate(player, x, y)

    def attack(self, object_id):
        player, _, _ = self._player_and_hero()
        return self._game_actions().attack(player, object_id)

    def cast_skill(self, skill_id, object_id):
        skill_id = _number(skill_id, 1, 65535, '战斗技能')
        object_id = _number(object_id, 1, 4294967295, '怪物编号')
        player, _, _ = self._player_and_hero()
        return self._game_actions().cast_skill(player, skill_id, object_id)

    def pickup(self, tag):
        _, _, handler = self._player_and_hero()
        self._game_actions()
        self.transport.send_frame(struct.pack('<5I', 20, 1013, 0, handler, tag))

    def approach(self, mob, world):
        x, y = mob['x'], mob['y']
        cells = [(x + dx, y + dy) for dx, dy in ((0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1))]
        cells = point
        walls = self.navigation.read_rect(x - 1, y - 1, x + 1, y + 1)
        occupied = {(row['x'], row['y']) for row in world['objects'] if row['id'] != world['handler'] if row['type'] != 3 if row['hp'] > 0 if row['status'] not in (12, 13, 14)}
        cells = [point for point in cells if point not in walls if point not in occupied]
        if cells:
            return min(cells, key=(lambda point: distance(point, (world['x'], world['y']))))

    def automation_tick(self):
        with self._lock:
            try:
                self.automation.tick()
                self._automation_read_failures = 0
            except (OSError, RuntimeError) as exc:
                self._automation_read_failures += 1
                if self._automation_read_failures >= 3:
                    self.automation.stop('读取场景持续失败，挂机已停止：' + str(exc))
            self.monster_waves.tick()
            return self.refresh()

    def read_monster_wave_state(self):
        from game_navigation import read_server_monsters
        with self._lock:
            before = self.refresh()
            identity = self._require_actor(before)
            state = read_server_monsters(self.server, self.server_info['base'], identity[1])
            self._require_actor(before)
            return {**state, 'actor_identity': identity, 'player_alive': before['player'].get('hp', 0) > 0, 'gm_enabled': before.get('gm_enabled')}

    def spawn_monster_wave(self, params):
        return self.execute('spawn_monster', **params)

    def maintain_rates(self):
        '''Validate temporary rate ownership even with UI auto-refresh off.'''

        with self._lock:
            try:
                pass
            except Exception:
                if self.rates:
                    self.rates.reset()
                if self.storage:
                    try:
                        self.storage.revoke()
                    except Exception:
                        logging.exception('撤销扩展仓库临时授权失败')
                if getattr(self, 'class_boosts', None):
                    try:
                        self._release_boosts()
                    except Exception:
                        logging.exception('撤销职业强化失败')
                        raise
                    raise
            return self.refresh()
        if getattr(self, 'class_boosts', None):
            try:
                self._release_boosts()
            except Exception:
                logging.exception('撤销职业强化失败')
                raise
            raise

    def _wait(self, predicate, timeout=2):
        until = time.monotonic() + timeout
        while True:
            snapshot = self.refresh()
            if predicate(snapshot):
                return snapshot
            if time.monotonic() >= until:
                raise GMError('游戏已收到请求，但尚未确认结果；请查看游戏后再决定是否重试')
            time.sleep(0.05)

    def _catalog_id(self, kind, value):
        result = _number(value, 0, 65535, '条目编号')
        if result not in self._ids[kind]:
            raise GMError('该条目不在当前版本的名称目录中')
        return result

    @staticmethod
    def _inventory_amount(world, item_id, quality=None):
        if not isinstance(world.get('inventory'), list):
            return
        rows = [row for row in world.get('inventory', []) if row.get('id') == item_id]
        total = 0
        for row in rows:
            if quality is not None:
                raw = bytes.fromhex(row.get('raw_item_snapshot', ''))
                if len(raw) != 96:
                    return
                if decode_quality(struct.unpack_from('<H', raw, 84)[0]) != quality:
                    continue
            count = row.get('count')
            if type(count) is not int or count <= 0:
                return
            total += count
        return total

    def _observe_world(self, before, predicate, timeout=2.0):
        deadline = time.monotonic() + timeout
        latest = None
        while time.monotonic() < deadline:
            self._require_actor(before)
            try:
                latest = self.read_world()
                if predicate(latest):
                    return latest, True
            except (OSError, GMError):
                self._require_actor(before)
            time.sleep(0.05)
        return latest, False

    def _extended(self, operation, parameter=0, expected_identity=None):
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        previous = self.extensions.counter()
        self._send(operation, parameter, expected_identity=expected_identity)
        self.extensions.wait(previous, operation)
        if operation == 251:
            return {'native_speed': self.extensions.memory.u32(self.extensions.page + 3852)}
        if operation in (REPAIR_OPERATION, 250):
            return self.extensions.service_result()

    def _require_actor(self, before):
        identity = self._player_and_hero()
        expected_id = (before.get('player') or {}).get('id')
        expected_identity = before.get('actor_identity')
        if identity[2] == expected_id:
            if expected_identity is not None and tuple(expected_identity) != identity:
                raise GMError('角色已切换，操作已停止，不会对新角色执行或扣除材料')
        return identity

    def _read_equipment(self, before):
        schema_path = self.root / 'Script' / 'dog.idx'
        if not schema_path.is_file() or hashlib.sha256(schema_path.read_bytes()).hexdigest() != SCHEMA_SCRIPT_SHA256:
            raise GMError('游戏词缀配置与本版适配不同，暂不能使用词缀编辑；需要重新适配')
        identity = self._require_actor(before)
        equipment = read_equipment(self.server, identity[1], self.server_info['base'], self.catalogs['items'])
        if equipment.get('verified') is not True:
            raise GMError(equipment.get('warning') or '尚未确认本人背包装备，请重新读取')
        if self._require_actor(before) != identity:
            raise GMError('读取装备时角色已变化，请重新连接')
        equipment['actor_identity'] = identity
        return equipment

    def _write_equipment_affixes(self, before, request):
        if not isinstance(request, dict):
            raise GMError('装备词缀修改参数格式错误')
        identity = self._require_actor(before)
        expected_actor = request.get('expected_actor_identity')
        if isinstance(expected_actor, (tuple, list)) and len(expected_actor) == 3:
            if any((type(value) is not int for value in expected_actor)) or tuple(expected_actor) != identity:
                raise GMError('装备列表属于其他角色或旧连接，请重新读取后再修改')
        parameters = {key: value for key, value in request.items() if key != 'expected_actor_identity'}
        equipment = self._read_equipment(before)
        normalized = validate_edit(parameters, equipment)
        if normalized['expected_after_context'] == normalized['expected_context']:
            return {'message': '当前词缀已经符合所选设置，无需修改。', 'confirmed': True, 'equipment': equipment, 'snapshot': before}
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.affix_broker:
            self.affix_broker = EquipmentNativeBroker(self.extensions.memory, self.server_info['base'])
        entry = self.affix_broker.install()
        registry = self._sv(6085088)
        slots = [registry + index * 4 for index, pointer in enumerate(struct.unpack('<16I', self.server.read(registry, 64))) if pointer == identity[1]]
        if len(slots) != 1:
            raise GMError('当前角色归属尚未确认，请重新连接')
        with self.automation.preserve_gm_action(inventory_change=True):
            self._require_actor(before)
            token = self.affix_broker.prepare(identity[1], identity[2], slots[0], normalized)
            try:
                self.extensions.bind_affix_broker(entry)
                self._extended(AFFIX_OPERATION, token, expected_identity=identity)
                result = self.affix_broker.result(token)
                if result.get('status') != 1:
                    raise GMError(result.get('warning') or '词缀修改尚未确认，请重新读取装备')
                current = self._read_equipment(before)
                selected = next((row for row in current['items'] if row['tag'] == normalized['tag']), None)
                expected_records = normalized['expected_after_records']
                fields = ('key', 'value', 'rate', 'dura', 'range')
                canonical = lambda records: sorted((tuple((row[key] for key in fields)) for row in records))
                expected_id = normalized['context_id']
                if normalized.get('initial_context'):
                    expected_id = result.get('created_context_id')
                    pointer = result.get('created_context_pointer')
                    packed = result.get('packed_context')
                    selector = selected.get('selector', {}) if selected else {}
                    previous_raw = bytes.fromhex(normalized['raw_item_snapshot'])
                    current_raw = bytes.fromhex(selector.get('raw_item_snapshot', ''))
                    if type(expected_id) is int:
                        if 1 <= expected_id <= 65535:
                            if type(pointer) is not int or pointer <= 0 or type(packed) is not int or packed != normalized['expected_packed_context'] & 4294901760 | expected_id or selected is None or selected.get('context_pointer') != pointer or selector.get('packed_context') != packed or selector.get('owner') != identity[1] or selector.get('owner_handler') != identity[2] or len(previous_raw) != 96 or len(current_raw) != 96 or previous_raw[:76] != current_raw[:76] or previous_raw[80:] != current_raw[80:]:
                                raise GMError('新建词缀或装备原属性读回与请求不一致，请重新读取；不要重复添加')
                if selected is None or selected['context_id'] != expected_id or canonical(selected['records']) != canonical(expected_records):
                    raise GMError('服务端装备词缀读回与请求不一致，请重新读取；不要重复添加')
            finally:
                self.extensions.unbind_affix_broker()
                self.affix_broker.cancel()
        self._require_actor(before)
        message = '装备词缀已创建并新增' if normalized.get('initial_context') else '装备词缀已修改'
        previous_row = next((row for row in equipment['items'] if row['tag'] == normalized['tag']))
        entry = self._record_equipment('write_equipment_affixes', request, previous_row, selected, identity)
        return {'message': message + '，服务端完整读回已确认；重新穿戴后刷新属性，正常退出游戏保存。', 'confirmed': True, 'equipment': current, 'diff': entry.get('diff') if entry else None, 'snapshot': self.refresh()}

    def _record_equipment(self, action, request, before, after, identity):
        if getattr(self, '_recording_undo', False):
            return
        for row in before, after:
            raw = (row.get('selector') or {}).get('raw_item_snapshot')
            if isinstance(raw, str):
                if not len(raw) != 192:
                    continue
            return
        if not getattr(self, 'equipment_history', None):
            self.equipment_history = EquipmentHistory()
        return self.equipment_history.record(action, request, before, after, identity)

    def _owner_slot(self, identity):
        registry = self._sv(6085088)
        slots = [registry + index * 4 for index, pointer in enumerate(struct.unpack('<16I', self.server.read(registry, 64))) if pointer == identity[1]]
        if len(slots) != 1:
            raise GMError('当前角色归属尚未确认，请重新连接')
        return slots[0]

    def _write_equipment_properties(self, before, request):
        if not isinstance(request, dict):
            raise GMError('装备属性修改参数格式错误')
        identity = self._require_actor(before)
        if tuple(request.get('expected_actor_identity') or ()) != identity:
            raise GMError('装备列表属于其他角色或旧连接，请重新读取')
        equipment = self._read_equipment(before)
        normalized = validate_item_edit({key: value for key, value in request.items() if key != 'expected_actor_identity'}, equipment)
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.affix_broker:
            self.affix_broker = EquipmentNativeBroker(self.extensions.memory, self.server_info['base'])
        entry = self.affix_broker.install()
        with self.automation.preserve_gm_action(inventory_change=True):
            self._require_actor(before)
            token = self.affix_broker.prepare_item(identity[1], identity[2], self._owner_slot(identity), normalized)
            try:
                self.extensions.bind_affix_broker(entry)
                self._extended(AFFIX_OPERATION, token, expected_identity=identity)
                result = self.affix_broker.result(token)
                if result.get('status') != 1:
                    raise GMError(result.get('warning') or '装备修改未确认，请重新读取，不要重复提交')
                current = self._read_equipment(before)
                selected = next((row for row in current['items'] if row['tag'] == normalized['tag']), None)
                properties = (selected or {}).get('properties') or {}
                for key, value in normalized['item_changes'].items():
                    if key == 'remove_requirements':
                        matches = properties.get('require_packed') == 128 and properties.get('require_value') == 0 and properties.get('sex') == 0
                    else:
                        matches = properties.get(key) == value
                    if matches:
                        continue
                    raise GMError('装备属性完整读回与请求不一致，请重新读取，不要重复提交')
            finally:
                self.extensions.unbind_affix_broker()
                self.affix_broker.cancel()
        previous_row = next((row for row in equipment['items'] if row['tag'] == normalized['tag']))
        entry = self._record_equipment('edit_equipment_properties', request, previous_row, selected, identity)
        return {'message': '装备属性已读回确认；重新穿戴后刷新角色属性。', 'confirmed': True, 'equipment': current, 'changes': normalized['item_changes'], 'diff': entry.get('diff') if entry else None, 'upgrade_allocated': normalized.get('upgrade_allocated', {}), 'snapshot': self.refresh()}

    def _identify_equipment(self, before, request):
        if not isinstance(request, dict):
            raise GMError('鉴定参数格式错误')
        identity = self._require_actor(before)
        if tuple(request.get('expected_actor_identity') or ()) != identity:
            raise GMError('装备列表属于旧角色，请重新读取')
        equipment = self._read_equipment(before)
        normalized = validate_identify({key: value for key, value in request.items() if key != 'expected_actor_identity'}, equipment)
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.affix_broker:
            self.affix_broker = EquipmentNativeBroker(self.extensions.memory, self.server_info['base'])
        entry = self.affix_broker.install()
        with self.automation.preserve_gm_action(inventory_change=True):
            token = self.affix_broker.prepare_identify(identity[1], identity[2], self._owner_slot(identity), normalized)
            try:
                self.extensions.bind_affix_broker(entry)
                self._extended(AFFIX_OPERATION, token, expected_identity=identity)
                result = self.affix_broker.result(token)
                if result.get('status') != 1:
                    raise GMError(result.get('warning') or '原版鉴定条件未满足，未确认激活；请查看费用或卷轴')
                current = self._read_equipment(before)
                selected = next((row for row in current['items'] if row['tag'] == normalized['tag']), None)
                if selected is None or selected['active_count'] != normalized['identify_after_active']:
                    raise GMError('鉴定激活数未读回确认，请查看游戏结果，不要重复扣费')
            finally:
                self.extensions.unbind_affix_broker()
                self.affix_broker.cancel()
        return {'message': '原版鉴定已激活一条词缀，读回已确认；原版金币与卷轴规则生效。', 'confirmed': True, 'equipment': current, 'snapshot': self.refresh()}

    def _read_native_features(self, before):
        identity = self._require_actor(before)
        state = NativeFeatures(self.server, self.server_info['base']).read(identity[1])
        self._require_actor(before)
        state['actor_identity'] = identity
        return state

    def _read_equipment_inventory(self, before):
        identity = self._require_actor(before)
        state = read_stock_inventory(self.server, identity[1], self.server_info['base'])
        self._require_actor(before)
        state['actor_identity'] = identity
        return state

    def _grant_slots(self, world, item_id, quantity, quality=0):
        '''Reserve conservative native slots; only confirmed type11 stacks.'''

        kind = next((row.get('type') for row in self.catalogs['items'] if row['id'] == item_id), None)
        if kind is None:
            for row in world.get('inventory', []):
                if not row.get('id') == item_id:
                    continue
                raw = row.get('raw_item_snapshot')
                if isinstance(raw, str) and len(raw) == 192:
                    kind = bytes.fromhex(raw)[36]
                break
        if kind == 11 and not quality:
            return (quantity + 98) // 99
        return quantity

    def _read_all_storage(self, before):
        identity = self._require_actor(before)
        state = read_storage_inventory(self.server, identity[1], self.server_info['base'])
        self._require_actor(before)
        state['actor_identity'] = identity
        return state

    def _equipment_storage_transfer(self, before, request):
        if not isinstance(request, dict):
            raise GMError('仓库转移请求格式错误')
        identity = self._require_actor(before)
        if tuple(request.get('expected_actor_identity') or ()) != identity:
            raise GMError('仓库列表属于旧角色，请重新读取')
        inventory = self._read_all_storage(before)
        normalized = validate_storage_transfer({key: value for key, value in request.items() if key != 'expected_actor_identity'}, inventory)
        if self.storage and (self.storage.hero, self.storage.handler) != (identity[1], identity[2]):
            self.storage.close()
            self.storage = None
        if not self.storage:
            self.storage = StorageExtensions(self.server_pid, self.server_info['base'], identity[1], identity[2])
        self.storage.authorize()
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.affix_broker:
            self.affix_broker = EquipmentNativeBroker(self.extensions.memory, self.server_info['base'])
        entry = self.affix_broker.install()
        with self.automation.preserve_gm_action(inventory_change=True):
            token = self.affix_broker.prepare_storage(identity[1], identity[2], self._owner_slot(identity), normalized)
            try:
                self.extensions.bind_affix_broker(entry)
                self._extended(AFFIX_OPERATION, token, expected_identity=identity)
                result = self.affix_broker.result(token)
                current = self._read_all_storage(before)
            finally:
                self.extensions.unbind_affix_broker()
                self.affix_broker.cancel()
        source = 'bag' if normalized['storage_operation'] == 'store_expanded' else 'expanded'
        target = 'expanded' if source == 'bag' else 'bag'
        rows = {container['id']: container['items'] for container in current['containers']}
        destination = next((row for row in rows[target] if row['tag'] == normalized['tag']), None)
        confirmed = result.get('status') == 1 and not any((row['tag'] == normalized['tag'] for row in rows[source])) and destination is not None and destination['raw_item_snapshot'] == normalized['raw_item_snapshot']
        if confirmed:
            return {'confirmed': confirmed, 'storage_inventory': current, 'equipment': self._read_equipment(before), 'snapshot': self.refresh(), 'message': '扩展仓库存取已按原版执行，来源移除和目标完整物品已读回确认。'}
        return {'confirmed': None, 'storage_inventory': None, 'equipment': None, 'snapshot': None, 'message': '仓库存取未完整确认，请重新读取两端物品，避免重复操作。'}

    def _equipment_stock_operation(self, before, request):
        if not isinstance(request, dict):
            raise GMError('装备事务请求格式错误')
        identity = self._require_actor(before)
        if tuple(request.get('expected_actor_identity') or ()) != identity:
            raise GMError('装备事务列表属于旧角色，请重新读取')
        inventory = self._read_equipment_inventory(before)
        normalized = validate_stock_operation({key: value for key, value in request.items() if key != 'expected_actor_identity'}, inventory, read_codec_keys(self.server, self.server_info['base']))
        wallet = self._read_native_features(before)
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.affix_broker:
            self.affix_broker = EquipmentNativeBroker(self.extensions.memory, self.server_info['base'])
        entry = self.affix_broker.install()
        with self.automation.preserve_gm_action(inventory_change=True):
            token = self.affix_broker.prepare_stock(identity[1], identity[2], self._owner_slot(identity), normalized)
            try:
                self.extensions.bind_affix_broker(entry)
                self._extended(AFFIX_OPERATION, token, expected_identity=identity)
                result = self.affix_broker.result(token)
                current = self._read_equipment_inventory(before)
                after = self._read_native_features(before)
            finally:
                self.extensions.unbind_affix_broker()
                self.affix_broker.cancel()
        old_rows = {row['tag']: row for row in inventory['items']}
        new_rows = {row['tag']: row for row in current['items']}
        changes = []
        for tag in old_rows.keys() | new_rows.keys():
            old, new = old_rows.get(tag), new_rows.get(tag)
            if old is not None:
                if new is None or old['raw_item_snapshot'] != new['raw_item_snapshot']:
                    changes.append({'tag': tag, 'id': (new or old)['id'], 'name': (new or old)['name'], 'before_count': old['count'] if old else 0, 'after_count': new['count'] if new else 0, 'created': old is None, 'removed': new is None})
        cost = wallet['gold'] + wallet['bound_gold'] - after['gold'] - after['bound_gold']
        confirmed = result.get('status') == 1 and bool(changes)
        details = '；'.join((f'{row['name']} {row['before_count']}→{row['after_count']}' + ('（属性变化）' if row['before_count'] == row['after_count'] else '') for row in changes))
        label = normalized['stock_definition']['label']
        return {'confirmed': confirmed, 'equipment_inventory': current, 'equipment': self._read_equipment(before), 'stock_changes': changes, 'cost': cost, 'snapshot': self.refresh(), 'message': f'{label}{'已执行并读回' if confirmed else '未完整确认，请重新读取后查看，避免重复扣费'}；钱包减少{cost:,}金币。' + details}

    def _repair_expanded_equipment(self, before, request):
        if not isinstance(request, dict):
            raise GMError('扩展仓库修理参数错误')
        identity = self._require_actor(before)
        if tuple(request.get('expected_actor_identity') or ()) != identity:
            raise GMError('仓库列表属于旧角色，请重新读取')
        state = self._read_all_storage(before)
        transfer = {**request, 'operation': 'fetch_expanded'}
        normalized = validate_storage_transfer({key: value for key, value in transfer.items() if key != 'expected_actor_identity'}, state)
        if normalized['type'] not in (2, 3, 4, 5, 6, 7, 9, 14, 15, 16, 17) or normalized['id'] == 175:
            raise GMError('请选择原版可以普通修理的装备；复活戒指不能普通修理')
        if normalized['current'] == normalized['maximum']:
            return {'confirmed': True, 'message': '这件装备耐久已满，无需转移修理。', 'storage_inventory': state, 'snapshot': before}
        phase = '取回装备'
        try:
            result = self._equipment_storage_transfer(before, transfer)
            if not result.get('confirmed'):
                raise GMError(result['message'])
            phase = '修理背包装备'
            fresh = self.refresh()
            native = self._read_native_features(fresh)
            row = next((r for r in native['inventory'] if r['tag'] == normalized['tag']), None)
            if not row:
                raise GMError('取回后的装备尚未读回，停止后续步骤')
            result = self._native_service(fresh, 'repair_bag_item', {'tag': row['tag'], 'item_id': row['id'], 'expected_item': row['raw_item_snapshot'], 'expected_actor_identity': identity})
            if not result.get('confirmed'):
                raise GMError(result['message'])
            phase = '存回扩展仓库'
            fresh = self.refresh()
            state = self._read_all_storage(fresh)
            row = next((r for r in state['containers'][0]['items'] if r['tag'] == normalized['tag']), None)
            if not row:
                raise GMError('修理后的装备不在当前主背包，停止存回')
            result = self._equipment_storage_transfer(fresh, {'operation': 'store_expanded', 'tag': row['tag'], 'raw_item_snapshot': row['raw_item_snapshot'], 'expected_actor_identity': identity})
            if not result.get('confirmed'):
                raise GMError(result['message'])
            result['message'] = '扩展仓库装备已原版取回、修理并存回；每一步已读回确认。'
        except Exception as exc:
            return {'confirmed': False, 'message': f'扩展仓库修理在“{phase}”停止：{exc}。请重新读取主背包和仓库查看物品位置；不会自动重试。', 'storage_inventory': self._read_all_storage(before), 'snapshot': self.refresh()}
        return result

    def _transfer_identification(self, before, request):
        if not isinstance(request, dict):
            raise GMError('鉴定转移参数格式错误')
        identity = self._require_actor(before)
        if tuple(request.get('expected_actor_identity') or ()) != identity:
            raise GMError('装备列表属于旧角色，请重新读取')
        equipment = self._read_equipment(before)
        normalized = validate_transfer({key: value for key, value in request.items() if key != 'expected_actor_identity'}, equipment)
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.affix_broker:
            self.affix_broker = EquipmentNativeBroker(self.extensions.memory, self.server_info['base'])
        entry = self.affix_broker.install()
        with self.automation.preserve_gm_action(inventory_change=True):
            token = self.affix_broker.prepare_transfer(identity[1], identity[2], self._owner_slot(identity), normalized)
            try:
                self.extensions.bind_affix_broker(entry)
                self._extended(AFFIX_OPERATION, token, expected_identity=identity)
                result = self.affix_broker.result(token)
                if result.get('status') != 1:
                    raise GMError(result.get('warning') or '鉴定转移未确认，请重新读取，不要重复提交')
                current = self._read_equipment(before)
                source = next((row for row in current['items'] if row['tag'] == request['source_tag']), None)
                target = next((row for row in current['items'] if row['tag'] == request['target_tag']), None)
                for selected in source, target:
                    original = next((row for row in equipment['items'] if row['tag'] == (selected or {}).get('tag')), None)
                    if selected is not None and original is not None and selected.get('context_id') == original.get('context_id'):
                        if not selected.get('expected_context') != original.get('expected_context'):
                            continue
                    raise GMError('鉴定转移的装备身份或六条词缀读回不一致，请重新读取')
                sp, tp = source['properties'], target['properties']
                if sp.get('legacy_identify_packed') != 0 or tp.get('legacy_identify_count') != normalized['transfer_after_count'] or tp.get('legacy_identify_active') != 0:
                    raise GMError('独立鉴定转移结果未确认，请查看两件装备，不要重复操作')
            finally:
                self.extensions.unbind_affix_broker()
                self.affix_broker.cancel()
        return {'message': '独立旧鉴定属性已转移并读回；来源清空，目标需重新鉴定，六条词缀保留。', 'confirmed': True, 'equipment': current, 'snapshot': self.refresh()}

    def _native_service(self, before, action, params):
        identity = self._require_actor(before)
        lifecycle = self._boost_status(identity)
        if lifecycle.get('verified') is not True:
            raise GMError(lifecycle.get('warning') or '职业强化入口状态未确认，请重新连接')
        expected = params.get('expected_actor_identity')
        if expected is not None and tuple(expected) != identity:
            raise GMError('原生服务列表属于旧角色，请重新读取')
        if not before.get('gm_enabled'):
            raise GMError('请先开启 GM')
        if action == 'create_challenge_room':
            self._stop_for_scene_change('teleport')
            self.monster_waves.stop('进入试炼房已结束当前刷怪波次。')
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.native_features:
            self.native_features = NativeFeatures(self.extensions.memory, self.server_info['base'])
        def dispatch(token):
            self._require_actor(before)
            try:
                self.extensions.bind_affix_broker(self.native_features.broker.entry)
                self._extended(AFFIX_OPERATION, token, expected_identity=identity)
            finally:
                self.extensions.unbind_affix_broker()

        with nullcontext() if action in ('revive', 'create_challenge_room') else self.automation.preserve_gm_action(inventory_change=True):
            result = self.native_features.execute(action, params, identity[1], identity[2], self._owner_slot(identity), dispatch)
            self._require_actor(before)
        if action == 'create_challenge_room' and result.get('status') == 1 and result.get('monster_scene_ptr'):
            from game_navigation import resolve_server_scene
            def read_room():
                state = self._read_native_features(before)
                world = self.read_world()
                scene = resolve_server_scene(self.server, self.server_info['base'], identity[1], state['map_id'])
                return {'native': state, 'client': world, 'scene': scene, 'base_map': self.server.u32(scene + 88) & 65535, 'instance_id': self.server.u32(scene + 84) & 65535, 'challenge': self.server.u32(scene + 232), 'initialized': self.server.u32(scene + 32), 'attack': self.server.read(scene + 228, 4), 'defence': self.server.read(scene + 224, 4)}

            attack = struct.pack('<f', float(params.get('attack_multiplier', 1)))
            defence = struct.pack('<f', float(params.get('defence_multiplier', 1)))
            room, confirmed = self._observe_native(before, read_room, (lambda value: None), timeout=4)
            result.update(confirmed=confirmed, after=room['native'], actual_map=room['client']['map_id'], warning='' if confirmed else '试炼房已申请创建，进入或初始化尚未确认；请查看地图，不要重复创建。', message=f'原版试炼房已建立并进入，双端地图读回确认（实例{room['instance_id']}）。' if confirmed else '')
        state = result.get('after')
        if state is not None:
            state['actor_identity'] = identity
        result.update(message=result.get('message') or '原生服务已执行，读回已确认。' if result.get('confirmed') else result.get('warning') or '原生服务未确认，请重新读取，不要重复操作。', snapshot=self.refresh())
        return result

    def _clone_equipment(self, before, request):
        if isinstance(request, dict):
            if set(request) - {'source_tag', 'expected_item', 'expected_context', 'expected_actor_identity'}:
                raise GMError('装备复制请求格式错误')
        identity = self._require_actor(before)
        if tuple(request.get('expected_actor_identity') or ()) != identity:
            raise GMError('装备列表属于旧角色，请重新读取')
        original = self._read_equipment(before)
        source = next((row for row in original['items'] if row['tag'] == request.get('source_tag')), None)
        if source is None or source['selector']['raw_item_snapshot'] != request.get('expected_item') or source['expected_context'] != request.get('expected_context'):
            raise GMError('复制来源已变化，请重新读取')
        props = source.get('properties', {})
        if props.get('potential_verified') and props.get('legacy_identify_verified'):
            if source['context_id'] and not source.get('editable'):
                raise GMError('来源包含未适配属性，不能完整复制')
        from equipment_workbench import capture_template
        final_affixes = capture_template(source, '复制来源')['affixes'] if source.get('records') else []
        tags = {row['tag'] for row in original['items']}
        if self.read_world().get('bag_free', 0) < 1:
            raise GMError('复制装备需要一个主背包空位')
        created_tag = None
        previous_recording = self._recording_undo
        self._recording_undo = True
        try:
            with self.automation.preserve_gm_action(inventory_change=True):
                receipt = self.execute('give_item', item_id=source['item_id'], quantity=1, quality=props['quality'])
                if receipt.get('confirmed') is not True:
                    raise GMError('新装备领取未确认，请核对背包，不会继续复制或重复领取')
                current = self._read_equipment(before)
        except Exception as exc:
            if created_tag is not None:
                raise GMError(f'已生成目标装备（标识{created_tag}），后续复制未完整确认：{exc}。请重新读取并查看这件物品，不要重复点击。') from exc
            raise
        candidates = [row for row in current['items'] if row['tag'] not in tags if row['item_id'] == source['item_id']]
        if len(candidates) != 1:
            raise GMError('新装备唯一标识未确认，不会继续复制')
        target = candidates[0]
        created_tag = target['tag']
        if source['context_id']:
            self._write_equipment_affixes(before, {'tag': created_tag, 'expected_item': target['selector']['raw_item_snapshot'], 'expected_context': target['expected_context'], 'final_affixes': final_affixes, 'active_count': source['active_count'], 'expected_actor_identity': identity})
            current = self._read_equipment(before)
            target = next((row for row in current['items'] if row['tag'] == created_tag))
        fresh_source = next((row for row in current['items'] if row['tag'] == source['tag']), None)
        if fresh_source is None or fresh_source['selector']['raw_item_snapshot'] != request['expected_item'] or fresh_source['expected_context'] != request['expected_context']:
            raise GMError('复制过程中来源变化，不会继续复制')
        normalized = validate_clone({'source_tag': source['tag'], 'target_tag': created_tag, 'source_item': fresh_source['selector']['raw_item_snapshot'], 'target_item': target['selector']['raw_item_snapshot']}, current)
        if not self.extensions:
            self.extensions = ServerExtensions(self.server_pid, self.server_info['base'])
        self.extensions.install()
        if not self.affix_broker:
            self.affix_broker = EquipmentNativeBroker(self.extensions.memory, self.server_info['base'])
        entry = self.affix_broker.install()
        token = self.affix_broker.prepare_clone(identity[1], identity[2], self._owner_slot(identity), normalized)
        try:
            self.extensions.bind_affix_broker(entry)
            self._extended(AFFIX_OPERATION, token, expected_identity=identity)
            result = self.affix_broker.result(token)
            if result.get('status') != 1:
                raise GMError(result.get('warning') or '原生复制结果未确认')
            after = self._read_equipment(before)
            old = next((row for row in after['items'] if row['tag'] == source['tag']), None)
            copied = next((row for row in after['items'] if row['tag'] == created_tag), None)
            if old is not None and copied is not None and old['selector']['raw_item_snapshot'] == request['expected_item'] and old['expected_context'] == request['expected_context'] and copied['expected_context'] == normalized['clone_expected_context'] and (not copied['context_id'] or not copied['context_id'] == old['context_id']):
                if any((copied['properties'].get(key) != value for key, value in normalized['clone_expected_properties'].items())):
                    raise GMError('复制后属性、来源或独立词缀绑定读回未确认')
        finally:
            self.extensions.unbind_affix_broker()
            self.affix_broker.cancel()
        try:
            pass
        except Exception as exc:
            if created_tag is not None:
                raise GMError(f'已生成目标装备（标识{created_tag}），后续复制未完整确认：{exc}。请重新读取并查看这件物品，不要重复点击。') from exc
            raise
        self._recording_undo = previous_recording
        return {'message': '已创建独立复制品，原件、基础属性、潜能、鉴定和词缀均已读回确认。', 'confirmed': True, 'created_tag': created_tag, 'equipment': after, 'snapshot': self.refresh()}

    def automation_store_items(self, plan):
        with self._lock:
            before = self.refresh()
            if isinstance(plan, list):
                if not 1 <= len(plan) <= 80:
                    raise GMError('入仓计划格式不正确')
            moved = 0
            for row in plan:
                self._require_actor(before)
                result = self._native_service(before, 'store_item', row)
                if result.get('confirmed') is not True:
                    len(plan)
                    return {'confirmed': False, 'moved': moved, 'warning': result.get('warning', '')}
                moved += 1
            return {'confirmed': True, 'moved': moved}

    def automation_use_item(self, item_id, quantity=1):
        with self._lock:
            if quantity != 1:
                raise GMError('自动使用每次只处理一件，读回后再进行下一次')
            self._catalog_id('items', item_id)
            before = self.refresh()
            native = self._read_native_features(before)
            selected = next((row for row in native['inventory'] if row['id'] == item_id), None)
            if selected is None:
                return {'confirmed': False, 'warning': '当前库存不足'}
            return self._native_service(before, 'use_item', {'tag': selected['tag'], 'item_id': item_id, 'expected_item': selected['raw_item_snapshot'], 'expected_count': selected['count']})

    def automation_supply(self, plan, *, max_cost=None):
        with self._lock:
            before = self.refresh()
            self._require_actor(before)
            if isinstance(plan, list):
                if not 1 <= len(plan) <= 128:
                    raise GMError('补给计划格式不正确')
            state, world = self._read_native_features(before), self.read_world()
            requests, total, slots, seen = [], 0, 0, set()
            for entry in plan:
                if not isinstance(entry, dict):
                    raise GMError('补给条目格式不正确')
                item_id = _number(entry.get('item_id'), 1, 65535, '补给物品')
                count = _number(entry.get('quantity'), 1, 9999, '本次补给数量')
                if item_id in seen:
                    raise GMError('补给物品重复')
                seen.add(item_id)
                expected = _number(entry.get('expected_count'), 0, 999999, '补给前数量')
                if world.get('bag_counts', {}).get(item_id, 0) != expected:
                    raise GMError('补给前库存已变化，尚未购买')
                handler = _number(entry.get('shop_id', 0), 0, 4294967295, '指定商店')
                matches = [(shop, goods) for shop in state['merchants'] for goods in shop['goods'] if goods['id'] == item_id if not handler if shop['handler'] == handler]
                if not matches:
                    raise GMError(f'没有核准的原版商店出售物品{item_id}')
                shop, goods = min(matches, key=(lambda pair: (pair[1]['price'], pair[0]['map_id'], pair[0]['handler'])))
                chunks = [1] * count if goods['type'] != 11 else [99] * (count // 99) + ([count % 99] if count % 99 else [])
                slots += len(chunks)
                if len(requests) + len(chunks) > 80:
                    raise GMError('单次补给最多80次原生交易，请降低目标库存')
                total += goods['price'] * count
                requests.extend(({'shop_map_id': shop['map_id'], 'shop_handler': shop['handler'], 'item_id': item_id, 'quantity': quantity, 'max_cost': goods['price'] * quantity} for quantity in chunks))
                continue
        if max_cost is not None and total > _number(max_cost, 0, 2147483647, '补给剩余预算'):
            raise GMError('本次补给总价超过剩余预算，尚未购买')
        if total > state['gold'] + state['bound_gold']:
            raise GMError('补给金币不足，尚未购买')
        if world.get('bag_free', 0) < slots:
            raise GMError('补给背包空位不足，请减少目标数量或先存仓')
        spent, purchases = 0, []
        for request in requests:
            self._require_actor(before)
            result = self._native_service(before, 'buy_item', request)
            prior, after = result.get('before', {}), result.get('after', {})
            cost = prior.get('gold', 0) + prior.get('bound_gold', 0) - after.get('gold', 0) - after.get('bound_gold', 0) if after else None
            if result.get('confirmed') is not True or type(cost) is not int or cost != request['max_cost']:
                {'confirmed': False, 'cost': spent + max(0, cost) if type(cost) is int else None, 'observed_cost': spent, 'warning': '原生购买未完整确认，已停止；请查看物品和钱包后继续。', 'purchases': purchases}
                return
            spent += cost
            purchases.append({'item_id': request['item_id'], 'quantity': request['quantity'], 'cost': cost})
            continue
        _, confirmed = self._observe_world(before, (lambda current: all((current.get('bag_counts', {}).get(row['item_id'], 0) == row['expected_count'] + row['quantity'] for row in plan))))
        return {'confirmed': confirmed, 'cost': spent, 'purchases': purchases, 'warning': '' if confirmed else '服务器已确认购买，客户端库存尚未全部同步，请手动检查。'}

    def automation_cast_support(self, skill_id, target=None):
        from combat_skills import (SUPPORT_SKILLS, SUMMON_SKILLS, read_support_state)
        with self._lock:
            if type(skill_id) is not int or skill_id not in SUPPORT_SKILLS or target is not None:
                raise GMError('未核准的自身或召唤技能')
            before = self.refresh()
            identity = self._require_actor(before)
            row = next((row for row in before.get('combat_skills', []) if row['id'] == skill_id), None)
            if not row or row.get('support_supported') is not True or row.get('level', 0) <= 0:
                raise GMError('当前角色未学习或未核准所选增益技能')
            old_hp = before['player']['hp']
            old_pets = self._pet_state(identity) if skill_id in SUMMON_SKILLS else None
            if old_pets and old_pets.get('verified') is not True:
                raise GMError(old_pets.get('warning') or '施放前召唤数量未确认')
            result = self._game_actions().cast_support(identity[0], skill_id)
            self._require_actor(before)
            if result.get('status') != 'cast':
                return {**result, 'confirmed': False, 'request_sent': False, 'warning': '原版施放条件未满足：' + str(result.get('status'))}
            def changed(world):
                if old_pets:
                    pets = self._pet_state(identity)
                    return pets.get('verified') is True and pets['count'] > old_pets['count']
                if skill_id in (56, 69):
                    return world['hp'] > old_hp
                state = read_support_state(self.server, self.server_info['base'], identity[1], hp=world['hp'], max_hp=world['max_hp']).get(skill_id) or {}
                return state.get('verified') is True and state.get('active') is True

            _, confirmed = self._observe_world(before, changed, timeout=3.0)
            return {**result, 'confirmed': confirmed, 'request_sent': True, 'warning': '' if confirmed else '施放请求已发出，效果未完整读回，请查看游戏后继续'}

    def automation_return_to(self, map_id, x, y):
        with self._lock:
            before = self.refresh()
            if not before['gm_enabled']:
                raise GMError('自动跨图路线需要 GM 传送能力')
            map_id = self._catalog_id('maps', map_id)
            x, y = _number(x, 1, 998, '横坐标'), _number(y, 1, 998, '纵坐标')
            identity = self._require_actor(before)
            current = self.read_world()
            if current['map_id'] != map_id:
                self._send(2, map_id, expected_identity=identity)
                current, ok = self._observe_world(before, (lambda world: world['map_id'] == map_id), timeout=4.0)
                if not ok:
                    return {'confirmed': False, 'warning': '目标地图未确认，未继续提交坐标'}
            self._send(7, _words(x, y), expected_identity=identity)
            current, ok = self._observe_world(before, (lambda world: world['map_id'] == map_id and distance((world['x'], world['y']), (x, y)) <= 2))
            return {'confirmed': ok, 'actual_map': current['map_id'], 'actual_x': current['x'], 'actual_y': current['y'], 'warning': '' if ok else '目标位置未确认，路线暂停'}

    def automation_revive(self):
        with self._lock:
            before = self.refresh()
            result = self._native_service(before, 'revive', {})
            if result.get('confirmed') is not True:
                return result
            world, confirmed = self._observe_world(before, (lambda world: world['hp'] > 0), timeout=4.0)
            return {'confirmed': confirmed, 'actual_map': world.get('map_id'), 'actual_x': world.get('x'), 'actual_y': world.get('y'), 'warning': '' if confirmed else '服务端复活已处理，客户端生命尚未确认'}

    def _repair_equipment(self, before, scope, mode):
        if scope != 'equipped':
            raise GMError('当前版本只支持修复穿戴装备，不包括背包装备')
        if mode not in REPAIR_MODES:
            raise GMError('请选择 GM 免费修复或原版收费修理')
        repair = (before.get('services') or {}).get('repair') or {}
        if not repair.get('verified'):
            raise GMError(repair.get('warning') or '尚未确认当前装备耐久，请刷新后再操作')
        if not repair.get('damaged_count'):
            return {'message': '当前可修复的穿戴装备无需修理。', 'snapshot': before}
        original_slots = {row['slot']: row for row in repair['slots']}
        with self.automation.preserve_gm_action(inventory_change=mode == 'normal'):
            identity = self._require_actor(before)
            result = self._extended(REPAIR_OPERATION, REPAIR_MODES[mode], expected_identity=identity)
            if not isinstance(result, dict) or result.get('operation') != REPAIR_OPERATION or not result.get('success'):
                raise GMError('未取得服务端修理确认，请先查看游戏结果')
            mask = result['repaired_mask']
            count = result['repaired_count']
            if mask < 0 or mask >= 8192 or mask.bit_count() != count:
                raise GMError('服务端修理结果与本版装备槽不一致')
            def confirmed(state):
                if state['player']['id'] != before['player']['id']:
                    return False
                after = (state.get('services') or {}).get('repair') or {}
                if not after.get('verified'):
                    return False
                slots = {row['slot']: row for row in after['slots']}
                client = after.get('client') or {}
                if not client.get('verified'):
                    return False
                client_slots = {row['slot']: row for row in client['slots']}
                for index in range(13):
                    if not mask & 1 << index:
                        continue
                    old, current = original_slots[index], slots.get(index, {})
                    if not current.get('present') or current.get('id') != old['id'] or current.get('tag') != old.get('tag') or current.get('maximum') != old['maximum'] or current.get('current') != current.get('maximum'):
                        return False
                    mirrored = client_slots.get(index, {})
                    if mirrored.get('id') == old['id'] and mirrored.get('tag') == old.get('tag') and mirrored.get('maximum') == old['maximum'] and mirrored.get('current') == old['maximum']:
                        continue
                    return False
                return True

            self._wait(confirmed)
            self._require_actor(before)
        after = self.refresh()
        charged = result['charged_cost']
        if mode == 'free' and charged != 0:
            raise GMError('免费修复的扣费结果异常，请先查看游戏金币')
        message = f'已修复 {count} 件穿戴装备，耐久已读取确认，最大耐久保持不变。' + ('GM 免费修复，未扣金币。' if mode == 'free' else f'按原版规则扣除 {charged:,} 金币，优先使用绑定金币。')
        if not count:
            message = '原版修理未改变任何装备；当前损耗可能未达到收费修理条件，可改用 GM 免费修复。'
        return {'message': message, 'snapshot': after}

    def _open_service(self, service):
        if service not in ('identify', 'warehouse', 'expanded_warehouse'):
            raise GMError('这项便捷服务尚未核准，请使用已支持的服务')
        with self.automation.preserve_gm_action():
            self._player_and_hero()
            if service == 'identify':
                if not self.transport:
                    self.transport = ClientTransport(self.pid, self.client_info['base'], self.client_modules)
                open_identify(self.client, self.transport, self.client_info['base'])
                message = '已在原地打开游戏鉴定窗口。选择装备后按原版规则鉴定，金币、卷轴及随机属性规则保持原样。'
            elif service == 'warehouse':
                self._extended(248, 0)
                def visible(state):
                    warehouse = (state.get('services') or {}).get('warehouse') or {}
                    return warehouse.get('verified') and warehouse.get('visible') and warehouse.get('mode') == 1

                self._wait(visible)
                message = '已在原地打开普通仓库，窗口已确认。可在游戏仓库界面手工存取，无需前往仓库 NPC。'
            else:
                _, hero, handler = self._player_and_hero()
                if self.server.u8(hero + 386) == 0:
                    raise GMError('扩展仓库尚未解锁，请先点击扩容一页；原地开仓不会自动扩容')
                if self.storage and (self.storage.hero, self.storage.handler) != (hero, handler):
                    self.storage.close()
                    self.storage = None
                if not self.storage:
                    self.storage = StorageExtensions(self.server_pid, self.server_info['base'], hero, handler)
                try:
                    self.storage.authorize()
                    self._extended(249, 0)
                    def visible(state):
                        value = (state.get('services') or {}).get('expanded_warehouse') or {}
                        return value.get('verified') and value.get('visible') and value.get('mode') == 1 and value.get('window_pages') == value.get('pages') and value.get('authorized')

                    self._wait(visible)
                except Exception:
                    self.storage.revoke()
                    raise
                message = '已在原地打开扩展仓库，可使用已解锁的页数手工存取；远程存取期间请保持助手连接和 GM 开启。'
        return {'message': message, 'snapshot': self.refresh()}

    def _expand_warehouse(self, before):
        expanded = (before.get('services') or {}).get('expanded_warehouse') or {}
        if not expanded.get('verified'):
            raise GMError(expanded.get('warning') or '扩展仓库页数尚未确认，请刷新后操作')
        pages = expanded.get('pages')
        if type(pages) is int:
            if not 0 <= pages <= 6:
                raise GMError('当前扩展仓库页数不符合本版本')
        if pages == 6:
            raise GMError('扩展仓库已达到 6 页、216 格上限，无需再扩容')
        with self.automation.preserve_gm_action(inventory_change=True):
            identity = self._require_actor(before)
            result = self._extended(250, 0, expected_identity=identity)
            if not isinstance(result, dict) or result.get('operation') != 250 or not result.get('success'):
                raise GMError('未取得服务端扩容确认；请先查看仓库页数和凭证，不要重复点击')
            self._settings['last_warehouse_expansion'] = dict(result)
            expected = pages + 1
            fee = pages // 2 + 1
            if result.get('before_pages') != pages or result.get('after_pages') != expected or result.get('required_vouchers') != fee or result.get('before_vouchers', 0) - result.get('after_vouchers', 0) != fee:
                raise GMError('游戏扩容结果或凭证消耗未按预期确认；请刷新查看实际页数，不要重复点击')
            def synced(state):
                value = (state.get('services') or {}).get('expanded_warehouse') or {}
                return state['player']['id'] == before['player']['id'] and value.get('pages') == expected and value.get('player_pages') == expected

            try:
                self._wait(synced)
            except GMError:
                raise GMError(f'服务端已扩容至 {expected} 页，已消耗 {fee} 个扩展仓库凭证；客户端尚未同步，请刷新查看，不要重复扩容') from None
            self._require_actor(before)
        return {'message': f'已原地扩容至 {expected} 页（{expected * 36} 格），消耗 {fee} 个扩展仓库凭证，页数和消耗已读取确认。', 'snapshot': self.refresh()}

    def _learn_skills(self, targets, before):
        required = 1
        learned = {row['id']: row['level'] for row in before['player']['skills']}
        table = self.server.u32(self._sv(6092792))
        if not table:
            raise GMError('技能配置未就绪')
        for row, target in targets:
            actual_target = max(target, learned.get(row['id'], 0))
            if actual_target > row['maxLevel']:
                raise GMError('当前技能等级超出版本上限，请先检查角色')
            native_required = struct.unpack('<H', self.server.read(table + row['id'] * 32 + actual_target * 2 + 2, 2))[0]
            if not 1 <= native_required <= 85:
                raise GMError('目标技能等级没有有效的人物等级要求')
            required = max(required, native_required)
        with self.automation.preserve_gm_action():
            if before['player']['level'] < required:
                self._send(4, required)
                self._wait((lambda state: state['player']['level'] == required))
            for row, target in targets:
                self._extended(243, _words(row['id'], target))
            expected = {row['id']: target for row, target in targets}
            def confirmed(state):
                actual = {record['id']: record['level'] for record in state['player']['skills']}
                return all((actual.get(skill_id, 0) >= target for skill_id, target in expected.items()))

            self._wait(confirmed)
        after = self.refresh()
        return {'message': f'已解锁/升级 {len(targets)} 项本职业技能；人物等级至少 {required}，满足重登保留要求。', 'snapshot': after}

    def _tools_snapshot(self):
        if self.client is not None and self.server is not None and self.client.alive() and self.server.alive():
            return self.refresh()
        return {'connected': False, 'gm_enabled': False, 'capabilities': list(self.capabilities), 'automation': self.automation.snapshot(), 'monster_waves': self.monster_waves.snapshot()}

    def _spawn_monster(self, before, params):
        from game_navigation import read_server_monsters, read_monster_ranks
        monster = self._catalog_id('monsters', params.get('monster_id'))
        count = _number(params.get('quantity', 1), 1, 30, '数量')
        kind = _number(params.get('kind', 0), 0, 2, '怪物级别')
        try:
            plan = affix_spawn_plan(monster, kind, params.get('affixes_only', False), self.server.u32(self._sv(6092548)) if params.get('affixes_only') is True else None)
        except ValueError as exc:
            raise GMError(str(exc)) from exc
        identity = self._require_actor(before)
        read = lambda: read_server_monsters(self.server, self.server_info['base'], identity[1])
        initial = read()
        if initial.get('verified') is not True:
            raise GMError('当前地图怪物列表未确认，尚未生成')
        old = {(row['id'], row['ptr']) for row in initial['monsters']}
        def spawned(state):
            if state.get('verified') is not True or state.get('scene_ptr') != initial['scene_ptr']:
                raise GMError('地图已变化，生成结果未确认，请查看游戏，不要重复生成')
            rows = [row for row in state['monsters'] if (row['id'], row['ptr']) not in old if row.get('template_verified') is True if row.get('template_id') == monster if not row.get('owned_pet')]
            if kind:
                rows = read_monster_ranks(self.server, self.server_info['base'], identity[1], rows, map_id=initial['map_id'])
                rows = [row for row in rows if row.get('rank_verified') if row.get('rank') == kind]
            return rows

        with self.automation.preserve_gm_action():
            self._require_actor(before)
            if kind:
                for _ in range(count):
                    self._require_actor(before)
                    if read()['scene_ptr'] != initial['scene_ptr']:
                        raise GMError('生成期间地图已变化，已停止剩余请求，请查看游戏')
                    self._send(7 + kind, monster, expected_identity=identity)
            else:
                self._send(5, _words(monster, count), expected_identity=identity)
            latest, confirmed = self._observe_native(before, read, (lambda state: len(spawned(state)) == count))
        rows = spawned(latest)
        label = ('普通', '精英', '首领')[kind]
        return {'message': f'{count}只{label}怪物已生成，当前地图新对象读回已确认。' if confirmed else f'已提交{count}只{label}怪物，当前确认新增{len(rows)}只；请查看游戏后再操作。', 'confirmed': confirmed, 'requested': count, 'observed': len(rows), 'spawned_monsters': rows, 'snapshot': self.refresh()}

    def _observe_native(self, before, reader, predicate, timeout=2):
        deadline = time.monotonic() + timeout
        last = None
        while True:
            self._require_actor(before)
            last = reader()
            self._require_actor(before)
            if predicate(last):
                return last, True
            if time.monotonic() >= deadline:
                return last, False
            time.sleep(0.05)

    def _game_running(self):
        for pid, name in processes():
            if str(name).casefold() not in ('backmir.exe', 'gamesvr.exe'):
                continue
            try:
                entry = modules(pid).get(str(name).casefold())
                if entry and Path(entry['path']).resolve().parent == (self.root / 'Bin').resolve():
                    return True
            except OSError:
                return True
        return False

    def _execute_local_tool(self, action, params):
        local_actions = {'diagnose', 'feedback', 'list_backups', 'read_content', 'set_favorite', 'save_bookmark', 'restore_backup', 'save_user_plan', 'list_user_plans', 'export_user_plans', 'import_user_plans', 'remove_user_entry', 'read_item_collection'}
        if action not in local_actions:
            return
        result = {'_tool_action': action}
        store = self.user_plans
        if action == 'list_user_plans':
            result.update(plans=store.load(), message='已读取方案、地点和收藏。')
        elif action in ('read_item_collection', 'set_favorite'):
            catalog = json.loads((self.root / 'assist' / 'catalog.json').read_text(encoding='utf8'))
            if catalog.get('exeSha256') != CLIENT_SHA:
                raise GMError('物品目录与当前支持版本不符')
            rows = [row for row in catalog['items'] if row.get('name', '').strip('?？ ')]
            if action == 'set_favorite':
                item_id = _number(params.get('item_id'), 0, 65535, '物品编号')
                if not any((row['id'] == item_id for row in rows)):
                    raise GMError('所选物品不在当前目录')
                store.set_favorite(item_id, params.get('enabled'))
            result.update(item_collection=rows, plans=store.load(), message='物品收藏与最近记录已读取。')
        elif action == 'save_user_plan':
            plan = params.get('plan')
            if plan is None:
                plan = capture_plan(self._tools_snapshot(), params.get('automation', self.automation.config))
            result.update(plans=store.put('profiles', {'name': params.get('name'), 'plan': validate_plan(plan)}), message='方案已保存；重连后可手动一键应用。')
        elif action == 'save_bookmark':
            row = params.get('bookmark')
            if row is None:
                world = self.read_world()
                row = {'name': params.get('name'), 'map': world['map_id'], 'x': world['x'], 'y': world['y'], 'note': params.get('note', '')}
            result.update(plans=store.put('bookmarks', row), message='地点已保存。')
        elif action == 'remove_user_entry':
            result.update(plans=store.remove(params.get('group'), params.get('name')), message='条目已移除。')
        elif action == 'import_user_plans':
            result.update(plans=store.import_file(params.get('path'), merge=params.get('merge', True)), message='方案已校验并导入；没有自动开启任何游戏功能。')
        elif action == 'export_user_plans':
            result.update(path=str(store.export_file(params.get('path'))), message='方案、地点和收藏已导出。')
        elif action in ('diagnose', 'feedback'):
            report = diagnose(self.root, processes)
            result.update(report=report, message=report['conclusion'])
            if action == 'feedback':
                result.update(path=str(feedback_bundle(self.root, params.get('path'), report)), message='反馈包已生成，不含角色存档或个人配置。')
        elif action in ('list_backups', 'restore_backup'):
            manager = BackupManager(self.root, self._game_running, create_backup)
            if action == 'restore_backup':
                if self._game_running():
                    raise GMError('请退出游戏后恢复存档。')
                self.close()
                result.update(manager.restore(params.get('name')))
            else:
                result.update(backups=manager.list(), message='已核对备份列表及文件校验。')
        elif action == 'read_content':
            inventory, context = None, {}
            if self.client is not None and self.server is not None:
                if self.client.alive() and self.server.alive():
                    before = self.refresh()
                    identity = self._require_actor(before)
                    world = self.read_world()
                    inventory = world.get('bag_counts')
                    context.update(catalog=self.catalogs['items'], job=before['player']['job'], sex=world.get('sex'))
                    if params.get('section') == 'quests':
                        pointer = self.server.u32(identity[1] + 17028)
                        if 65536 <= pointer <= 2147483447:
                            if pointer & 1:
                                raise GMError('当前任务数据尚未就绪')
                        raw = self.server.read(pointer, 200)
                        if self.server.u32(identity[1] + 17028) != pointer or self.server.read(pointer, 200) != raw:
                            raise GMError('任务进度正在变化，请重新读取')
                        context['quests'] = {'steps': {i: raw[i * 2] for i in range(100)}, 'counters': {i: raw[i * 2 + 1] for i in range(100)}}
                    self._require_actor(before)
            result.update(content=query_content(params.get('section'), params.get('text', ''), inventory, **context), section=params.get('section'), message='已读取本版原始图鉴。')
        result['snapshot'] = self._tools_snapshot()
        return result

    def execute(self, action, **params):
        with self._lock:
            try:
                local_result = self._execute_local_tool(action, params)
                if local_result is not None:
                    return local_result
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'activate_event':
                    raise GMError(EVENT_DESCRIPTION)
                if action not in self.capabilities:
                    raise GMError('当前版本尚未支持这项操作')
                before = self.refresh()
                expected_actor = params.get('expected_actor_identity')
                if expected_actor is not None and tuple(expected_actor) != self._require_actor(before):
                    raise GMError('操作提交后角色已变化，请重新读取；尚未执行修改')
                if action == 'read_monster_tools':
                    state = self.read_monster_wave_state()
                    world = self.read_world()
                    self._require_actor(before)
                    if state['map_id'] != world['map_id']:
                        raise GMError('当前地图正在切换，请重新读取')
                    state['items'] = world['items']
                    return {'message': '当前地图怪物和地面物品已读取。', 'monster_tools': state, 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'read_fireworks_state':
                    from game_world import read_fireworks_state
                    identity = self._require_actor(before)
                    state = read_fireworks_state(self.server, self.server_info['base'], identity[1])
                    self._require_actor(before)
                    return {'message': '礼花效果剩余时间已读取。' if state.get('verified') else state.get('warning', '礼花期限尚未确认'), 'fireworks_state': state, 'snapshot': {**before, 'fireworks_state': state}}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action in ('start_monster_waves', 'stop_monster_waves', 'pause_monster_waves', 'resume_monster_waves'):
                    if action == 'start_monster_waves':
                        if not before.get('gm_enabled'):
                            raise GMError('请先开启GM')
                        if self.monster_waves.running:
                            raise GMError('波次正在运行，请先停止后重新安排')
                        config = validate_wave_config(params.get('config'))
                        for row in config['waves']:
                            self._catalog_id('monsters', row['monster_id'])
                        if not self._backup_path:
                            self._backup_path = create_backup(self.root, before)
                        self.monster_waves.start(config)
                    elif action == 'stop_monster_waves':
                        self.monster_waves.stop()
                    elif action == 'pause_monster_waves':
                        self.monster_waves.pause()
                    else:
                        if not before.get('gm_enabled'):
                            raise GMError('请先开启GM')
                        self.monster_waves.resume()
                    return {'message': self.monster_waves.status, 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'return_previous_location':
                    previous = self._previous_location
                    if not previous or tuple(previous['identity']) != self._require_actor(before):
                        raise GMError('本次角色连接没有已确认的上一次传送地点')
                    return self.execute('teleport', **previous['location'])
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action in ('pause_automation', 'resume_automation', 'configure_automation_hot'):
                    if action == 'pause_automation':
                        self.automation.pause_user()
                    elif action == 'resume_automation':
                        self.automation.resume_user()
                    else:
                        self.automation.hot_configure(params.get('config'))
                    return {'message': self.automation.status, 'snapshot': self.refresh(), '_tool_action': action}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'apply_user_plan':
                    plan = params.get('plan')
                    if plan is None:
                        row = next((row for row in self.user_plans.load()['profiles'] if row['name'] == params.get('name')), None)
                        if row is None:
                            raise GMError('没有找到这套方案')
                        plan = row['plan']
                    operations = plan_operations(plan, before['player']['job'])
                    if not before['gm_enabled']:
                        if any((op != 'configure_automation' for op, _ in operations)):
                            raise GMError('方案含GM强化，请先开启GM后应用')
                    applied = []
                    for operation, values in operations:
                        self._require_actor(before)
                        try:
                            applied_result = self.execute(operation, **values)
                            if applied_result.get('confirmed') is False:
                                raise GMError(applied_result.get('message') or '结果尚未确认')
                        except Exception as exc:
                            raise GMError('方案部分应用：' + '、'.join(applied) + f'；{operation}失败：{exc}。请刷新后确认，不会继续执行。') from exc
                        applied.append(operation)
                    return {'message': '方案已应用并读回；挂机仍需手动开始。', 'snapshot': self.refresh(), 'applied': applied, '_tool_action': action}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'read_equipment':
                    equipment = self._read_equipment(before)
                    return {'message': f'已读取背包中的 {len(equipment['items'])} 件装备。', 'equipment': equipment, 'snapshot': before}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'read_native_features':
                    return {'message': '原生服务状态已读取。', 'native_features': self._read_native_features(before), 'snapshot': before}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'read_equipment_inventory':
                    return {'message': '原版装备事务背包已读取。', 'equipment_inventory': self._read_equipment_inventory(before), 'snapshot': before}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'read_all_storage':
                    return {'message': '主背包和三种仓库已按原版结构读取。', 'storage_inventory': self._read_all_storage(before), 'snapshot': before}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action in ('configure_automation', 'configure_automation_combat', 'automation_preview', 'start_automation', 'stop_automation'):
                    if action == 'configure_automation':
                        self.automation.configure(params.get('config'))
                    elif action == 'configure_automation_combat':
                        self.automation.configure_combat(params.get('config'))
                    elif action == 'automation_preview':
                        self.automation.inspect()
                    elif action == 'stop_automation':
                        self.automation.stop()
                    else:
                        if not self._backup_path:
                            self._backup_path = create_backup(self.root, before)
                        self.automation.start(params.get('mode', 'loot'))
                        self._automation_read_failures = 0
                    return {'message': self.automation.status, 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'backup':
                    self._backup_path = create_backup(self.root, before)
                    return {'message': '已备份已落盘存档和角色状态：' + str(self._backup_path), 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if not self._backup_path:
                    self._backup_path = create_backup(self.root, before)
                if action in ('enable_gm', 'disable_gm'):
                    wanted = action == 'enable_gm'
                    if not wanted:
                        self.monster_waves.stop('GM已关闭，刷怪波次已停止。')
                    if not wanted:
                        if self.rates:
                            self.rates.reset()
                    if not wanted:
                        if self.storage:
                            self.storage.revoke()
                    if not wanted:
                        if getattr(self, 'class_boosts', None):
                            self._release_boosts()
                    if before['gm_enabled'] == wanted:
                        return {'message': 'GM 已开启。' if wanted else 'GM 已关闭。', 'snapshot': before}
                    self._send(18, self._gm_code() ^ 52525122)
                    after = self._wait((lambda state: state['gm_enabled'] == wanted))
                    if wanted:
                        try:
                            state = self._current_boost_parameters(after)
                            if state.get('verified') is True:
                                preserved = {key: state[key] for key in ('no_durability', 'warrior_fire', 'no_mana', 'no_skill_cooldown', 'summon_limit', 'attack_interval_ms', 'move_speed', 'ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport')}
                                preserved['damage_percent'] = state.get('damage_percent', 0)
                                preserved['no_potion_cost'] = state.get('no_potion_cost', False)
                                preserved['ring_parameters'] = state.get('ring_parameters', {})
                                preserved['normal_aggro'] = True
                                preserved['normal_damage'] = True
                                res = self._configure_boosts(after, preserved)
                                after = res.get('snapshot', self.refresh())
                                return {'message': 'GM 已开启（默认保持正常引怪与正常受伤；如需无敌或怪物隐身可在总览页手动开启）。', 'snapshot': after}
                        except Exception:
                            pass
                    return {'message': 'GM 已开启，授权状态已确认。' if wanted else 'GM 已关闭，状态已确认。', 'snapshot': after}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'reset_class_boosts':
                    with self.automation.preserve_gm_action():
                        self._release_boosts()
                    after = self.refresh()
                    boosts = after.get('class_boosts', {})
                    if boosts.get('verified') is not True:
                        raise GMError(boosts.get('warning') or '无法确认职业强化入口已恢复。')
                    return {'message': '职业强化已关闭，原版入口已恢复。', 'snapshot': after}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if not before['gm_enabled']:
                    raise GMError('请先开启 GM')
                if action in NATIVE_ACTIONS:
                    return self._native_service(before, action, params)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'edit_equipment_properties':
                    return self._write_equipment_properties(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'identify_equipment':
                    return self._identify_equipment(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'transfer_identification':
                    return self._transfer_identification(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'clone_equipment':
                    return self._clone_equipment(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'equipment_stock_operation':
                    return self._equipment_stock_operation(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'equipment_stock_batch':
                    request = params.get('request')
                    count = _number(params.get('count', 1), 1, 99, '合成次数')
                    if not isinstance(request, dict) or request.get('operation') != 'talent_stone':
                        raise GMError('当前批量合成只支持已核准的五种原版天赋石配方')
                    identity = self._require_actor(before)
                    if tuple(request.get('expected_actor_identity') or ()) != identity:
                        raise GMError('材料列表属于旧角色，请重新读取')
                    inventory = self._read_equipment_inventory(before)
                    validate_stock_operation({key: value for key, value in request.items() if key != 'expected_actor_identity'}, inventory, read_codec_keys(self.server, self.server_info['base']))
                    recipe = next((row for row in TALENT_STONE_RECIPES if row['id'] == request['recipe_id']))
                    available = sum((row['count'] for row in inventory['items'] if row['id'] == recipe['input_id']))
                    if available < 5 * count or inventory['money_total'] < recipe['money'] * count:
                        raise GMError(f'完整{count}次合成需要{5 * count}个材料、{recipe['money'] * count:,}金币；当前不足，尚未开始')
                    completed = 0
                    spent = 0
                    for index in range(count):
                        try:
                            fresh = self.refresh()
                            self._require_actor(before)
                            step = request if not index else {**make_talent_stone_request(self._read_equipment_inventory(fresh), recipe['id']), 'expected_actor_identity': identity}
                            result = self._equipment_stock_operation(fresh, step)
                            spent += result['cost']
                            if result.get('confirmed') is not True:
                                raise GMError(result['message'])
                            completed += 1
                        except Exception as exc:
                            try:
                                {'confirmed': False, 'completed': completed, 'cost': spent, 'message': f'已确认合成{completed}次，观察到扣费{spent:,}金币；后续停止：{exc}。请读取材料和钱包，避免重复扣费。', 'equipment_inventory': self._read_equipment_inventory(before), 'snapshot': self.refresh()}
                            except GMError:
                                raise
                            except Exception as exc:
                                raise GMError(str(exc)) from exc
                            return
                    return {'confirmed': True, 'completed': completed, 'cost': spent, 'message': f'已按原版配方逐次确认{completed}次天赋石合成，实际扣费{spent:,}金币。', 'equipment_inventory': self._read_equipment_inventory(before), 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'equipment_storage_transfer':
                    return self._equipment_storage_transfer(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'repair_expanded_equipment':
                    return self._repair_expanded_equipment(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'craft_recipe':
                    inventory = self._read_equipment_inventory(before)
                    request = make_crafting_request(inventory, _number(params.get('recipe_id'), 1, 65535, '制作配方'))
                    request['expected_actor_identity'] = self._require_actor(before)
                    return self._equipment_stock_operation(before, request)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'identify_equipment_batch':
                    requests = params.get('requests')
                    if isinstance(requests, list):
                        if not 1 <= len(requests) <= 80:
                            raise GMError('批量鉴定需要选择1–80件主背包装备')
                    identity = self._require_actor(before)
                    equipment = self._read_equipment(before)
                    tags = []
                    for request in requests:
                        if isinstance(request, dict):
                            if tuple(request.get('expected_actor_identity') or ()) != identity:
                                raise GMError('批量鉴定列表属于旧角色，请重新读取')
                        validate_identify({key: value for key, value in request.items() if key != 'expected_actor_identity'}, equipment)
                        tags.append(request['tag'])
                    if len(set(tags)) != len(tags):
                        raise GMError('批量鉴定不能重复同一件装备')
                    completed = 0
                    for request in requests:
                        try:
                            result = self._identify_equipment(self.refresh(), request)
                            if result.get('confirmed') is not True:
                                raise GMError(result.get('message', '结果未确认'))
                            completed += 1
                        except Exception as exc:
                            try:
                                {'confirmed': False, 'message': f'已确认鉴定{completed}件，后续停止：{exc}。请重新读取，避免重复扣费。', 'completed': completed, 'equipment': self._read_equipment(before), 'snapshot': self.refresh()}
                            except GMError:
                                raise
                            except Exception as exc:
                                raise GMError(str(exc)) from exc
                            return
                    return {'confirmed': True, 'message': f'已按原版费用逐件鉴定并确认{completed}件。', 'completed': completed, 'equipment': self._read_equipment(before), 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'write_equipment_affixes_batch':
                    requests = params.get('requests')
                    if isinstance(requests, list):
                        if not 1 <= len(requests) <= 80:
                            raise GMError('批量词缀模板需要选择1–80件主背包装备')
                    identity = self._require_actor(before)
                    equipment = self._read_equipment(before)
                    tags = []
                    for request in requests:
                        if isinstance(request, dict):
                            if tuple(request.get('expected_actor_identity') or ()) != identity:
                                raise GMError('批量词缀列表属于旧角色，请重新读取')
                        validate_edit({key: value for key, value in request.items() if key != 'expected_actor_identity'}, equipment)
                        tags.append(request['tag'])
                    if len(set(tags)) != len(tags):
                        raise GMError('批量词缀不能重复同一件装备')
                    completed = 0
                    for request in requests:
                        try:
                            result = self._write_equipment_affixes(self.refresh(), request)
                            if result.get('confirmed') is not True:
                                raise GMError(result.get('message', '未确认'))
                            completed += 1
                        except Exception as exc:
                            try:
                                {'confirmed': False, 'completed': completed, 'message': f'已确认应用{completed}件词缀模板，后续停止：{exc}。请重新读取装备。', 'equipment': self._read_equipment(before), 'snapshot': self.refresh()}
                            except GMError:
                                raise
                            except Exception as exc:
                                raise GMError(str(exc)) from exc
                            return
                    return {'confirmed': True, 'completed': completed, 'message': f'已逐件确认{completed}件词缀模板。', 'equipment': self._read_equipment(before), 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'batch_lock_equipment':
                    requests = params.get('requests')
                    if isinstance(requests, list):
                        if not 1 <= len(requests) <= 80:
                            raise GMError('批量锁定最多处理80件本人背包装备')
                    tags = []
                    equipment = self._read_equipment(before)
                    identity = self._require_actor(before)
                    for request in requests:
                        if isinstance(request, dict):
                            if set(request.get('changes') or {}) != {'locked'}:
                                raise GMError('批量锁定只能修改锁定开关')
                        if tuple(request.get('expected_actor_identity') or ()) != identity:
                            raise GMError('批量列表属于旧角色，请重新读取')
                        validate_item_edit({key: value for key, value in request.items() if key != 'expected_actor_identity'}, equipment)
                        tags.append(request['tag'])
                    if len(set(tags)) != len(tags):
                        raise GMError('批量列表不能重复同一件装备')
                    completed = 0
                    for request in requests:
                        try:
                            self._write_equipment_properties(before, request)
                            completed += 1
                        except Exception as exc:
                            raise GMError(f'已确认{completed}件锁定状态，后续停止：{exc}。请重新读取列表。') from exc
                    return {'message': f'已确认{completed}件装备锁定状态。', 'confirmed': True, 'equipment': self._read_equipment(before), 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'undo_equipment':
                    identity = self._require_actor(before)
                    if tuple(params.get('expected_actor_identity') or ()) != identity:
                        raise GMError('撤销列表属于旧角色，请重新读取')
                    history = getattr(self, 'equipment_history', None)
                    if history is None:
                        raise GMError('本次连接没有可撤销的装备操作')
                    plan = history.prepare_undo(self._read_equipment(before), identity)
                    self._recording_undo = True
                    try:
                        result = self.execute(plan['action'], request=plan['request'])
                    finally:
                        self._recording_undo = False
                    if result.get('confirmed') is not True:
                        raise GMError('撤销未完整读回，请重新读取装备')
                    history.confirmed_undo(plan['history_index'])
                    result['message'] = '最近一次装备修改已撤销，读回已确认。'
                    return result
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action in ('set_ring_parameters', 'set_damage_multiplier', 'set_potion_saving'):
                    state = self._current_boost_parameters(before)
                    if state.get('verified') is not True:
                        raise GMError('当前强化状态未确认，请重新连接')
                    preserved = {key: state[key] for key in ('no_durability', 'warrior_fire', 'no_mana', 'no_skill_cooldown', 'summon_limit', 'attack_interval_ms', 'move_speed', 'ring_paralysis', 'ring_shield', 'ring_revive', 'ring_teleport', 'normal_damage', 'normal_aggro')}
                    preserved['damage_percent'] = state.get('damage_percent', 0)
                    preserved['no_potion_cost'] = state.get('no_potion_cost', False)
                    preserved['ring_parameters'] = state.get('ring_parameters', {})
                    if action == 'set_ring_parameters':
                        preserved['ring_parameters'] = params.get('ring_parameters')
                    elif action == 'set_damage_multiplier':
                        preserved['damage_percent'] = params.get('damage_percent')
                    else:
                        preserved['no_potion_cost'] = params.get('enabled')
                    return self._configure_boosts(before, preserved)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'set_point_weights':
                    weights = params.get('weights')
                    probabilities = point_probabilities(weights)
                    scope = params.get('scope', 'scene')
                    if scope not in ('scene', 'world'):
                        raise GMError('权重范围无效')
                    from gm_native_state import read_point_weights
                    original = read_point_weights(self.server, self.server_info['base'], before['actor_identity'][1], scope)
                    with self.automation.preserve_gm_action():
                        for index, value in enumerate(weights, 1):
                            self._require_actor(before)
                            current = read_point_weights(self.server, self.server_info['base'], before['actor_identity'][1], scope)
                            if current['record_ptr'] != original['record_ptr']:
                                raise GMError('权重所属场景已变化，停止后续设置；请重新读取各地图权重')
                            self._send(33 if scope == 'scene' else 31, _words(index, value), expected_identity=before['actor_identity'])
                    actual, confirmed = self._observe_native(before, (lambda: read_point_weights(self.server, self.server_info['base'], before['actor_identity'][1], scope)), (lambda state: state.get('weights') == weights and state.get('record_ptr') == original['record_ptr']))
                    return {'message': '极品附加点数权重已读回确认。' if confirmed else '已请求修改权重，当前读回未与目标一致，请刷新查看，避免重复应用。', 'confirmed': confirmed, 'point_weights': actual, 'probabilities': probabilities, 'snapshot': self.refresh(), '_tool_action': action}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'read_point_weights':
                    from gm_native_state import read_point_weights
                    scope = params.get('scope', 'scene')
                    self._require_actor(before)
                    value = read_point_weights(self.server, self.server_info['base'], before['actor_identity'][1], scope)
                    self._require_actor(before)
                    return {'message': '已读取当前权重。' if value.get('initialized') else '此场景尚未独立设置权重，原版使用世界权重。', 'point_weights': value, 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action in ('read_online_shop', 'add_online_shop_item', 'remove_online_shop_item'):
                    from gm_native_state import read_online_shop
                    self._require_actor(before)
                    shop = read_online_shop(self.server, self.server_info['base'])
                    if action != 'read_online_shop':
                        item = self._catalog_id('items', params.get('item_id'))
                        existing = next((row for row in shop['items'] if row['item_id'] == item), None)
                        expected = params.get('expected_value')
                        if action == 'remove_online_shop_item':
                            if existing is None or type(expected) is not int or expected != existing['value']:
                                raise GMError('商城条目已变化，请重新读取后选择删除。')
                            self._send(24, item, expected_identity=before['actor_identity'])
                            predicate = lambda state: not any((row['item_id'] == item for row in state['items']))
                        else:
                            if existing is not None:
                                raise GMError('此物品已经存在；原版新增不会覆盖，请先删除再添加。')
                            value = _number(params.get('value'), 0, 65535, '商城条目值')
                            self._send(23, _words(item, value), expected_identity=before['actor_identity'])
                            predicate = lambda state: any((row['item_id'] == item and row['value'] == value for row in state['items']))
                        shop, confirmed = self._observe_native(before, (lambda: read_online_shop(self.server, self.server_info['base'])), predicate)
                    else:
                        confirmed = True
                    names = {row['id']: row['name'] for row in self.catalogs['items']}
                    shop['items'] = [{**row, 'name': names.get(row['item_id'], f'物品{row['item_id']}')} for row in shop['items']]
                    return {'message': '商城列表已读回确认。' if confirmed else '请求已发送，商城列表未确认，请重新读取。', 'confirmed': confirmed, 'online_shop': shop, 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'give_bundle':
                    section, record_id = params.get('section'), params.get('record_id')
                    if section == 'suits':
                        world = self.read_world()
                        bundle = suit_bundle(record_id, self.catalogs['items'], job=before['player']['job'], sex=world.get('sex'))
                    else:
                        bundle = material_bundle(section, record_id, params.get('repetitions', 1))
                    if type(params.get('only_missing', False)) is not bool:
                        raise GMError('补齐缺少物品开关格式错误')
                    if params.get('only_missing'):
                        counts = self.read_world().get('bag_counts')
                        if not isinstance(counts, dict):
                            raise GMError('当前背包数量未核准，尚未领取')
                        bundle = [{**row, 'quantity': max(0, row['quantity'] - counts.get(row['item_id'], 0))} for row in bundle]
                        bundle = [row for row in bundle if row['quantity']]
                        if not bundle:
                            return {'message': '当前主背包已有全部所需物品。', 'confirmed': True, 'snapshot': self.refresh()}
                    for row in bundle:
                        self._catalog_id('items', row['item_id'])
                    inventory_world = self.read_world()
                    available = inventory_world['bag_free']
                    if available < sum((self._grant_slots(inventory_world, row['item_id'], row['quantity'], row['quality']) for row in bundle)):
                        raise GMError('背包空位不足以领取组合；先整理背包后重试。')
                    details = []
                    for row in bundle:
                        remaining = row['quantity']
                        if not remaining:
                            continue
                        while True:
                            self._require_actor(before)
                            count = min(99, remaining)
                            result = self.execute('give_item', item_id=row['item_id'], quantity=count, quality=row['quality'])
                            details.append({'item_id': row['item_id'], 'requested': count, 'result': result.get('message')})
                            if result.get('confirmed') is not True:
                                {'message': '组合领取在未完整确认时停止，请核对背包后再领取，避免重复。', 'confirmed': False, 'details': details, 'snapshot': self.refresh(), '_tool_action': action}
                                return
                            remaining -= count
                            if remaining:
                                continue
                    return {'message': '组合物品已逐项领取并确认。', 'confirmed': True, 'details': details, 'snapshot': self.refresh(), '_tool_action': action}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            message = '请求已发送，请在游戏中查看结果。'
            if action == 'configure_class_boosts':
                return self._configure_boosts(before, params)
            try:
                if action == 'set_normal_aggro':
                    return self._set_normal_aggro(before, params)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'set_attack_speed':
                    return self._set_attack_speed(before, params)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'write_equipment_affixes':
                    return self._write_equipment_affixes(before, params.get('request'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'repair_equipment':
                    return self._repair_equipment(before, params.get('scope', 'equipped'), params.get('mode', 'free'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'open_service':
                    return self._open_service(params.get('service'))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'expand_warehouse':
                    return self._expand_warehouse(before)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'set_level':
                    level = _number(params.get('level'), 1, 85, '等级')
                    if level == before['player']['level']:
                        return {'message': '当前已是这个等级，无需修改。', 'snapshot': before}
                    with self.automation.preserve_gm_action():
                        self._send(4, level)
                        self._wait((lambda state: state['player']['level'] == level))
                    return {'message': f'等级已设置为 {level}。', 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'add_gold':
                    amount = _number(params.get('amount'), 1, 150000000, '金币数量')
                    kind = _number(params.get('money_type', 4), 4, 5, '货币类型')
                    field = 'gold' if kind == 4 else 'bound_gold'
                    balance = before['player'][field]
                    if balance + amount > 150000000:
                        raise GMError('金币总额不能超过游戏上限 150000000')
                    with self.automation.preserve_gm_action(inventory_change=True):
                        self._extended(241 if kind == 4 else 245, amount)
                        self._wait((lambda state: state['player'][field] >= balance + amount))
                    after = self.refresh()
                    return {'message': f'已增加 {amount} {'普通' if kind == 4 else '绑定'}金币，余额已确认。', 'snapshot': after}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'add_exp':
                    remaining = _number(params.get('amount'), 1, 100000000, '经验数量')
                    granted = 0
                    with self.automation.preserve_gm_action():
                        while remaining:
                            state = self.refresh()['player']
                            room = state['max_exp'] - state['exp'] - (1 if state['level'] == 85 else 0)
                            if room <= 0:
                                break
                            amount = min(remaining, room)
                            self._extended(240, amount)
                            self._wait((lambda value: value['player']['level'] != state['level'] or value['player']['exp'] != state['exp']))
                            granted += amount
                            remaining -= amount
                    return {'message': f'已增加 {granted} 经验。' + ('已达到游戏经验上限。' if remaining else ''), 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'heal':
                    if before['player']['hp'] == 0:
                        raise GMError('角色已死亡，请先在游戏中复活')
                    with self.automation.preserve_gm_action():
                        self._extended(242)
                        self._wait((lambda state: state['player']['hp'] == state['player']['max_hp'] and state['player']['mp'] == state['player']['max_mp']))
                    after = self.refresh()
                    return {'message': '血量和蓝量已恢复，状态已确认。', 'snapshot': after}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'set_speed':
                    return self._set_movement_speed(before, params)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'learn_skill':
                    skill_id = self._catalog_id('skills', params.get('skill_id'))
                    row = next((row for row in self.catalogs['skills'] if row['id'] == skill_id))
                    if row['job'] != before['player']['job']:
                        raise GMError('只能解锁当前职业的技能')
                    target = _number(params.get('level', 1), 1, row['maxLevel'], '技能等级')
                    return self._learn_skills([(row, target)], before)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'unlock_all_skills':
                    level = params.get('level', 1)
                    if level != 'max':
                        level = _number(level, 1, 1, '技能等级')
                    targets = [(row, row['maxLevel'] if level == 'max' else 1) for row in self.catalogs['skills'] if row['job'] == before['player']['job']]
                    return self._learn_skills(targets, before)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'give_item':
                    item = self._catalog_id('items', params.get('item_id'))
                    count = _number(params.get('quantity', 1), 1, 99, '数量')
                    quality = _number(params.get('quality', 0), 0, 8, '品质')
                    initial = self.read_world()
                    previous = self._inventory_amount(initial, item, quality if quality else None)
                    if previous is None:
                        raise GMError('当前物品库存或品质未确认，领取请求尚未发送')
                    if type(initial.get('bag_free')) is not int or initial['bag_free'] < self._grant_slots(initial, item, count, quality):
                        raise GMError('背包空位不足以保证完整领取；请先腾出空格，尚未发放物品')
                    with self.automation.preserve_gm_action(inventory_change=True):
                        if quality:
                            for _ in range(count):
                                self._require_actor(before)
                                self._send(37, _words(item, quality), expected_identity=tuple(before['actor_identity']))
                        else:
                            self._send(6, _words(item, count), expected_identity=tuple(before['actor_identity']))
                        latest, confirmed = self._observe_world(before, (lambda world: self._inventory_amount(world, item, quality if quality else None) == previous + count))
                    amount = self._inventory_amount(latest, item, quality if quality else None)
                    received = amount - previous if amount is not None else None
                    message = f'已获取 {count} 件物品，库存读回已确认。' if confirmed else f'领取请求已执行，当前观察到增加{received if received is not None else '未知'}件；未完整确认，请核对背包后再操作。'
                    if confirmed:
                        pass
                try:
                    self.user_plans.record_recent(item)
                except (OSError, ValueError):
                    message += ' 最近物品记录未保存，领取结果已确认。'
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'spawn_monster':
                    return self._spawn_monster(before, params)
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action == 'teleport':
                    map_id = self._catalog_id('maps', params.get('map'))
                    x, y = params.get('x'), params.get('y')
                    if (x is None) != (y is None):
                        raise GMError('横纵坐标需要同时填写或同时留空')
                    if x is not None:
                        x, y = _number(x, 1, 998, '横坐标'), _number(y, 1, 998, '纵坐标')
                    original_location = self.read_world()
                    self.monster_waves.stop('手动传送已结束刷怪波次。')
                    self._stop_for_scene_change(action)
                    identity = tuple(before['actor_identity'])
                    self._send(2, map_id, expected_identity=identity)
                    latest, map_confirmed = self._observe_world(before, (lambda world: world['map_id'] == map_id), timeout=4.0)
                    if not map_confirmed:
                        return {'message': '地图传送尚未确认，未继续提交坐标；请查看角色所在地图。', 'confirmed': False, 'snapshot': self.refresh()}
                    if x is not None and y is not None:
                        self._require_actor(before)
                        self._send(7, _words(x, y), expected_identity=identity)
                        latest, confirmed = self._observe_world(before, (lambda world: world['map_id'] == map_id and world['x'] == x and world['y'] == y))
                    else:
                        confirmed = True
                    if confirmed:
                        self._previous_location = {'identity': identity, 'location': {'map': original_location['map_id'], 'x': original_location['x'], 'y': original_location['y']}}
                    return {'message': '传送地点已读回确认。' if confirmed else f'已进入目标地图，当前坐标({latest.get('x')},{latest.get('y')})与请求不同，请查看可通行位置。', 'confirmed': confirmed, 'actual_map': latest.get('map_id'), 'actual_x': latest.get('x'), 'actual_y': latest.get('y'), 'snapshot': self.refresh()}
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            try:
                if action in ('set_exp_rate', 'set_drop_rate'):
                    exp = action == 'set_exp_rate'
                    value = _number(params.get('multiplier'), 1, 100 if exp else 10, '倍率')
                    _, hero, handler = self._player_and_hero()
                    if self.rates and (self.rates.hero, self.rates.handler) != (hero, handler):
                        self._release_rates()
                    if not self.rates:
                        self.rates = RateExtensions(self.server_pid, self.server_info['base'], hero, handler)
                try:
                    if not self.rates.installed:
                        self.rates.recover_owned()
                    self.rates.set('exp' if exp else 'drop', value)
                    self._rate_warning = ''
                except Exception as exc:
                    self._rate_warning = str(exc)
                    try:
                        self._release_rates()
                    except Exception:
                        logging.exception('倍率失败后的入口恢复失败')
                        raise
                    raise
                else:
                    None._rate_warning = None
                    message = f'当前角色{'杀怪经验' if exp else '怪物掉落概率'}倍率 {value} 倍，结算入口及倍率值已确认。'
                    if action == 'set_life_skill':
                        index = _number(params.get('skill_index'), 0, 4, '生活技能')
                        level = _number(params.get('level'), 0, 10, '技能等级')
                        self._send(61, _words(index, level))
                        offset = (17234, 17238, 17242, 17246, 17250)[index]
                        self._wait((lambda state: self._require_actor(before) and self.server.u8(before['actor_identity'][1] + offset) == level))
            except GMError:
                raise
            except Exception as exc:
                raise GMError(str(exc)) from exc
            logging.info('GM action=%s parameters=%s', action, params)
            time.sleep(0.1)
            return {'message': message, 'snapshot': self.refresh()}
        try:
            pass
        except GMError:
            raise
        except Exception as exc:
            raise GMError(str(exc)) from exc
        try:
            pass
        except GMError:
            raise
        except Exception as exc:
            raise GMError(str(exc)) from exc
        try:
            pass
        except GMError:
            raise
        except Exception as exc:
            raise GMError(str(exc)) from exc
        try:
            pass
        except GMError:
            raise
        except Exception as exc:
            raise GMError(str(exc)) from exc

    def close(self):
        with self._lock:
            if getattr(self, 'monster_waves', None):
                self.monster_waves.stop('助手连接已关闭，刷怪波次已停止。')
            if self.automation.running or self.automation._owns_actions:
                try:
                    self.automation.stop('助手连接已关闭，挂机已停止。')
                except Exception:
                    logging.exception('停止挂机动作失败')
            if getattr(self, 'class_boosts', None):
                self._release_boosts()
            self.actions = self.world = self.navigation = None
            if self.rates:
                try:
                    self._release_rates()
                except Exception:
                    logging.exception('恢复服务端原始倍率结算失败')
            if self.storage:
                try:
                    self.storage.close()
                except Exception:
                    logging.exception('恢复扩展仓库原始存取门槛失败')
                self.storage = None
            if self.transport:
                try:
                    self.transport.close()
                except Exception:
                    logging.exception('清理游戏命令入口失败')
                self.transport = None
            if getattr(self, 'affix_broker', None):
                self.affix_broker = None
            self.native_features = None
            if getattr(self, 'equipment_history', None):
                self.equipment_history.entries.clear()
            if self.extensions:
                try:
                    self.extensions.close()
                except Exception:
                    logging.exception('恢复服务端原始命令入口失败')
                self.extensions = None
            for memory in self.client, self.server:
                if memory:
                    memory.close()
            self.client = self.server = None
            self._previous_location = None
            if self._mutex:
                k32.CloseHandle(self._mutex)
                self._mutex = None


# WARNING: Decompyle incomplete
