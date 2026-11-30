# 把 GM 助手接到 Crystal

助手保持独立程序，两种接入方式，**按可用性自动选择**：

| 模式 | 通道 | 能力 | 是否需要改 Crystal |
|---|---|---|---|
| **直连（推荐）** | 助手 ⇄ Crystal 管理接口（TCP + HMAC） | 54 项 | 需要（已实现，见下） |
| 代理 | 助手 ⇄ 客户端/服务端之间，注入 `@` 指令 | 47 项 | 不需要 |

直连优先：连不上或没配 key 时自动退回代理模式。

## 一、服务端直连模式（本次新增）

### 改了 Crystal 的哪些地方

| 文件 | 内容 |
|---|---|
| `Server/MirEnvir/GmCommands.cs`（新增） | 动作分发：直接操作 `PlayerObject`，不走聊天命令 |
| `Server/Utils/GmSocketService.cs`（新增） | 监听、HMAC 握手、请求队列、`Drain()` |
| `Server/Settings.cs` | 4 个配置项（见下） |
| `Server/MirEnvir/Envir.cs` | 启动/停止服务；`WorkLoop` 里 `GmSocketService.Drain()` |

**线程模型**：socket 线程只做解析、鉴权、入队；所有世界状态修改都在 `Envir.WorkLoop`（游戏线程）通过 `Drain()` 执行。
这条是硬约束——玩家对象挂在 `NodeThreaded` 链表上，跨线程改会崩。

服务端编译状态：`Server.Library` 与 `Server.MirForms` 均 0 错误。

### 配置（`Configs/Setup.ini` 的 `[Network]` 段）

```ini
StartGMService=true
GMServiceBind=127.0.0.1
GMServicePort=6850
GMServiceKey=至少16字节的随机串
```

`GMServiceKey` 为空或短于 16 字节时服务不启动，日志会提示。

### 协议

```
[u32 LE 长度][UTF-8 JSON]
C→S {"t":"hello","v":1,"nonce":"<hex>"}
S→C {"t":"challenge","nonce":"<hex>","proof":HMAC(key,"S|cnonce|snonce")}
C→S {"t":"auth","proof":HMAC(key,"C|cnonce|snonce")}
S→C {"t":"ready","ops":["snapshot","catalog","execute","diagnose"]}

C→S {"id":1,"op":"execute","args":{"action":"set_level","params":{"level":60}}}
S→C {"t":"reply","id":1,"ok":true,"data":{"message":"已将 X 设为 60 级"}}
S→C {"t":"reply","id":1,"ok":false,"error":{"message":"level 超出范围"}}
```

双方都用 `CryptographicOperations.FixedTimeEquals` / `hmac.compare_digest` 比对。

### 服务端实现的 30+ 个动作

| action | 行为 |
|---|---|
| `set_level` | 直接设等级 + `RefreshStats` + 同步 `LevelChanged`/`HealthChanged` |
| `add_exp` | `GainExp`（代理模式做不到的事） |
| `add_gold` | `GainGold` |
| `give_item` | `new UserItem(info)` + `GainItem`，支持数量 |
| `spawn_monster` | `MonsterObject.GetMonster` + `GMMade` + `Spawn` |
| `teleport` / `map_move` | `Teleport(map, point)`，坐标可省略 |
| `heal` / `revive` | 回满 HP/MP、复活 |
| `read_equipment` / `read_inventory` / `read_storage` | 遍历装备/背包/仓库；同时给出面板三种页面各自期望的结构（`equipment` / `equipment_inventory` / `storage_inventory`） |
| `learn_skill` / `unlock_all_skills` / `reset_skills` | 学技能（按 ID 或英文名）、按职业解锁全技能、清空技能（客户端列表需重登同步） |
| `clear_monsters` | 清理周围 N 格或整张地图的怪物（`radius=0`） |
| `recall_pets` | 把宠物传送到角色身边 |
| `give_bundle` | 一次生成多种物品（最多 40 条） |
| `repair_equipment` / `identify_equipment` | 修复耐久、标记已鉴定 |
| `remote_pickup` | 拾取周围 N 格内无归属掉落 |
| `set_pet_mode` / `return_previous_location` | 宠物模式、回到上一次传送点 |
| `set_attack_speed` / `configure_class_boosts` | 攻速（服务端放行 + 写客户端设置）、移速等级 |
| `read_content` | 内容表统计（Crystal 无套装/炼制/任务图鉴，返回空列表 + 计数） |
| `drop_item` | 把一件物品丢到脚下（测试拾取规则用） |
| `loot_scan` | 半径内地面物品的真实数据 + 背包数量（供面板规则判定） |
| `pickup_item` | 按坐标拾取指定地面物品（含金币） |
| `expand_warehouse` / `expand_backpack` | `Account.ExpandStorage()` / `Info.ResizeInventory()` |
| `broadcast` | `Envir.Main.Broadcast(S.Chat)` |
| `kick_player` | `Connection.SendDisconnect(0)` |
| `query_server` | 在线人数、当前执行线程 |

