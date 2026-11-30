# BackMir GM 助手 v22 — 二进制分析与源码还原报告

> 分析对象：`GMHelper/BackMir GM助手_v22.exe`
> 样本 SHA-256：`5DC0827A34D76763404832D8E5B536561F5545F592B4C6952F84410AED185716`
> 大小：12,433,734 字节（约 11.9 MiB）

## 1. 它是什么

一个**单机模式的《BackMir》(3.11.01 FullVersion@704) 客户端 GM / 修改工具**。它不修改磁盘上的任何可执行文件，
而是在游戏运行时向**客户端进程内存**里写入补丁、向**游戏窗口的处理函数**注入一小段 x86 跳板代码，
并复用游戏自己的协议加密，把 GM 指令作为合法的客户端请求发出去。

- 版本自称：`BackMir 3.11.01 GM Assistant v20`，`APP_VERSION = '22.0'`
- 打包方式：**PyInstaller onefile**
- 运行时：**CPython 3.13**（内嵌 `python313.dll`）
- 界面：本地 HTTP 服务 + Edge/Chrome `--app` 窗口（无 Electron、无 Qt）
- 授权对象：只允许**本机单机**（见第 5 节，硬性校验）

## 2. 封装结构

| 项 | 值 |
|---|---|
| PE 架构 | i386（32 位），6 个节，`.text` 仅 188 KB |
| 引导镜像 | 12,107,078 字节的 CArchive |
| CArchive 条目 | 1007 个文件 |
| PYZ 归档 | 255 个模块 |
| 关键资源 | `web_ui/`（index.html + app.js + pages_core.js + pages_extra.js + styles.css）、`assist/catalog.json`、tcl/tk 运行时 |
| 原生依赖 | `python313.dll`、`libcrypto-3.dll`、`libssl-3.dll`、`libffi-8.dll`、`pyexpat`、`select`、`unicodedata`、`winsound` |

`assist/catalog.json` 是**从运行中的客户端 Lua 配置里抓取**的静态数据表（`source: running-client-Lua-config`），
记录了它适配的游戏可执行文件哈希 `296ffd48…c6967`，含 900 件物品、227 种怪物、53 个技能、68 张地图。

## 3. 运行时架构

```
msedge --app=http://127.0.0.1:<port>/
        │  X-GM-Token: <secrets.token_urlsafe(24)>
        ▼
ThreadingHTTPServer(('127.0.0.1', 0))     web_server.py
        │  只把请求排进队列，保证所有 GM 操作串行
        ▼
GMWorker（单线程 + Future）                 web_server.py
        ▼
BackMirGM（83 个方法 / 42 项 capability）   gm_backend.py
        ├── ProcessMemory ── RPM/WPM/VirtualAllocEx/线程挂起补丁   win32_memory.py
        ├── ClientTransport ── SendMessageTimeoutW + WndProc 跳板  gm_transport.py
        └── NativeFeatureBroker ── 运行时生成 x86 机器码并回填     native_feature_broker.py
```

关键点：**所有操作都在唯一的工作线程上执行**（`gm-worker`），HTTP 层只做转发，避免多线程同时读写游戏内存。

## 4. 与游戏交互的三条通道

### 4.1 直接内存读写
`win32_memory.ProcessMemory` 封装 `OpenProcess / ReadProcessMemory / WriteProcessMemory / VirtualAllocEx / VirtualFreeEx`，
提供 `read / u32 / i32 / u8 / cstring / write / allocate / free`。所有 GM 数值（等级、金币、经验、装备词条、仓库页数……）
最终都落到具体偏移上读写。

### 4.2 窗口消息 + WndProc 子类化（最精巧的一处）
`gm_transport.ClientTransport` 不自己实现协议加密，而是**劫持游戏窗口的消息处理函数**：

1. 在客户端进程内 `VirtualAllocEx` 一块 4 KB 缓冲区；
2. 现场拼出 x86 指令，经 `SetWindowLongA` 把窗口的 WndProc 换成自己的跳板；
3. 自定义消息号 `MESSAGE = 33969`，用 `cookie` 区分四类子命令：
   `COOKIE(0xB3110001)` 发送数据、`RELEASE` 卸载、`CALL` 调用任意 thiscall 方法、`STOP` 停止挂机；
4. 宿主侧用 `SendMessageTimeoutW(hwnd, 33969, cookie, value, 3, 5000, &result)` 触发，
   **在游戏的窗口线程上**执行，天然拥有该线程的 TLS、CRC 与会话密钥；
5. 数据面：客户端内存里构造 `{buf_ptr, len, …}` 对象（`struct.pack('<5I', 0, payload_addr, len, 0, 128)`），
   请求体是 `struct.pack('<6I', 24, 1051, 0, handler_id, operation, parameter)`；
6. 卸载时把原 WndProc 写回，并校验返回值。

