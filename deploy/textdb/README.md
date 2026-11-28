# textdb — Server.MirDB 用户可见文本汉化工具

Crystal 服务端数据库（`Build/Server/Release/Server.MirDB`，格式版本 117）里存在大量英文用户可见文本。
本工具负责导出、翻译、写回并验证这些字段，**只改文本字段，不动任何索引/数值/路径/逻辑字段**。

## 覆盖的字段

| kind | DB 字段 | 说明 | 本次条数 |
| --- | --- | --- | --- |
| item | `ItemInfo.ToolTip` | 物品悬浮说明（游戏内可见） | 233 |
| quest | `QuestInfo.GotoMessage / KillMessage / ItemMessage / FlagMessage` | 任务追踪提示 | 150 |
| conquest | `ConquestInfo.Name` | 攻城/沙巴克名称 | 1 |
| gameshop | `GameShopItem.Category` | 商城分类标签（本 DB 的 GameShop 段为 0 条，服务端 BindGameShop 既有行为，未改动） | 0 |

不翻译的字段：实体 Name（已由前期汉化）、GameShopItem.Class（客户端逻辑与 "All"/"Warrior" 等字面量比较）、
DragonInfo.MonsterName/BodyName（按名称查找资源的内部引用）、FileName/DropPath/MapIndex 等路径与索引字段。

## 用法

```powershell
$exe = 'deploy\textdb\bin\Release\net8.0\TextDbTool.exe'

# 1. 导出候选文本 + 结构指纹（JSON: texts + sections/rootHash）
& $exe export-text --db 'Build\Server\Release' --out 'deploy\textdb\db-text-export.json'

# 2. 结构自检：fresh LoadDB()->SaveDB() 是否可逐字节复现当前文件
& $exe roundtrip --db 'Build\Server\Release'

# 3. 生成翻译 mapping（Node + Google 翻译 + 缓存 + 术语替换）
node deploy\textdb\translate-db-text.mjs            # 生成 db-text-mapping.json
node deploy\textdb\translate-db-text.mjs --dry-run  # 只统计待翻译段落

# 4. 写回（先 dry-run，再正式写；正式写会先备份并保留历史 GTMap 尾段）
& $exe apply-text --db 'Build\Server\Release' --mapping 'deploy\textdb\db-text-mapping.json' --dry-run
& $exe apply-text --db 'Build\Server\Release' --mapping 'deploy\textdb\db-text-mapping.json' --backup 'deploy\textdb\backups\Server.MirDB.<timestamp>.bak'

# 5. 验证：结构指纹是否零变化 + 已译/剩余统计
& $exe verify --db 'Build\Server\Release' --export 'deploy\textdb\db-text-export.json'
```

## 翻译流水线

`translate-db-text.mjs`：

1. 用 `deploy/dbtool/zhcn-name-mapping.json`（英文→中文实体名）和 `deploy/work-text/mapnames.json`（地图名）
   做专有名词占位替换，避免 Google 把 CamelCase 名称拆错（如 `CraftsLady`、`BichonWall`）。
2. 按"段落"翻译：工具提示里被手工折行的句子先合并成段落，译完按原换行数在标点处切回，
   保持悬浮框版式；`-Duration` 这类项目符号行各自独立翻译。
3. 拼写修正（Duratiuon/Minuets/Useage/...）、术语后处理（GameShop→游戏商城、AMC→魔法防御、PK/HP/MP 保留）。
4. 缓存 `translation-cache-db-text.json`（段落级，可断点续跑）。
5. 特殊处理：
   - 时装/外观类物品的 ToolTip 直接复用已汉化的中文物品名（38 条）；
   - `db-text-overrides.json` 人工润色表（288 个唯一文本），本 DB 的 384 条记录最终全部走人工/预置译文（无机器直译残留）。
6. 输出 `db-text-mapping.json`（`{kind,index,field,from,to}`）+ `db-text-translation-report.json`（质量问题清单）。

## apply-text 的安全机制

- 写前自动备份到 `Back Up/Database`（`Envir.SaveDB()` 自带）并额外复制到 `--backup` 指定路径。
- 每条记录必须 `当前值 == from` 才写入，否则计入 `fromMismatch` 并跳过（不会覆盖别的 agent 的改动）。
- 结构指纹：写前/写后对每个 section 用 `Save(BinaryWriter)` 重建字节并 SHA256，
  仅掩码本次改写的 4 类字段（items.ToolTip / quests 4 消息 / gameshop.Category / conquests.Name），
  其余字段（含所有 Name、Stats、索引、Drops、地图、怪物、NPC、技能、攻城、刷新计时等）全部参与指纹；写后必须一致。
- `SaveDB()` 会重写整个文件；由于服务端从不读取文件尾部"只写不读"的 GTMap 旧段，
  fresh 进程写回时会用 count=0 覆盖它。本工具在写回后把原段原样拼回，保证该段字节不变。
- 写回后自动重新 `LoadDB()` 校验可加载；再用 `verify` 复核。

## 结果（2026-11-28，task-5）

- 翻译记录：**384** 条 = items 233 / quest 150 / conquest 1。
- 结构指纹：`before == after`（PASS，所有非文本字段零改动；roundtrip 前缀逐字节一致，GTMap 尾段 504B 原样保留）。
- 剩余英文：**0 条英文语句**；12 条含必须保留的记号（3x3/5x5、@GuardsHelp/@MysteriousStoneON/OFF、PK）。
- 备份：`deploy/textdb/backups/Server.MirDB.20261128-152944.bak`（原始 544371B）、
  `Build/Server/Release/Back Up/Database/Database 2026-11-28 07-29-44.bak`。
- 详细报告：`deploy/textdb/verification-report.json`。
- 注意：`Server.MirDB` 会被运行中的服务端每 5 分钟用内存数据覆盖，写回必须在服务端停止时进行；
  写回后需重启服务端才会加载新文本。
