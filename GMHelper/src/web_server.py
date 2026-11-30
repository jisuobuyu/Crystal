'''BackMir 3.11.01 GM Assistant v20 — Modern Local Web UI Server & Desktop Launcher.

Runs all BackMirGM operations on a single dedicated worker thread, exposes a
localhost-only token-authenticated JSON API, and opens a standalone native
desktop window via Microsoft Edge (--app mode) with zero extra binary bloat.
'''

from __future__ import annotations
import argparse
from collections import deque
from concurrent.futures import Future
import ctypes
from ctypes import wintypes
from datetime import datetime
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import logging
import mimetypes
import os
from pathlib import Path
import platform
import queue
import secrets
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import urllib.parse
import webbrowser
from typing import Any
from gm_backend import BackMirGM, GMError
from game_world import TYPE_NAMES, EQUIPMENT_TYPES
from equipment_affixes import AFFIX_DEFINITIONS, MAX_STARS
from equipment_native import POTENTIAL_DEFINITIONS, TALENT_STONE_RECIPES
from equipment_workbench import batch_template_requests
from content_catalog import (LIFE_SKILL_NAMES, SECTION_NAMES, POINT_PRESETS as POINT_WEIGHT_PRESETS)
from content_data import DATA as CONTENT_DATA
from appearance_data import DATA as APPEARANCE_DATA
from loot_rules import DEFAULT_CONFIG as DEFAULT_AUTOMATION_CONFIG
from gameplay_mods import GameplayMods
APP_VERSION = '22.0'
QUALITY_NAMES = ('普通', '良品', '精致', '无暇', '完美', '卓越', '登峰', '传说', '史诗')
JOB_NAMES = {0: '战士', 1: '法师', 2: '道士', 3: '刺客'}

def find_game_root(explicit: str | None=None) -> Path:
    if explicit:
        return Path(explicit).expanduser().resolve()
    origin = Path(sys.executable).resolve().parent if getattr(sys, 'frozen', False) else Path(__file__).resolve().parent
    for candidate in origin, *origin.parents:
        if not (candidate / 'Bin').is_dir():
            continue
        if not (candidate / 'conf').is_dir():
            continue
        return candidate
    return origin

def resolve_web_ui_dir() -> Path:
    candidates = []
    meipass = getattr(sys, '_MEIPASS', None)
    if meipass:
        candidates.append(Path(meipass) / 'web_ui')
        candidates.append(Path(meipass) / 'assist' / 'web_ui')
    here = Path(__file__).resolve().parent
    candidates.append(here / 'web_ui')
    if getattr(sys, 'frozen', False):
        exe_dir = Path(sys.executable).resolve().parent
        candidates.append(exe_dir / 'assist' / 'web_ui')
        candidates.append(exe_dir / 'web_ui')
    for path in candidates:
        if (path / 'index.html').is_file():
            return path
    return here / 'web_ui'

class _MemoryLogHandler(logging.Handler):
    def __init__(self, maxlen: int=200):
        super().__init__()
        self._lock = threading.Lock()
        self._records = deque(maxlen=maxlen)

    def emit(self, record: logging.LogRecord) -> None:
        entry = {'time': datetime.fromtimestamp(record.created).strftime('%H:%M:%S'), 'level': record.levelname, 'message': self.format(record)}
        with self._lock:
            self._records.append(entry)

    def dump(self) -> list[dict[str, str]]:
        with self._lock:
            return list(self._records)


