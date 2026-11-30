"""Crystal GM panel: local web UI + proxy control plane.

Entry point for the Crystal build of the helper. It serves the original panel
UI (web_ui/) and exposes the same /api contract, but the backend talks to the
game through crystal_proxy instead of reading process memory.
"""
from __future__ import annotations

import argparse
import json
import logging
import mimetypes
import os
import secrets
import shutil
import subprocess
import sys
import threading
import time
import urllib.parse
import webbrowser
from http import HTTPStatus
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from crystal_backend import CrystalBackend, GMError

APP_VERSION = "22.0-crystal"
log = logging.getLogger("crystal.server")


class _MemoryLogHandler(logging.Handler):
    def __init__(self, maxlen: int = 200):
        super().__init__()
        self._lock = threading.Lock()
        self._records = []
        self._maxlen = maxlen

    def emit(self, record: logging.LogRecord) -> None:
        entry = {"time": time.strftime("%H:%M:%S", time.localtime(record.created)),
                 "level": record.levelname, "message": self.format(record)}
        with self._lock:
            self._records.append(entry)
            del self._records[:-self._maxlen]

    def dump(self) -> list[dict]:
        with self._lock:
            return list(self._records)


def _json_default(obj):
    if isinstance(obj, Path):
        return str(obj)
    if isinstance(obj, set):
        return sorted(obj)
    if isinstance(obj, bytes):
        return obj.hex()
    return str(obj)


def _boot_payload(backend: CrystalBackend, logs: list[dict]) -> dict:
    backend.ensure_catalog()
    catalogs = backend.catalogs or {}
    return {
        "ok": True,
        "version": APP_VERSION,
        "root": str(backend.root),
        "connected": backend.refresh()["connected"],
        "snapshot": backend.refresh(),
        "quality_names": catalogs.get("quality_names") or ["无", "普通", "稀有", "传说", "神话", "英雄"],
        "job_names": {"0": "战士", "1": "法师", "2": "道士", "3": "刺客"},
        "type_names": {},
        "equipment_types": [],
        "life_skill_names": [],
        "content_sections": {},
        "affix_definitions": catalogs.get("affixes") or [],
        "max_affix_slots": 6,
        "potential_definitions": catalogs.get("awakes") or [],
        "talent_stone_recipes": {},
        "point_weight_presets": {},
        "appearance_data": {},
        "default_automation_config": {},
        "mods": {"root": str(backend.root), "enabled": False},
        "hotkeys": {},
        "capabilities": backend.capabilities(),
        "logs": logs,
    }


