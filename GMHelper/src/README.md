# BackMir GM 助手 v22 — 还原源码

从 `BackMir GM助手_v22.exe`（PyInstaller onefile / CPython 3.13）还原出来的可读源码。
**只用于阅读与审计**：这是第三方二进制，不要拿去重建并运行。

完整分析见上一层的 [ANALYSIS.md](../ANALYSIS.md)。

## 目录

| 路径 | 内容 |
|---|---|
| `web_server.py` | 程序入口：本地 HTTP API + 启动 Edge `--app` 窗口 |
| `*.py`（65 个） | 程序自身的模块，保持原始的扁平导入结构 |
| `web_ui/` | 前端：`index.html`、`app.js`、`pages_core.js`、`pages_extra.js`、`styles.css`（**原始 JS 源码，不是反编译产物**） |
| `assets/catalog.json` | 内嵌的物品/怪物/技能/地图数据表（900 物品 / 227 怪物 / 53 技能 / 68 地图） |
| `_stdlib/` | 被一起打包进去的标准库模块（191 个），仅在需要核对时查阅 |

## Crystal 版本（crystal_*.py）

本目录下 `crystal_*` 是一套**面向 Crystal 服务端的独立实现**：透明代理 + 协议注入，
不读内存、不改 Crystal 任何代码。入口 `crystal_server.py`，说明见 [../CRYSTAL.md](../CRYSTAL.md)。

原 BackMir 体系（`web_server.py`、`gm_backend.py`、`gm_transport.py` …）保持原样，两套互不影响。

## 建议阅读顺序

1. `web_server.py` — 看 HTTP 路由、token 校验、`GMWorker` 单线程模型
2. `gm_backend.py` — 核心：`connect()` / `refresh()` / `execute()` 与 42 项 capability
3. `gm_transport.py` — 最精巧的部分：用 `SendMessageTimeoutW` + 窗口 WndProc 跳板，借游戏自己的会话密钥发包
4. `win32_memory.py` — `ProcessMemory`：读写/分配/带线程挂起的原位补丁
5. `native_feature_broker.py`、`native_monster_features.py` — 运行时生成 x86 机器码
6. `automation.py`、`loot_rules.py`、`patrol.py` — 挂机逻辑
7. `equipment_affixes.py`、`equipment_native.py` — 装备词条体系

## 还原保真度

- 256/256 个 `.pyc` 全部反编译成功，全部通过 `ast.parse`
- 每个模块的具名函数数量与字节码一致（无丢函数）
- 人工修正 5 处调用目标 / 1 处条件表达式，详见 ANALYSIS.md 第 9 节
- 12 个模块末尾保留 `# WARNING: Decompyle incomplete` 标记：仅表示最后一条语句可能缺失，
  函数体本身完整；其中 `gm_gui` 等 Tk 界面模块在 v22 中是未使用的遗留代码

## 已知不可运行

- 少了 PyInstaller 引导层与 `_MEIPASS` 资源布局，直接 `python web_server.py` 跑不起来
- `platform`、`select` 等扩展模块没有 `.pyd`，且 `_stdlib/` 只是参考副本
- 即便补齐依赖，它也会因为校验游戏版本哈希（`296ffd48…`）与单机连接而拒绝工作

## 注意

`win32_memory.patch_code` / `native_*` 会在目标进程内执行自造机器码。阅读这些部分时请注意：
它们直接改运行中的游戏内存，误用会导致客户端崩溃或存档损坏。