class GMWorker:
    '''Single-threaded executor for all BackMirGM calls plus periodic maintenance.'''

    def __init__(self, game_root: Path):
        self.gm = BackMirGM(game_root)
        self.mods = GameplayMods(game_root)
        self._queue = queue.Queue()
        self._stop = threading.Event()
        self._last_snapshot = {'connected': False}
        self._last_state_at = 0.0
        self._thread = threading.Thread(target=self._loop, name='gm-worker', daemon=True)
        self._thread.start()

    def call(self, fn, timeout: float=30.0) -> Any:
        fut = Future()
        self._queue.put((fn, fut))
        return fut.result(timeout=timeout)

    def shutdown(self) -> None:
        if self._stop.is_set():
            return
        self._stop.set()
        fut = Future()
        self._queue.put((self._safe_close, fut))
        self._queue.put(None)
        try:
            fut.result(timeout=5.0)
            return
        except Exception:
            return

    def _safe_close(self) -> None:
        try:
            self.gm.close()
        except Exception:
            pass
        self._last_snapshot = {'connected': False}

    def _enrich_snapshot(self, snap: dict[str, Any]) -> dict[str, Any]:
        if not (isinstance(snap, dict) and snap.get('connected') and isinstance(snap.get('player'), dict)):
            return snap
        if self.gm.world is not None:
            try:
                w = self.gm.world.read()
                snap['player']['map_id'] = w.get('map_id')
                snap['player']['x'] = w.get('x')
                snap['player']['y'] = w.get('y')
                snap['player']['bag_free'] = w.get('bag_free')
                snap['player']['bag_slots'] = w.get('bag_slots')
            except Exception:
                pass
            return snap
        return snap

    def _loop(self) -> None:
        next_tick = time.monotonic() + 0.25
        while not self._stop.is_set():
            wait = max(0.02, next_tick - time.monotonic())
            try:
                item = self._queue.get(timeout=wait)
            except queue.Empty:
                item = None
            if item is not None:
                if item is None:
                    return
                fn, fut = item
                if not fut.set_running_or_notify_cancel():
                    continue
                try:
                    res = fn()
                    if isinstance(res, dict):
                        if 'snapshot' in res and isinstance(res['snapshot'], dict):
                            self._last_snapshot = self._enrich_snapshot(res['snapshot'])
                            self._last_state_at = time.monotonic()
                        elif 'connected' in res:
                            self._last_snapshot = self._enrich_snapshot(res)
                            self._last_state_at = time.monotonic()
                    fut.set_result(res)
                except Exception as exc:
                    fut.set_exception(exc)
            now = time.monotonic()
            if now >= next_tick:
                next_tick = now + 0.25
                self._tick()

    def _tick(self) -> None:
        if self.gm.client is None or self.gm.server is None:
            return
        try:
            if not (self.gm.client.alive() and self.gm.server.alive()):
                self.gm.close()
                self._last_snapshot = {'connected': False}
                logging.warning('游戏进程已关闭，连接已自动断开。')
                return
            self.gm.maintain_rates()
            self.gm.automation_tick()
            if self.gm.monster_waves.running:
                self.gm.monster_waves.tick()
            if self.mods.root != self.gm.root:
                self.mods.switch_root(self.gm.root)
            self.mods.tick(self.gm)
            if time.monotonic() - self._last_state_at >= 0.8:
                self._last_snapshot = self._enrich_snapshot(self.gm.refresh())
                self._last_state_at = time.monotonic()
                return
        except Exception as exc:
            logging.debug('后台轮询异常: %s', exc)


def _json_default(obj: Any) -> Any:
    if isinstance(obj, Path):
        return str(obj)
    if isinstance(obj, set):
        return sorted(obj)
    if isinstance(obj, bytes):
        return obj.hex()
    return str(obj)

def _classify_connect_error(msg: str) -> str:
    if '管理员' in msg or '拒绝访问' in msg:
        return '请关闭本助手后，右键点击「BackMir GM助手.exe」选择【以管理员身份运行】。'
    if '未检测到运行中' in msg:
        return '请先双击启动游戏，登录并进入单机角色画面后，再点击「连接游戏」。'
    if '尚未进入单机角色' in msg or '没有活动角色' in msg:
        return '游戏已启动，但您还停留在登录或选人界面；请先进入游戏地图后再连接。'
    if '不一致' in msg or '不匹配' in msg:
        return '本助手严格适配 BackMir 3.11.01 FullVersion@704，请确认游戏版本或点击左侧「方案与诊断」查看详细文件校验。'
    if '另一个 GM 助手' in msg:
        return '后台已有一个 GM 助手在运行，请先关闭旧窗口。'
    return '可切换到左侧「方案与诊断」点击一键环境诊断，快速定位原因。'