def create_server(backend: CrystalBackend, log_handler: _MemoryLogHandler, web_ui_dir: Path, port: int = 0):
    token = secrets.token_urlsafe(24)

    class Handler(BaseHTTPRequestHandler):
        protocol_version = "HTTP/1.1"

        def log_message(self, fmt, *args):
            pass

        def _send_bytes(self, status, data: bytes, content_type: str):
            self.send_response(status)
            self.send_header("Content-Type", content_type)
            self.send_header("Content-Length", str(len(data)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(data)

        def _send_json(self, status, payload):
            raw = json.dumps(payload, ensure_ascii=False, default=_json_default).encode("utf-8")
            self._send_bytes(status, raw, "application/json; charset=utf-8")

        def _check_token(self) -> bool:
            if self.headers.get("X-GM-Token") != token:
                self._send_json(HTTPStatus.FORBIDDEN, {"ok": False, "error": "Invalid session token"})
                return False
            return True

        def _read_json(self):
            length = int(self.headers.get("Content-Length") or 0)
            if length <= 0:
                return {}
            return json.loads(self.rfile.read(length).decode("utf-8"))

        def do_GET(self):
            path = urllib.parse.urlparse(self.path).path
            if path in ("/", "/index.html"):
                index = web_ui_dir / "index.html"
                html = index.read_text(encoding="utf-8").replace("__INJECT_GM_TOKEN__", token)
                self._send_bytes(HTTPStatus.OK, html.encode("utf-8"), "text/html; charset=utf-8")
                return
            if path.startswith("/assets/"):
                name = path[len("/assets/"):]
                target = (web_ui_dir / name).resolve()
                if web_ui_dir.resolve() in target.parents and target.is_file():
                    ctype = mimetypes.guess_type(str(target))[0] or "application/octet-stream"
                    self._send_bytes(HTTPStatus.OK, target.read_bytes(), ctype)
                    return
            # A backend exception must become a JSON error, never a dropped connection:
            # a closed socket looks exactly like "面板连不上游戏".
            if path == "/api/bootstrap":
                if not self._check_token():
                    return
                try:
                    self._send_json(HTTPStatus.OK, _boot_payload(backend, log_handler.dump()))
                except Exception as exc:
                    log.exception("bootstrap failed")
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                return
            if path == "/api/state":
                if not self._check_token():
                    return
                try:
                    snap = backend.refresh()
                    self._send_json(HTTPStatus.OK, {"ok": True, "connected": snap["connected"],
                                                    "root": str(backend.root), "snapshot": snap,
                                                    "mods": {"root": str(backend.root)}, "logs": log_handler.dump()})
                except Exception as exc:
                    log.exception("state failed")
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "connected": False,
                                                    "snapshot": {"connected": False}, "logs": log_handler.dump()})
                return
            if path == "/api/catalogs":
                if not self._check_token():
                    return
                try:
                    self._send_json(HTTPStatus.OK, {"ok": True, "catalogs": backend.catalogs})
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc)})
                return
            self._send_json(HTTPStatus.NOT_FOUND, {"ok": False, "error": "Unknown route"})

        def do_POST(self):
            parsed = urllib.parse.urlparse(self.path)
            path = parsed.path
            if path == "/api/bye":
                self._send_json(HTTPStatus.OK, {"ok": True})
                return
            if not self._check_token():
                return
            try:
                body = self._read_json()
            except Exception as exc:
                self._send_json(HTTPStatus.BAD_REQUEST, {"ok": False, "error": f"JSON 解析失败: {exc}"})
                return

            if path == "/api/proxy/start":
                try:
                    snap = backend.start_proxy()
                    self._send_json(HTTPStatus.OK, {"ok": True, "snapshot": snap, "proxy": snap["proxy"], "logs": log_handler.dump()})
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                return
            if path == "/api/connect":
                try:
                    snap = backend.connect()
                    self._send_json(HTTPStatus.OK, {"ok": True, "connected": True, "root": str(backend.root),
                                                    "snapshot": snap, "catalogs": backend.catalogs, "logs": log_handler.dump()})
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {"ok": False, "connected": False, "error": str(exc), "logs": log_handler.dump()})
                return
            if path == "/api/disconnect":
                backend.close()
                self._send_json(HTTPStatus.OK, {"ok": True, "connected": False, "snapshot": {"connected": False}, "logs": log_handler.dump()})
                return
            if path == "/api/refresh":
                try:
                    snap = backend.refresh()
                    self._send_json(HTTPStatus.OK, {"ok": True, "connected": snap["connected"], "snapshot": snap, "logs": log_handler.dump()})
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                return
            if path == "/api/execute":
                action = body.get("action")
                params = body.get("params") or {}
                if not isinstance(action, str) or not action:
                    self._send_json(HTTPStatus.BAD_REQUEST, {"ok": False, "error": "缺少 action 参数"})
                    return
                if not isinstance(params, dict):
                    self._send_json(HTTPStatus.BAD_REQUEST, {"ok": False, "error": "params 必须是对象"})
                    return
                log.info("执行操作：%s", action)
                try:
                    result = backend.execute(action, **params)
                except GMError as exc:
                    log.warning("%s", exc)
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                    return
                except Exception as exc:
                    log.exception("操作 %s 失败", action)
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                    return
                self._send_json(HTTPStatus.OK, {"ok": True, "result": result, "snapshot": result.get("snapshot"),
                                                "logs": log_handler.dump()})
                return
            if path in ("/api/mods/action", "/api/equipment/apply_class_template"):
                # The BackMir panel funnels these two pages through dedicated routes;
                # on Crystal they are ordinary actions (mostly unsupported, but the
                # panel must get a structured answer instead of a 404).
                action = body.get("action") or ("apply_class_template" if "equipment" in path else "")
                params = body.get("params") or {k: v for k, v in body.items() if k != "action"}
                if not action:
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": "缺少 action 参数", "logs": log_handler.dump()})
                    return
                try:
                    result = backend.execute(action, **(params if isinstance(params, dict) else {}))
                except GMError as exc:
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                    return
                except Exception as exc:
                    log.exception("操作 %s 失败", action)
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                    return
                self._send_json(HTTPStatus.OK, {"ok": True, "result": result, "snapshot": result.get("snapshot"),
                                                "logs": log_handler.dump()})
                return
            if path == "/api/diagnose":
                try:
                    result = backend.execute("diagnose", **body)
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                    return
                self._send_json(HTTPStatus.OK, {"ok": True, "result": result, "logs": log_handler.dump()})
                return
            if path == "/api/backups":
                try:
                    result = backend.execute("list_backups")
                except Exception as exc:
                    self._send_json(HTTPStatus.OK, {"ok": False, "error": str(exc), "logs": log_handler.dump()})
                    return
                self._send_json(HTTPStatus.OK, {"ok": True, "result": result, "logs": log_handler.dump()})
                return
            if path == "/api/shutdown":
                self._send_json(HTTPStatus.OK, {"ok": True})
                threading.Thread(target=lambda: (time.sleep(0.2), os._exit(0)), daemon=True).start()
                return
            self._send_json(HTTPStatus.NOT_FOUND, {"ok": False, "error": "Unknown route"})

    server = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    return server, token