外加 `snapshot`（角色状态）和 `catalog`（物品/怪物/地图全表）——**图鉴页第一次真正有数据**。

### 帮助面板升级

| 原来 | 现在 |
|---|---|
| `read_equipment` 不可用 | 返回装备列表 |
| `read_equipment_inventory` 不可用 | 返回背包列表 |
| `read_all_storage` 不可用 | 返回仓库列表 |
| `heal` 只能提示 `@SUPERMAN` | 真正回满血蓝 |
| `add_exp` 只能提示用 `@LEVEL` | 真正加经验 |
| 图鉴/目录为空 | 服务端直发物品 900+、怪物、地图 |

## 二、代理模式（不改 Crystal 时）

透明代理坐在客户端与服务端之间，把 GM 指令当成你自己的聊天消息注入：

```
Crystal 客户端 ──► 助手代理(127.0.0.1:7500) ──► Crystal 服务端(127.0.0.1:7000)
```

依据：帧格式 `<u16 长度><i16 包ID>`（`Shared/Packet.cs:17`）、`C.Chat` 只在 `Stage==Game` 生效
（`MirConnection.cs:1192`）、`@LOGIN` 后下一条聊天就是口令（`PlayerObject.cs:1867`）、协议无加密。

## 三、动作总览

| 集合 | 数量 |
|---|---|
| 代理可用的 `@` 指令动作 | 47 |
| 服务端直连动作 | 36 |
| 助手本地动作（收藏/方案/备份/诊断/挂机开关） | 9 |
| 直连模式下合计可用 | **73** |
| 仍不可用（无任何服务端接口） | 43 |

`/api/bootstrap` 的 `capabilities` 会给出 `modes.socket` / `modes.proxy`、`server_actions`、
`supported`、`unsupported`，前端 `execAction` 先查表，不可用的直接提示，不发请求。

仍不可用的是纯 BackMir 系统：词条编辑、装备库存、在线商城、服务端挂机、职业加成、试炼点、称号等。
这些按钮在界面上会**置灰**并带上不可用原因（悬浮提示），点了也不会发请求。

### 收藏与方案（写在助手本地）

`save_bookmark` / `list_user_plans` / `save_user_plan` / `apply_user_plan` / `remove_user_entry`
由助手自己实现，数据落在 `GMHelper/state/user_plans.json`：

- 收藏：记下当前地图 + 坐标 + 备注，列表里一键传送；
- 方案：保存攻速、移速、经验/爆率倍率、挂机开关，重连后「一键应用」逐条重放。

### 自动拾取（服务端按规则拾取）

拾取规则由**面板 + 服务端**执行，不再交给客户端：每 0.8 秒调一次 `loot_scan` 拿到半径内地面物品的
真实数据（类型、星级、鉴定状态、附加属性、觉醒、归属、可拾取性、背包数量），按规则筛选后用
`pickup_item` 逐件拾取。因此**角色不会走过去**，也才能按词缀/鉴定/觉醒/库存上限筛选——
这些信息只在服务端存在（`S.ObjectItem` 只带名称和星级）。