因此它发出的包在游戏看来**就是这个客户端自己发的**——不 patch 磁盘文件、不猜密钥。

### 4.3 原生代码补丁
`native_*` 系列（`native_features`、`native_feature_broker`、`native_monster_features`、`native_pet_features`、`rate_extensions`）
按功能需要现场生成 x86 机器码：

- `build_paralysis_probability` / `build_revive_cooldown` / `build_shield_cost_percent` 等函数直接 `bytes` 拼接指令；
- `ClientTransport.register_wrapper(code, offset)` 把生成的桩写进缓冲区并 `FlushInstructionCache`；
- `ProcessMemory.patch_code(address, expected, replacement)` 做**带校验的原位补丁**：挂起该进程全部线程、
  比对原始字节、写入、失败回滚，并把清理失败与真实状态一并抛出（`CodePatchError`）。

这类补丁是**内存态**的，关掉游戏即消失；但补丁期间崩游戏的概率不低，工具因此内置了备份/恢复（`gm_backup`、`gm_restore`）。

## 5. 安全边界（它自己设的限制）

| 机制 | 位置 | 作用 |
|---|---|---|
| 只绑定 `127.0.0.1` | `web_server.create_server` | 不对外网暴露 |
| 会话 token | `secrets.token_urlsafe(24)`，注入 `index.html` 的 `window.__GM_TOKEN__`，请求头 `X-GM-Token` | 阻止同机其他网页 CSRF |
| `bm_smem` 共享内存校验 | `gm_backend._singleplayer_endpoint` | 从共享内存读 `127.0.0.1:<port>`，正则 `^127\.0\.0\.1:(\d+)@?`，否则拒绝 |
| `GetExtendedTcpTable` 复核 | `gm_backend._verify_loopback` | 必须看到「客户端进程 ↔ 本机端口」与「服务端进程 LISTEN 本机端口」两条连接，否则 `GMError` |
| 角色一致性 | `execute()` 里的 `expected_actor_identity` | 提交前后校验 (player, hero, handler)，防止操作错人 |
| 单实例互斥 | `_mutex` | 防止两个助手同时改同一进程 |

换句话说：**它只能改本机、正在玩的单机角色**，连到私服/联机服会被上面两道校验挡住。

## 6. 功能面

`BackMirGM.capabilities` 共 42 项基础能力，全部经 `/api/execute` 下发：

- **GM 开关 / 存档**：`enable_gm`、`disable_gm`、`backup`
- **角色**：`set_level`、`add_exp`、`add_gold`、`heal`、`set_appearance`、`set_colors`、`set_light`
- **物品**：`give_item`、`set_material_grade`、`expand_warehouse`、`read_equipment`、`write_equipment_affixes`
- **怪物**：`spawn_monster`、`set_world_weight`、`set_scene_weight`、`reset_world_weights`、`reset_scene_weights`
- **技能/任务**：`learn_skill`、`unlock_all_skills`、`set_life_skill`、`set_quest`
- **倍率**：`set_exp_rate`、`set_drop_rate`、`set_speed`、`set_attack_speed`、`set_normal_aggro`、`configure_class_boosts`、`reset_class_boosts`
- **传送/场景**：`teleport`、`set_auto_reset`
- **自动化**：`configure_automation`、`configure_automation_combat`、`automation_preview`、`start_automation`、`stop_automation`、`automation_*（存取/补给/复活/回城）`
- **服务/修理**：`repair_equipment`、`open_service`

后端另有一批不在这 42 项里的内部动作（`read_monster_tools`、`read_fireworks_state`、`read_native_features`…），
以及 `/api/mods/action` 走的 `GameplayMods`（玩法修改）。

## 7. 模块地图（65 个自有模块，24,062 行）

| 分组 | 模块 |
|---|---|
| 入口 / 服务 | `web_server` |
| 后端核心 | `gm_backend`（2908 行）、`gm_extensions`、`gm_presets`、`gm_backup`、`gm_restore`、`gm_diagnostics`、`gm_transport`、`gm_native_state` |
| 内存 / 原生补丁 | `win32_memory`、`native_features`、`native_feature_broker`、`native_monster_features`、`native_pet_features`、`rate_extensions` |
| 世界 / 角色 / 动作 | `game_world`、`game_services`、`game_actions`、`game_navigation`、`client_services`、`events` |
| 装备 | `equipment_affixes`、`equipment_native`、`equipment_workbench`、`affix_extensions`、`storage_extensions` |
| 自动化 | `automation`、`automation_features`、`patrol`、`loot_rules`、`monster_waves`、`monster_rules` |
| 倍率 / 增益 | `action_speed_boost`、`attack_speed_boost`、`class_boosts`、`caster_boost`、`warrior_boost`、`ring_boost`、`client_action_speed`、`client_attack_speed`、`client_ring_boost`、`movement_speed_boost`、`gm_aggro_boost`、`gm_damage_boost`、`player_damage_boost`、`potion_cost_boost`、`durability_boost`、`zero_skill_cooldown`、`combat_skills`、`summon_boost`、`expanded_summons`、`boost_common` |
| Tk 界面（遗留 GUI） | `gm_gui`（2225 行）、`automation_gui`、`equipment_gui`、`final_tools_gui`、`monster_tools_gui`、`native_services_gui`、`appearance_gui`、`item_list_picker` |
| 静态数据 | `content_catalog`、`content_data`、`appearance_data`、`gameplay_mods`、`fireworks` |
| Web 前端 | `web_ui/app.js`、`pages_core.js`、`pages_extra.js`、`index.html`、`styles.css`（**本来就是源码，非反编译**） |