def create_server(worker: GMWorker, log_handler: _MemoryLogHandler, web_ui_dir: Path, port: int=0):
    token = secrets.token_urlsafe(24)
    shutdown_event = threading.Event()
    activity = {'last_seen': 0.0, 'bye_at': 0.0}
    def mark_seen():
        activity['last_seen'] = time.monotonic()
        activity['bye_at'] = 0.0

    class Handler(BaseHTTPRequestHandler):
        protocol_version = 'HTTP/1.1'
        def log_message(self, format: str, *args: Any) -> None:
            pass

        def _send_bytes(self, status: int, data: bytes, content_type: str) -> None:
            self.send_response(status)
            self.send_header('Content-Type', content_type)
            self.send_header('Content-Length', str(len(data)))
            self.send_header('Cache-Control', 'no-store')
            self.end_headers()
            self.wfile.write(data)

        def _send_json(self, status: int, payload: dict[str, Any]) -> None:
            raw = json.dumps(payload, ensure_ascii=False, default=_json_default).encode('utf-8')
            self._send_bytes(status, raw, 'application/json; charset=utf-8')

        def _check_token(self) -> bool:
            if self.headers.get('X-GM-Token') != token:
                self._send_json(HTTPStatus.FORBIDDEN, {'ok': False, 'error': 'Invalid session token'})
                return False
            mark_seen()
            return True

        def _read_json(self) -> dict[str, Any]:
            length = int(self.headers.get('Content-Length') or 0)
            if length <= 0:
                return {}
            body = self.rfile.read(length)
            return json.loads(body.decode('utf-8'))

        def do_GET(self) -> None:
            parsed = urllib.parse.urlparse(self.path)
            path = parsed.path
            if path == '/' or path == '/index.html':
                mark_seen()
                index_file = web_ui_dir / 'index.html'
                html = index_file.read_text(encoding='utf-8').replace('__INJECT_GM_TOKEN__', token)
                self._send_bytes(HTTPStatus.OK, html.encode('utf-8'), 'text/html; charset=utf-8')
                return
            if path.startswith('/assets/'):
                rel = path[len('/assets/'):]
                if '..' in rel or rel.startswith('/'):
                    self._send_json(HTTPStatus.FORBIDDEN, {'ok': False, 'error': 'Forbidden'})
                    return
                target = (web_ui_dir / rel).resolve()
                if not (str(target).startswith(str(web_ui_dir.resolve())) and target.is_file()):
                    self._send_json(HTTPStatus.NOT_FOUND, {'ok': False, 'error': 'Not found'})
                    return
                ctype, _ = mimetypes.guess_type(str(target))
                if not ctype:
                    ctype = 'application/octet-stream'
                if ctype.startswith('text/') or ctype.endswith('javascript') or ctype.endswith('json'):
                    ctype += '; charset=utf-8'
                self._send_bytes(HTTPStatus.OK, target.read_bytes(), ctype)
                return
            if path == '/api/bootstrap':
                if not self._check_token():
                    return
                def _boot():
                    connected = worker.gm.client is not None and worker.gm.server is not None
                    snap = worker._last_snapshot if connected else {'connected': False}
                    return {'ok': True, 'version': APP_VERSION, 'root': str(worker.gm.root), 'connected': connected, 'snapshot': snap, 'quality_names': list(QUALITY_NAMES), 'job_names': JOB_NAMES, 'type_names': {str(k): v for k, v in TYPE_NAMES.items()}, 'equipment_types': sorted(EQUIPMENT_TYPES), 'life_skill_names': list(LIFE_SKILL_NAMES), 'content_sections': SECTION_NAMES, 'affix_definitions': AFFIX_DEFINITIONS, 'max_affix_slots': MAX_STARS, 'potential_definitions': POTENTIAL_DEFINITIONS, 'talent_stone_recipes': TALENT_STONE_RECIPES, 'point_weight_presets': POINT_WEIGHT_PRESETS, 'appearance_data': APPEARANCE_DATA, 'default_automation_config': DEFAULT_AUTOMATION_CONFIG, 'mods': worker.mods.snapshot(), 'hotkeys': {'F9': '开始/暂停挂机', 'F10': '停止挂机', 'F11': '一键满血满蓝'}, 'logs': log_handler.dump()}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_boot))
                except Exception as exc:
                    self._send_json(HTTPStatus.INTERNAL_SERVER_ERROR, {'ok': False, 'error': str(exc)})
                return
            if path == '/api/state':
                if not self._check_token():
                    return
                def _state():
                    connected = worker.gm.client is not None and worker.gm.server is not None
                    snap = worker._last_snapshot if connected else {'connected': False}
                    return {'ok': True, 'connected': connected, 'root': str(worker.gm.root), 'snapshot': snap, 'mods': worker.mods.snapshot(), 'logs': log_handler.dump()}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_state))
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {'ok': False, 'error': str(exc), 'connected': False})
                return
            if path == '/api/catalogs':
                if not self._check_token():
                    return
                def _cats():
                    return {'ok': True, 'catalogs': worker.gm.catalogs}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_cats))
                except Exception as exc:
                    self._send_json(HTTPStatus.INTERNAL_SERVER_ERROR, {'ok': False, 'error': str(exc)})
                return
            self._send_json(HTTPStatus.NOT_FOUND, {'ok': False, 'error': 'Unknown route'})

        def do_POST(self) -> None:
            parsed = urllib.parse.urlparse(self.path)
            path = parsed.path
            if path == '/api/bye':
                qs = urllib.parse.parse_qs(parsed.query)
                if (qs.get('token') or [''])[0] == token:
                    activity['bye_at'] = time.monotonic()
                self._send_json(HTTPStatus.OK, {'ok': True})
                return
            if not self._check_token():
                return
            try:
                body = self._read_json()
            except Exception as exc:
                self._send_json(HTTPStatus.BAD_REQUEST, {'ok': False, 'error': f'JSON 解析失败: {exc}'})
            if path == '/api/connect':
                def _conn():
                    logging.info('连接游戏：开始')
                    snap = worker.gm.connect()
                    if worker.mods.root != worker.gm.root:
                        worker.mods.switch_root(worker.gm.root)
                    logging.info(snap.get('message', '已连接游戏。'))
                    return {'ok': True, 'connected': True, 'root': str(worker.gm.root), 'snapshot': snap, 'catalogs': worker.gm.catalogs, 'mods': worker.mods.snapshot(), 'logs': log_handler.dump()}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_conn, timeout=20.0))
                except Exception as exc:
                    msg = str(exc)
                    logging.error('连接游戏失败：%s', msg)
                    self._send_json(HTTPStatus.OK, {'ok': False, 'connected': False, 'error': msg, 'hint': _classify_connect_error(msg), 'logs': log_handler.dump()})
                return
            if path == '/api/disconnect':
                def _disc():
                    worker.gm.close()
                    worker._last_snapshot = {'connected': False}
                    logging.info('已手动断开游戏连接。')
                    return {'ok': True, 'connected': False, 'snapshot': {'connected': False}, 'logs': log_handler.dump()}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_disc))
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {'ok': False, 'error': str(exc)})
                return
            if path == '/api/refresh':
                def _ref():
                    if worker.gm.client is None or worker.gm.server is None:
                        return {'ok': True, 'connected': False, 'snapshot': {'connected': False}}
                    snap = worker.gm.refresh()
                    return {'ok': True, 'connected': True, 'snapshot': snap, 'logs': log_handler.dump()}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_ref))
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {'ok': False, 'error': str(exc)})
                return
            if path == '/api/execute':
                action = body.get('action')
                params = body.get('params') or {}
                if not isinstance(action, str) or not action:
                    self._send_json(HTTPStatus.BAD_REQUEST, {'ok': False, 'error': '缺少 action 参数'})
                    return
                if not isinstance(params, dict):
                    self._send_json(HTTPStatus.BAD_REQUEST, {'ok': False, 'error': 'params 必须是对象'})
                    return
                def _exec():
                    logging.info('执行操作：%s', action)
                    res = worker.gm.execute(action, **params)
                    if isinstance(res, dict) and res.get('message'):
                        logging.info('%s', res['message'])
                    return {'ok': True, 'result': res, 'snapshot': res.get('snapshot') if isinstance(res, dict) and 'snapshot' in res else worker._last_snapshot, 'logs': log_handler.dump()}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_exec, timeout=60.0))
                except Exception as exc:
                    msg = str(exc)
                    logging.error('操作 %s 失败：%s', action, msg)
                    self._send_json(HTTPStatus.OK, {'ok': False, 'error': msg, 'logs': log_handler.dump()})
                return
            if path == '/api/equipment/apply_class_template':
                tags = body.get('tags') or []
                job = body.get('job')
                def _apply_tpl():
                    eq = worker.gm.execute('read_equipment')
                    target_job = job if isinstance(job, int) else job if 0 <= job <= 3 else eq['snapshot']['player']['job']
                    requests = batch_template_requests(eq['equipment'], tags, job=target_job)
                    if len(requests) == 1:
                        res = worker.gm.execute('write_equipment_affixes', request=requests[0])
                    else:
                        res = worker.gm.execute('write_equipment_affixes_batch', requests=requests)
                    return {'ok': True, 'result': res, 'snapshot': res.get('snapshot', worker._last_snapshot), 'logs': log_handler.dump()}

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_apply_tpl, timeout=60.0))
                except Exception as exc:
                    logging.error('套用职业词缀模板失败：%s', exc)
                    self._send_json(HTTPStatus.OK, {'ok': False, 'error': str(exc), 'logs': log_handler.dump()})
                return
            if path == '/api/mods/action':
                op = body.get('op')
                def _mods_op():
                    if op == 'toggle':
                        mods_state = worker.mods.toggle_module(str(body.get('module')), bool(body.get('enabled')))
                        return {'ok': True, 'mods': mods_state, 'message': '玩法扩展开关已更新。'}
                    if op == 'start_rift':
                        res = worker.mods.start_rift_floor(worker.gm, int(body.get('floor', 1)))
                        return {'ok': True, **res, 'logs': log_handler.dump()}
                    if op == 'refresh_bounties':
                        mods_state = worker.mods.refresh_bounties()
                        return {'ok': True, 'mods': mods_state, 'message': '悬赏委托板已刷新。'}
                    if op == 'claim_bounty':
                        res = worker.mods.claim_bounty(worker.gm, str(body.get('bounty_id')))
                        return {'ok': True, **res, 'logs': log_handler.dump()}
                    if op == 'trigger_ambush':
                        res = worker.mods.trigger_ambush(worker.gm)
                        return {'ok': True, **res, 'logs': log_handler.dump()}
                    if op == 'set_ambush_interval':
                        mods_state = worker.mods.set_ambush_interval(int(body.get('minutes', 5)))
                        return {'ok': True, 'mods': mods_state, 'message': '乱入间隔已保存。'}
                    if op == 'cube_forge':
                        res = worker.mods.cube_forge(worker.gm, str(body.get('forge_op')), int(body.get('tag')))
                        return {'ok': True, **res, 'logs': log_handler.dump()}
                    raise ValueError('未知玩法扩展指令')

                try:
                    self._send_json(HTTPStatus.OK, worker.call(_mods_op, timeout=60.0))
                except Exception as exc:
                    logging.error('玩法扩展操作失败：%s', exc)
                    self._send_json(HTTPStatus.OK, {'ok': False, 'error': str(exc), 'logs': log_handler.dump()})
                return
            if path == '/api/shutdown':
                shutdown_event.set()
                self._send_json(HTTPStatus.OK, {'ok': True})
                return
            self._send_json(HTTPStatus.NOT_FOUND, {'ok': False, 'error': 'Unknown route'})


    server = ThreadingHTTPServer(('127.0.0.1', port), Handler)
    server.daemon_threads = True
    return server, shutdown_event, activity