规则优先级：黑名单 > 金币开关 > 白名单命中（直接放行）> 分类开关 > 星级门槛 >
鉴定状态 / 词缀条数 / 指定词缀 / 觉醒类型 / 单物品库存上限。

BackMir 概念到 Crystal 的映射：

| 原版 | Crystal |
|---|---|
| 词缀 | `UserItem.AddedStats`（附加 DC/MC/AC…，共 59 种 Stat） |
| 鉴定 | `UserItem.Identified` |
| 潜能 | `UserItem.Awake.Type`（DC/MC/SC/AC/MAC/HPMP） |
| 星级 | `ItemInfo.Grade`（0–5：无/普通/稀有/传说/神话/英雄） |

自动打怪仍在客户端侧：助手把开关写进 `Build/Client/Release/gm-settings.ini`，
`GameScene.GmPollLocalSettings` 每秒读一次。两条安全规则：

1. **面板启动时先把自动拾取/自动打怪写成 0** —— 上次退出前开着，也不会开机就打。
2. **客户端只认「本次进入游戏之后被写过的」设置文件** —— 上一次留下的旧文件即使写着 1 也不会生效，
   必须由面板重新点一次「开始挂机」。

自动打怪跳过守卫（AI 6 / 57 / 58 / 113，含弓箭守卫）和别人的宠物/召唤物（`MasterObjectId != 0`），
避免招惹城中守卫被反杀。

## 四、启动方式

**直连模式**（推荐）：

```powershell
python crystal_server.py --gm-host 127.0.0.1 --gm-port 6850 --gm-key 你的GMServiceKey
```

**代理模式**：

```powershell
python crystal_server.py --upstream 127.0.0.1:7000 --password 你的GM口令
# 客户端 [Network] Port 改成 7500
```

**两者同时开**（直连优先，代理兜底 `@` 指令）：

```powershell
python crystal_server.py --gm-key 你的GMServiceKey --password 你的GM口令
```

## 五、文件

| 文件 | 作用 |
|---|---|
| `GMHelper/src/crystal_client.py` | 管理接口客户端：帧、HMAC 握手、`call/snapshot/execute` |
| `GMHelper/src/crystal_backend.py` | 统一后端：直连优先 → `@` 指令 → 本地能力 |
| `GMHelper/src/crystal_proxy.py` | 代理：转发、帧原子注入、状态机、自动 `@LOGIN` |
| `GMHelper/src/crystal_wire.py` | Crystal 协议编解码与服务端包解析 |
| `GMHelper/src/crystal_server.py` | 面板入口（HTTP + `web_ui` + 窗口） |
| `Crystal/Server/MirEnvir/GmCommands.cs` | 服务端动作实现 |
| `Crystal/Server/Utils/GmSocketService.cs` | 服务端管理接口 |

## 六、测试

```
test_crystal_commands  6   OK   映射表、参数校验、78 个 UI 动作全覆盖
test_crystal_proxy     6   OK   字节透传、分片重组、状态跟踪、自动 GM 登录
test_crystal_socket   12   OK   握手/错误密钥/往返调用/能力解锁/回退
test_crystal_e2e      18   OK   面板 → 代理 → 假服务端 全链路
test_crystal_loot      9   OK   拾取规则：分类/星级/鉴定/词缀/觉醒/库存上限/黑白名单
合计 33 个用例，`python -m unittest discover -p "test_*.py"` 全绿。
```

## 七、限制

1. **直连模式必须开服务端配置**：`StartGMService`、`GMServiceKey`（≥16 字节），且只绑环回地址。
2. **代理模式口令会进服务端控制台**：`Player.Chat` 在比对口令前就 `EnqueueChat`（`PlayerObject.cs:1865`）。
3. **一次一个操作目标**：直连快照在在线角色唯一时自动选中，多角色需带 `player` 参数。
