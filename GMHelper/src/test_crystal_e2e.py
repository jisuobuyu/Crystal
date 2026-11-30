"""End-to-end: panel API -> proxy -> fake Crystal server.

Starts the real crystal_server.process, a fake Crystal server, and a fake client
speaking the real frame format; then drives the panel API and asserts the GM
command reached the server inside the client's own session.
"""
import json, re, socket, struct, subprocess, sys, threading, time, urllib.request

import crystal_wire as wire
from test_crystal_proxy import FakeServer, free_port, wait_for

HTTP_PORT = 7821
PROXY_PORT = free_port()
fake = FakeServer()


def call(base, token, path, payload=None):
    data = None if payload is None else json.dumps(payload).encode()
    req = urllib.request.Request(base + path, data=data,
                                 headers={"X-GM-Token": token, "Content-Type": "application/json"},
                                 method="GET" if data is None else "POST")
    return json.loads(urllib.request.urlopen(req, timeout=5).read().decode())


proc = subprocess.Popen([sys.executable, "crystal_server.py", "--no-window", "--port", str(HTTP_PORT),
                         "--listen", f"127.0.0.1:{PROXY_PORT}", "--upstream", f"127.0.0.1:{fake.port}",
                         "--password", "gm-pass"],
                        stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
base = f"http://127.0.0.1:{HTTP_PORT}"
client = None
panel_log: list[str] = []


def _drain_panel_output():
    # keep the pipe empty: an unread pipe eventually blocks the panel's logging
    for line in proc.stdout:
        panel_log.append(line.rstrip())
try:
    threading.Thread(target=_drain_panel_output, daemon=True).start()
    for _ in range(100):
        try:
            html = urllib.request.urlopen(base + "/", timeout=1).read().decode("utf-8")
            break
        except Exception:
            time.sleep(0.1)
    token = re.search(r'__GM_TOKEN__\s*=\s*"([^"]+)"', html).group(1)
    print("1. panel up, token acquired")

    print("2. proxy start:", call(base, token, "/api/proxy/start", {})["ok"])
    client = socket.create_connection(("127.0.0.1", PROXY_PORT), timeout=5)
    client.sendall(wire.frame(wire.C_CLIENT_VERSION, struct.pack("<i", 4) + b"\xde\xad\xbe\xef"))
    assert wait_for(lambda: fake._conn is not None), "upstream not accepted"
    assert wait_for(lambda: len(fake.received) > 0), "client version was not forwarded"
    print("3. fake client connected, client version forwarded:",
          fake.received[0][0] == wire.C_CLIENT_VERSION)

    fake.send(wire.S_CLIENT_VERSION, b"\x01")
    fake.send(wire.S_LOGIN_SUCCESS, struct.pack("<i", 0))
    fake.send(wire.S_START_GAME, struct.pack("<Bi", 1, 1024))
    body = struct.pack("<i", 3) + wire.encode_str("0.map") + wire.encode_str("比奇省")
    body += struct.pack("<HHB", 0, 0, 0) + struct.pack("<ii", 120, 340) + struct.pack("<BBHH", 0, 0, 0, 0)
    fake.send(wire.S_MAP_CHANGED, body)
    fake.send(wire.S_LEVEL_CHANGED, struct.pack("<Hqq", 12, 100, 900))
    fake.send(wire.S_HEALTH_CHANGED, struct.pack("<ii", 55, 33))
    assert wait_for(lambda: "@LOGIN" in fake.chats() and "gm-pass" in fake.chats(), timeout=6)
    print("4. auto @LOGIN + password injected into the player session")

    state = call(base, token, "/api/state")["snapshot"]
    print("5. panel sees connected:", state["connected"], "level:", state["player"]["level"],
          "hp:", state["player"]["hp"], "map:", state["player"]["map_title"],
          "gm:", state["gm_enabled"])

    res = call(base, token, "/api/execute", {"action": "set_level", "params": {"level": 60}})
    assert res["ok"], res
    assert wait_for(lambda: "@LEVEL 60" in fake.chats()), fake.chats()
    print("6. panel action -> injected:", res["result"]["command"])

    res = call(base, token, "/api/execute", {"action": "spawn_monster", "params": {"name": "鸡", "count": 3}})
    assert res["ok"] and wait_for(lambda: "@MOB 鸡 3" in fake.chats()), fake.chats()
    print("7. monster spawn ->", res["result"]["command"])

    res = call(base, token, "/api/execute", {"action": "teleport", "params": {"x": 200, "y": 300}})
    assert res["ok"] and wait_for(lambda: "@MOVE 200 300" in fake.chats())
    print("8. teleport ->", res["result"]["command"])

    extra = [
        ("set_hero_level", {"level": 40}, "@LEVELHERO 40"),
        ("expand_warehouse", {}, "@ADDSTORAGE"),
        ("expand_backpack80", {}, "@ADDINVENTORY"),
        ("set_light", {"light": 4}, "@SETLIGHT 4"),
        ("toggle_ride", {}, "@RIDE"),
        ("recall_pets", {}, "@RECALLMOB 鸡"),
        ("set_quest", {"quest": "main", "state": 2}, "@SETQUEST main 2"),
        ("give_bundle", {"items": [{"name": "A"}, {"name": "B"}]}, "@MAKE A"),
        ("raw_command", {"command": "INFO"}, "@INFO"),
        ("delete_skill", {"name": "Fencing"}, "@DELETESKILL Fencing"),
    ]
    for action, params, expected in extra:
        res = call(base, token, "/api/execute", {"action": action, "params": params})
        assert res["ok"], (action, res)
        assert wait_for(lambda: expected in fake.chats()), (action, fake.chats())
        print(f"9. {action:20} -> {expected}")

    res = call(base, token, "/api/execute", {"action": "unlock_all_skills", "params": {"level": 3}})
    assert res["ok"] and res["result"]["count"] > 90, res
    assert wait_for(lambda: "@GIVESKILL FireBall 3" in fake.chats(), timeout=8)
    print("10. unlock_all_skills ->", res["result"]["count"], "条指令")

    res = call(base, token, "/api/execute", {"action": "heal", "params": {}})
    assert res["ok"] is False and ("管理接口" in res["error"] or "Crystal" in res["error"]), res
    print("11. proxy-only heal ->", res["error"])

    res = call(base, token, "/api/mods/action", {"action": "toggle_superman", "params": {}})
    assert res["ok"] and wait_for(lambda: "@SUPERMAN" in fake.chats()), res
    print("12. /api/mods/action -> @SUPERMAN")

    res = call(base, token, "/api/equipment/apply_class_template", {"action": "apply_class_template"})
    assert res["ok"] is False and "模板" in res["error"], res
    print("13. /api/equipment/apply_class_template ->", res["error"])

    res = call(base, token, "/api/diagnose", {})
    assert res["ok"] and any(c["name"] == "代理监听" and c["ok"] for c in res["result"]["checks"]), res
    print("14. /api/diagnose ->", res["result"]["message"])

    res = call(base, token, "/api/execute", {"action": "backup", "params": {}})
    assert res["ok"] and res["result"]["path"].endswith(".json"), res
    print("15. backup ->", res["result"]["path"].split(chr(92))[-1])

    res = call(base, token, "/api/backups", {})
    assert res["ok"] and res["result"]["backups"], res
    print("16. /api/backups ->", len(res["result"]["backups"]), "个")

    boot = call(base, token, "/api/bootstrap")
    assert boot["capabilities"]["supported"], boot["capabilities"]
    print("17. capabilities: supported =", len(boot["capabilities"]["supported"]),
          "unsupported =", len(boot["capabilities"]["unsupported"]))

    print("18. chats observed by server:", fake.chats()[:8], "...")
    print("ALL GOOD")
finally:
    try:
        call(base, token, "/api/shutdown", {})
    except Exception:
        pass
    time.sleep(0.4)
    if proc.poll() is None:
        proc.kill()
    if client:
        client.close()
    fake.close()
    print("--- panel log tail ---")
    print("\n".join(panel_log[-8:]))