def _find_app_browser() -> str | None:
    env_prog_x86 = os.environ.get('ProgramFiles(x86)', 'C:\\Program Files (x86)')
    env_prog = os.environ.get('ProgramFiles', 'C:\\Program Files')
    env_local = os.environ.get('LOCALAPPDATA', '')
    candidates = [Path(env_prog_x86) / 'Microsoft' / 'Edge' / 'Application' / 'msedge.exe', Path(env_prog) / 'Microsoft' / 'Edge' / 'Application' / 'msedge.exe', Path(env_local) / 'Microsoft' / 'Edge' / 'Application' / 'msedge.exe', Path(env_prog) / 'Google' / 'Chrome' / 'Application' / 'chrome.exe', Path(env_prog_x86) / 'Google' / 'Chrome' / 'Application' / 'chrome.exe', Path(env_local) / 'Google' / 'Chrome' / 'Application' / 'chrome.exe']
    for path in candidates:
        if path.is_file():
            return str(path)
    for name in ('msedge', 'chrome'):
        found = shutil.which(name)
        if not found:
            continue
        return found

def launch_desktop_app(url: str, shutdown_event: threading.Event, activity: dict[str, float]) -> None:
    browser = _find_app_browser()
    profile_dir = None
    proc = None
    if browser:
        profile_dir = tempfile.mkdtemp(prefix='backmir_gm_v21_')
        cmd = [browser, f'--app={url}', f'--user-data-dir={profile_dir}', '--window-size=1360,860', '--new-window', '--no-proxy-server', '--no-first-run', '--no-default-browser-check', '--disable-extensions', '--disable-features=TranslateUI']
        proc = subprocess.Popen(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    else:
        webbrowser.open(url)
    started_at = time.monotonic()
    try:
        while not shutdown_event.is_set():
            time.sleep(0.3)
            now = time.monotonic()
            last_seen = activity.get('last_seen', 0.0)
            bye_at = activity.get('bye_at', 0.0)
            if bye_at > 0 and now - bye_at >= 2.5:
                break
            if last_seen > 0 and now - last_seen >= 10.0:
                break
            if last_seen == 0.0 and now - started_at >= 45.0:
                break
        if proc is not None and proc.poll() is None:
            proc.terminate()
    finally:
        if profile_dir:
            try:
                shutil.rmtree(profile_dir, ignore_errors=True)
            except Exception:
                pass

def setup_logging(game_root: Path) -> _MemoryLogHandler:
    root_logger = logging.getLogger()
    root_logger.setLevel(logging.INFO)
    mem_handler = _MemoryLogHandler(maxlen=250)
    mem_handler.setFormatter(logging.Formatter('%(message)s'))
    root_logger.addHandler(mem_handler)
    try:
        log_dir = game_root / 'assist'
        if log_dir.is_dir():
            fh = logging.FileHandler(log_dir / 'gm_helper.log', encoding='utf-8')
            fh.setFormatter(logging.Formatter('%(asctime)s %(levelname)s %(message)s'))
            root_logger.addHandler(fh)
    except OSError:
        pass
    return mem_handler

def start_global_hotkeys(worker: GMWorker, stop_event: threading.Event) -> threading.Thread:
    '''Register F9 (toggle automation), F10 (stop), F11 (heal) globally via Win32.'''

    WM_HOTKEY = 786
    VK_F9, VK_F10, VK_F11 = 120, 121, 122
    def _run():
        user32 = ctypes.windll.user32
        registered = []
        for hk_id, vk in (1, VK_F9), (2, VK_F10), (3, VK_F11):
            try:
                if user32.RegisterHotKey(None, hk_id, 0, vk):
                    registered.append(hk_id)
            except Exception:
                continue
        msg = wintypes.MSG()
        try:
            while not stop_event.is_set():
                if user32.PeekMessageW(ctypes.byref(msg), None, 0, 0, 1):
                    if msg.message == WM_HOTKEY:
                        hk = msg.wParam
            try:
                if hk == 1:
                    def _toggle_auto():
                        if worker.gm.client is None:
                            return
                        auto = worker.gm.automation
                        if auto.running:
                            if auto.paused:
                                auto.resume_user()
                                logging.info('[快捷键 F9] 已继续挂机。')
                                return
                            auto.pause_user()
                            logging.info('[快捷键 F9] 已暂停挂机。')
                            return
                        cfg = dict(auto.config)
                        if not (cfg.get('attack_enabled') or cfg.get('loot_enabled')):
                            cfg['loot_enabled'] = True
                        auto.configure(cfg)
                        mode = 'combat_loot' if cfg.get('attack_enabled') else 'loot'
                        worker.gm.execute('start_automation', mode=mode)
                        logging.info('[快捷键 F9] 已启动挂机（%s）。', mode)

                    worker.call(_toggle_auto, timeout=5.0)
            except Exception as exc:
                logging.warning('[快捷键] 执行失败：%s', exc)
        except Exception:
            pass
        for hk_id in registered:
            try:
                user32.UnregisterHotKey(None, hk_id)
            except Exception:
                continue

    t = threading.Thread(target=_run, name='gm-hotkeys', daemon=True)
    t.start()
    return t

def main(argv: list[str] | None=None) -> int:
    parser = argparse.ArgumentParser(description='BackMir 3.11.01 GM Assistant v21')
    parser.add_argument('--root', help='Explicit BackMir game root directory')
    parser.add_argument('--port', type=int, default=0, help='HTTP port (default: ephemeral)')
    parser.add_argument('--no-browser', action='store_true', help='Serve HTTP only without opening desktop window')
    parser.add_argument('--legacy-tk', action='store_true', help='Launch legacy Tkinter UI')
    args = parser.parse_args(argv)
    if args.legacy_tk:
        import gm_gui
        gm_gui.main()
        return 0
    game_root = find_game_root(args.root)
    log_handler = setup_logging(game_root)
    web_ui_dir = resolve_web_ui_dir()
    worker = GMWorker(game_root)
    server, shutdown_event, activity = create_server(worker, log_handler, web_ui_dir, port=args.port)
    actual_port = server.server_address[1]
    url = f'http://127.0.0.1:{actual_port}/'
    serve_thread = threading.Thread(target=server.serve_forever, kwargs={'poll_interval': 0.2}, daemon=True)
    serve_thread.start()
    start_global_hotkeys(worker, shutdown_event)
    logging.info('BackMir GM 助手 v%s 已就绪（%s · 全局热键 F9/F10/F11 已启用）', APP_VERSION, url)
    if args.no_browser:
        print(f'READY {url}', flush=True)
        try:
            while not shutdown_event.is_set():
                time.sleep(0.3)
        except KeyboardInterrupt:
            pass
    else:
        launch_desktop_app(url, shutdown_event, activity)
    shutdown_event.set()
    server.shutdown()
    server.server_close()
    worker.shutdown()
    return 0

if __name__ == '__main__':
    raise SystemExit(main())