INSTANCE_FILE = Path(__file__).resolve().parent.parent / "logs" / "panel-instance.json"


def _existing_instance() -> str | None:
    """Return the URL of a live panel started earlier, so double-clicks do not pile up."""
    try:
        info = json.loads(INSTANCE_FILE.read_text(encoding="utf-8"))
        port = int(info.get("port") or 0)
    except (OSError, ValueError, TypeError):
        return None
    if port <= 0:
        return None
    import urllib.request
    url = f"http://127.0.0.1:{port}/"
    try:
        with urllib.request.urlopen(url, timeout=1.5) as response:
            if response.status == 200:
                return url
    except Exception:
        return None
    return None


def _remember_instance(port: int) -> None:
    try:
        INSTANCE_FILE.parent.mkdir(parents=True, exist_ok=True)
        INSTANCE_FILE.write_text(json.dumps({"port": port, "pid": os.getpid()}), encoding="utf-8")
    except OSError:
        pass


def _launch_window(url: str, profile_key: str = "default") -> bool:
    env = os.environ
    candidates = [
        Path(env.get("ProgramFiles(x86)", "")) / "Microsoft/Edge/Application/msedge.exe",
        Path(env.get("ProgramFiles", "")) / "Microsoft/Edge/Application/msedge.exe",
        Path(env.get("LOCALAPPDATA", "")) / "Microsoft/Edge/Application/msedge.exe",
        Path(env.get("ProgramFiles", "")) / "Google/Chrome/Application/chrome.exe",
        Path(env.get("LOCALAPPDATA", "")) / "Google/Chrome/Application/chrome.exe",
    ]
    browser = next((c for c in candidates if c.is_file()), None)
    if browser is None:
        for name in ("msedge", "chrome"):
            found = shutil.which(name)
            if found:
                browser = Path(found)
                break
    if browser is None:
        return False
    # A fixed profile makes Edge/Chrome reuse an existing app window (often a stale
    # one pointing at a closed port), so give every panel instance its own profile.
    profile = Path(os.environ.get("TEMP", ".")) / f"crystal-gm-panel-{profile_key}"
    profile.mkdir(parents=True, exist_ok=True)
    cmd = [str(browser), f"--app={url}", f"--user-data-dir={profile}", "--window-size=1360,860",
           "--no-first-run", "--no-default-browser-check", "--disable-extensions"]
    try:
        subprocess.Popen(cmd, close_fds=True)
        return True
    except OSError:
        return False


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="Crystal GM 助手（透明代理 + 本地面板）")
    parser.add_argument("--root", help="游戏根目录（仅用于显示）")
    parser.add_argument("--listen", default="127.0.0.1:7500", help="代理监听地址")
    parser.add_argument("--upstream", default="127.0.0.1:7000", help="Crystal 服务端地址")
    parser.add_argument("--password", help="GM 口令（@LOGIN 后自动提交）")
    parser.add_argument("--gm-host", default="127.0.0.1", help="Crystal 管理接口地址")
    parser.add_argument("--gm-port", type=int, default=6850, help="Crystal 管理接口端口")
    parser.add_argument("--gm-key", help="GMServiceKey（至少 16 字节），配置后启用直连模式")
    parser.add_argument("--gm-key-file", help="从 Crystal 的 Setup.ini 读取 GMServiceKey / GMServicePort")
    parser.add_argument("--port", type=int, default=0, help="面板 HTTP 端口，0 为随机")
    parser.add_argument("--no-window", action="store_true", help="不自动打开窗口")
    parser.add_argument("--no-proxy", action="store_true", help="只连服务端管理接口，不启动聊天代理")
    parser.add_argument("--log-file", help="同时把日志写入该文件（快捷方式启动时排查用）")
    parser.add_argument("--client-dir", help="Crystal 客户端目录（写 gm-settings.ini 用）")
    args = parser.parse_args(argv)

    def _addr(value: str):
        host, _, port = value.rpartition(":")
        return (host or "127.0.0.1", int(port))

    if args.gm_key_file:
        try:
            ini = Path(args.gm_key_file).read_text(encoding="utf-8-sig", errors="replace")
            import re as _re
            found = _re.search(r"^\s*GMServiceKey\s*=\s*(.+)$", ini, _re.M)
            port_match = _re.search(r"^\s*GMServicePort\s*=\s*(\d+)$", ini, _re.M)
            if found and not args.gm_key:
                args.gm_key = found.group(1).strip()
            if port_match and args.gm_port == 6850:
                args.gm_port = int(port_match.group(1))
        except OSError as exc:
            print(f"读取 {args.gm_key_file} 失败：{exc}")

    handler = _MemoryLogHandler()
    handler.setFormatter(logging.Formatter("%(message)s"))
    handlers = [logging.StreamHandler(), handler]
    if args.log_file:
        try:
            log_path = Path(args.log_file)
            log_path.parent.mkdir(parents=True, exist_ok=True)
            handlers.append(logging.FileHandler(log_path, encoding="utf-8"))
        except OSError as exc:
            print(f"日志文件不可用：{exc}")
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(message)s", handlers=handlers)

    # A double-click should focus the panel that is already running instead of
    # starting a second one (stale duplicates used to look like "connect failed").
    if args.port == 0:
        existing = _existing_instance()
        if existing:
            print(f"已有面板在运行：{existing}")
            if not args.no_window:
                _launch_window(existing, "existing")
            return 0

    backend = CrystalBackend(root=args.root, listen=_addr(args.listen),
                             upstream=_addr(args.upstream), gm_password=args.password,
                             gm_socket=(args.gm_host, args.gm_port), gm_key=args.gm_key,
                             client_dir=args.client_dir)
    web_ui = Path(__file__).resolve().parent / "web_ui"
    try:
        backend.reset_client_automation()
        backend._write_loot_rules()
    except Exception as exc:                 # never block startup on a missing client dir
        log.warning("重置挂机开关失败：%s", exc)
    if not args.no_proxy:
        try:
            backend.start_proxy()
        except Exception as exc:                 # keep the panel usable even if the port is busy
            log.error("代理启动失败：%s", exc)
    server, token = create_server(backend, handler, web_ui, args.port)
    port = server.server_address[1]
    url = f"http://127.0.0.1:{port}/"
    _remember_instance(port)
    threading.Thread(target=server.serve_forever, kwargs={"poll_interval": 0.2}, daemon=True).start()
    log.info("面板已启动：%s", url)
    log.info("代理：%s -> %s", args.listen, args.upstream)

    if not args.no_window:
        _launch_window(url, str(port))
    try:
        while True:
            time.sleep(0.5)
    except KeyboardInterrupt:
        backend.close()
        server.shutdown()
    return 0


if __name__ == "__main__":
    sys.exit(main())