## 8. 风险提示

1. **会崩档**：`patch_code` 挂起线程后改写指令、`register_wrapper` 在游戏进程里执行自造机器码，任何时序竞态都可能直接让客户端崩溃。工具自带备份/恢复即为此。
2. **数据不可逆**：`give_item`、`write_equipment_affixes`、`expand_warehouse` 等直接改存档/内存状态，误操作后只能靠 `gm_backup` 的备份回滚。
3. **只在本机生效**：它有明确的单机校验，联机使用会被拒绝，也不应被改造成联机作弊工具（改掉校验会违反服务条款甚至法律）。
4. **来源不可信**：这是第三方打包的二进制，源码还原只用于阅读，**不要**用还原出来的代码去重建并运行一个连到别人环境的版本。

## 9. 源码还原方法与保真度

| 步骤 | 工具 | 结果 |
|---|---|---|
| 解包 | `pyinstxtractor-ng`（pip） | 1007 个文件，PYZ 255 个模块，确认 Python 3.13 / PyInstaller onefile |
| 反编译 | `pycdc` 0.8.2（ejfkdev 的 Rust 版，支持 3.13） | 256/256 个 `.pyc` 产出源码 |
| 校验 | `ast.parse`（CPython 3.12） | **256/256 语法通过** |
| 结构校验 | 对比 `pycdc dis` 里的具名 code object 数与源码 `def` 数 | 254/256 完全一致；2 个差异在 stdlib（`__future__`、`_colorize`） |

对比过的其他后端（都不如它）：`pycdecompile`(Decompyle++ C ABI) 256 个里只有 115 个语法通过；
`depyo` 与 `byteripper` 在 3.13 的新调用协议/PEP 709 内联推导式上大面积失败。

**人工修正 5 处**（其余为原样输出）：

| 文件 | 问题 | 修正 |
|---|---|---|
| `monster_rules.py` | 末尾条件表达式被拆成两个 return，`operation/affixes_only` 取错值 | 按字节码还原为单个 `return {... (1,2) if kind==1 else (3,4)}` |
| `equipment_gui.py` | `else None(1,'units')` | `canvas.yview_scroll(1,'units')` |
| `final_tools_gui.py` | `else None(None,None,scope='world')` | `self._submit('read_point_weights','读取极品点数权重',scope='world')` |
| `gm_gui.py` | `None('0：沿用原版间隔')` | `self.class_attack_draft.set(...)` |
| `native_services_gui.py` | `None('读取完成。')` | `self.result.set('读取完成。')` |
| `gm_backend.py` | `refresh()` 末尾多出 `None(None, None)`（编译器生成的异常表收尾被误还原） | 删除并留 `# FIXME(rec)` 注释 |

**已知残留**：12 个模块末尾保留 `# WARNING: Decompyle incomplete` 标记（`gm_backend`、`gm_gui`、`native_features` 等）。
逐个核对过：这些标记都落在文件最后一行，且**具名函数数量与字节码完全一致**，即没有丢函数，最多少了最后一条语句
（唯一确认有语义偏差的 `monster_rules` 已修复）。另外 `gm_gui.py` 等 Tk 界面模块在 v22 里是**未使用的遗留代码**
（现代版走 Web UI），不影响功能理解。

## 10. 复现步骤

```powershell
pip install pyinstxtractor-ng
python -c "import pyinstxtractor_ng,sys; sys.argv=['x','BackMir GM助手_v22.exe']; exec(open(pyinstxtractor_ng.__file__,encoding='utf-8').read())"

# pycdc 0.8.2（Linux 版，Windows 版常被杀软拦）
curl -L -o pycdc https://github.com/ejfkdev/pycdc/releases/download/v0.8.2/pycdc-x86_64-linux
chmod +x pycdc
./pycdc -q -j 8 "BackMir GM助手_v22.exe_extracted/PYZ.pyz_extracted" -o out/
./pycdc "BackMir GM助手_v22.exe_extracted/web_server.pyc" -o out/web_server.py
```
