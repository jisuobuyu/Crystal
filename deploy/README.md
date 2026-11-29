# Local deployment helpers

These scripts reproduce the runtime layout used by the official release:
`Build/Server/Release` (server + database) and `Build/Client/Release`
(client + downloaded game data). Both folders are relative to the working
directory of the executables, see `Server/Settings.cs` and
`Client/Settings.cs`.

## Prerequisites

- .NET 8 SDK (`winget install --id Microsoft.DotNet.SDK.8 -e`). The Windows SDK
  installer also installs the .NET 8 Desktop Runtime required by both apps.
- WebView2 Runtime (preinstalled on Windows 11, but required by the launcher).

## Build

```powershell
./build.ps1
```

That builds `Legend of Mir.sln` and runs the test project, and exits non-zero if either fails.
Add `-SkipTests` while iterating, or `-Configuration Debug`.

Building just the two runtime targets is still fine when you only need those:

```powershell
dotnet build Server.MirForms/Server.csproj -c Release
dotnet build Client/Client.csproj -c Release
```

`Legend of Mir.sln` used to hold a legacy ASP.NET "Web Site" project (`PatcherWebSite`, the
launcher's landing page). That project type cannot be built by the CLI's MSBuild, so one entry
made the whole solution unbuildable with `dotnet build`. It has been removed from the solution; the
folder is still in the repository because the page is deployed from it by hand.

## Server database

Runtime data is not part of this repository. Take one database from
<https://github.com/Suprcode/Crystal.Database> (the `Jev` one is the maintained
classic database) and copy its `Configs`, `Envir`, `Maps` and
`Server.MirDB` over `Build/Server/Release`:

```powershell
git clone --depth 1 --filter=blob:none --sparse https://github.com/Suprcode/Crystal.Database.git CrystalDB
git -C CrystalDB sparse-checkout set Jev
robocopy CrystalDB/Jev/Configs Build/Server/Release/Configs /E
robocopy CrystalDB/Jev/Envir   Build/Server/Release/Envir   /E
robocopy CrystalDB/Jev/Maps    Build/Server/Release/Maps    /E
Copy-Item CrystalDB/Jev/Server.MirDB Build/Server/Release/ -Force
```

Keep the database's `Configs` folder: it contains the experience tables and
class stat formulas. The `Jev` database is version 111, which the current
source (version 117, min 60) loads and upgrades on first save.

## Client game data

The client needs roughly 8.5 GB of art, map and sound data (`Data`, `Map`,
`Sound`, `DirectX`) that is not part of this repository. It is served by the
official patch mirror the launcher uses.

Download it with the parallel downloader (same URLs and file semantics as the
launcher, plus retries and progress). The mirror sits behind Cloudflare and
rejects direct connections (HTTP 403), so the downloader has to go through the
system proxy; Node 24 only honours `HTTP_PROXY` / `HTTPS_PROXY` when
`NODE_USE_ENV_PROXY=1` is set:

```powershell
$ie = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings'
if ($ie.ProxyEnable -eq 1 -and $ie.ProxyServer) {
    $env:HTTP_PROXY = "http://$($ie.ProxyServer)"
    $env:HTTPS_PROXY = $env:HTTP_PROXY
    $env:NODE_USE_ENV_PROXY = '1'
}
node deploy/download-client-data.mjs Build/Client/Release 10
powershell -NoProfile -File deploy/fix-client-timestamps.ps1
```

The second command restores the exact 100ns timestamps from the patch list, so
the launcher considers the data up to date instead of downloading it again.

## Run

1. Start `Build/Server/Release/Server.exe`.
2. Start `Build/Client/Release/Client.exe`, let the launcher finish its check
   and press Launch. It connects to `127.0.0.1:7000` by default.
3. Create an account in the client, create a character, enter the game.

### One-click launch

`deploy/launch-local.ps1` starts the server only if port 7000 is not already
listening (waiting up to three minutes for it), then starts the client unless
one is already running. It is safe to run repeatedly:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File deploy/launch-local.ps1
```

For a desktop shortcut, target `powershell.exe` with the arguments
`-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "<repo>\deploy\launch-local.ps1"`,
set the working directory to `deploy`, and use `Build/Client/Release/MIR2.ICO`
as the icon. The script writes its log to `%TEMP%\crystal-launch.log`.

`Configs/Setup.ini` in the server folder controls the important switches:
`[General] CheckVersion` (false for locally built clients) and
`[Permission] AllowStartGame` (must be true for non-admin accounts).
## Database name localization (dbtool)

`deploy/dbtool` contains a small console tool that reads and rewrites the server
database (`Server.MirDB`) directly through the server's own serializers:

- `export`: dumps every item/monster/NPC/map/magic/quest name plus a structural
  fingerprint (type, image, price, level, coordinates, ...).
- `apply`: applies a name mapping JSON, but only when the index and the
  structural fingerprint still match, so misaligned databases cannot be
  corrupted. Supports `--dry-run` and `--limit`. It writes an automatic backup
  into `Back Up/Database` through the normal `SaveDB()` path.

`sync-references.mjs` replaces the old names with the translated ones inside the
`Envir` script corpus (NPC scripts, drop files, recipes, quest text) using
case-insensitive whole-token matching, longest name first. Recipe files in
`Envir/Recipe` are named after their result item, so they must be renamed too.

```powershell
dotnet build deploy/dbtool/DbNameTool.csproj -c Release
dotnet deploy/dbtool/bin/Release/net8.0/DbNameTool.dll export --db Build/Server/Release --out names.json
dotnet deploy/dbtool/bin/Release/net8.0/DbNameTool.dll apply  --db <stagingDir> --mapping mapping.json --dry-run
node deploy/dbtool/sync-references.mjs --envir Build/Server/Release/Envir --mapping mapping.json --names "SunPotion,Guard"
```

The Chinese name mapping used here came from the community project
`TiomTang/Crystal.Database-ZhCN` (folder `Jev汉化版`), cross-checked against the
current database by index + structural fingerprint. The applied run renamed
1,615 items, 542 monsters and 368 NPCs (2,525 entries; 21 more were already done
by the small test batch), rewrote 62,395 references in 1,368 Envir files, 74 in
8 Configs files, and renamed 76 recipe files. Four names that are shared by an
item and a monster with different translations (SpiderWarrior, ManectricClub,
ManectricHammer, GuardianRock) were left in English on purpose.
## Localization status (this deployment)

- Database names: every item (1,628), monster (554/555, the `00` body placeholder
  stays as-is), NPC (375), map title (463), skill (111) and quest (154) name is
  now Chinese.
- References: `Envir` scripts/drops/recipes and `Configs` were rewritten so
  name lookups keep working; include/call file paths were restored to their
  original English filenames afterwards.
- UI: `Client/Mir2Config.ini` and `Server/.../Configs/Setup.ini` use
  `Language=Chinese` (client font `Microsoft YaHei`); `Notice.txt`,
  `LoginNotice.txt` and `LineMessage.txt` are translated.
- Still English by nature: text baked into client artwork (`Data/*.Lib` images
  such as the CLOSE/START buttons) and the prose inside NPC/quest scripts.
## Script prose translation (NPC / quest / system dialogs)

`deploy/dbtool/translate-scripts.mjs` extracts translatable prose from
`Envir/NPCs`, `Envir/Quests`, `Envir/SystemScripts` and `Envir/Events` and
translates it to Chinese through Google's free translation endpoint. Script
syntax is preserved: `<text/@page>` links, `{..}` tags, `[@sections]`,
variables, placeholders and indentation are protected; broken/incomplete markup
lines are skipped. Translations are cached in
`deploy/dbtool/translation-cache-zh.json` so the run is resumable.

```powershell
node deploy/dbtool/translate-scripts.mjs --envir Build/Server/Release/Envir --dry-run
node deploy/dbtool/translate-scripts.mjs --envir Build/Server/Release/Envir
```

Applied run: 729 files, 15,221 dialog lines, 2,698 unique strings. Machine
translation quality: readable but not literary; can be polished per line in the
cache file and re-run.
## Client art text (bitmap localization)

Window/button titles in the client are baked into the data libraries, not loaded
from JSON. `deploy/libtool` is a small tool built on the repository's own
`LibraryEditor` classes:

- `sheets` dumps indexed contact sheets for visual inspection;
- `localize --lib <Lib> --config <json>` inpaints the old text area (keeping the
  button frame) and renders Chinese text in a matching gold style, then writes
  the library back;
- `export` / `replace` handle single images.

Done so far in `Data/Title.Lib`: login/select labels and buttons, message box
buttons (OK/Cancel/Yes/No/Close), inventory tabs (Items I/II, Quest) and
character tabs (Char, Stats I/II, Spells). Remaining: the window titles and
column headers baked into dialog backgrounds in `Title.Lib`, `Prguse.Lib`,
`Prguse2.Lib`, `Prguse3.Lib` and `UI_32bit.Lib` (about 20 windows), plus the
in-game menu labels in `Title.Lib` indices 0-28. Backups of the original
`Title.Lib` live under `Build/Backups/<timestamp>-clientdata`.
### Window-embedded text (in progress)

Some labels live inside window background art (column headers, tab captions,
dialog titles). `deploy/libtool` gained a rectangle mode:
`localize` entries with `x,y,w,h` inpaint that rectangle (smart background
sampling) and render the Chinese text inside it. `grid` overlays a coordinate
grid on any library image to measure the rectangles.

Done so far: the chat-filter window (`Title.Lib` 466) labels — 全部选项、综合、
私聊、喊话、系统、情侣、师徒、组队、行会. Still open: window titles (e.g. 468/786),
column headers (728 / 119 / ItemRental), the `FILTER`/`CHAT BOX` tab captions,
and the in-game menu labels at `Title.Lib` 0-28.


## 全量汉化完成（2026-11-28，图/文/数据三线并行）

> 上面 128~189 行的"进行中"记录已过时，最终状态以本节为准。

### 位图（Data/*.Lib，烧录在图片里的文字）

| Lib | 处理量 | 内容 |
|---|---|---|
| Title.Lib | 617 张 | 窗口标题/按钮/表头/石化标题条/菜单标签（含韩文按钮），408+295 条 localize 条目 |
| Prguse.Lib | 67 张 | 登录/建号/改密表单、选项面板、Loading、韩文 TIP 提示条、行会统计、分级角标等 |
| Prguse2.Lib | 23 张 | 重发代码/确定/注意/默认/删除/保存/取消、on/off→开/关、OUT→退出 等 |
| Prguse3.Lib | 6 张 | 物品租赁（物品/租借者/归还日期）、已租出/已借入、设置期限 |
| Help.Lib | 42 页 | 帮助窗口全部教程页重排：暗色面板底纹 tile 回填 + 雅黑重绘中文，保留截图 |

工具（deploy/libtool，基于仓库自带 LibraryEditor）：
- `localize`：矩形修补 + 中文重绘；fill 支持 auto（调和修补）/texture（纹理复制）/flat/copyup；
- `cropsheet` / `boxes` / `textbox` / `lines` / `grid`：批量放大复核、自动检测文字框、逐行检测、坐标网格；
- 所有补丁均在 4x 放大下逐张复核过（无残留英文、无明显色块）。

未处理（已确认客户端未引用，纯遗留韩文）：Title 60-89 韩文攻略页、505/690/691/720/725/871-874 韩文窗口、
Prguse 930-939/1010-1023/1610-1615 韩文公告/教程整屏图。Prguse 11 的 "Exp" 因图标区只有 20x16 回退保留。

### 服务端脚本文本（Envir / Configs）

`deploy/work-text/`：408 个 Envir txt、2522 行显示文本、175 条消息正文、GuildSettings.ini 16 条 Buff 名全部汉化；
地名统一到当前 DB 译名（比奇/盟重/沃玛森林/道馆/沙巴克城墙…），回归后玩家可见英文仅剩 14 行（GM 指令/URL/GM 帮助清单，有意保留）。
快照可回滚：`Build/Backups/20261128-1500-textaudit`。

### 数据库文本（Server.MirDB）

`deploy/textdb`（TextDbTool，LoadDB→SaveDB，自动备份 + 结构指纹）翻译写回 384 条：
物品 ToolTip 233（全量，100%）、任务 Goto/Kill/Item/Flag 消息 150、攻城名 1。
非文本字段字节指纹 before==after（PASS），DB 版本仍 117。
原始备份：`deploy/textdb/backups/Server.MirDB.20261128-152944.bak`。

### 本地化 JSON 补漏

`Localization/Chinese.json`（客户端/服务端）3 条残留英文已补：雷电术/火球术技能说明、
HeroDesummonCountdown、StoragePasswordCleared。

### 验收

- 服务端 PID 30056（加载新 DB，日志无错误，监听 127.0.0.1:7000）。
- 客户端 PID 41892 已在游戏内（比奇城）：主界面/NPC 名/小地图名/聊天、背包（物品 I/II/任务）、
  角色（角色/属性/属性 II/技能）、帮助窗口 1/45 页、选项（F12）全部为中文，无 Error.txt。
- 截图：`deploy/final-game.png`、`deploy/win-inv.png`、`deploy/win-equip.png`、`deploy/win-help.png`、`deploy/win2-options.png`。

### 备份汇总

- 位图 Lib 原始：`Build/Backups/20261128-145435-uilibs`（5 个 Lib）
- Envir/Configs：`Build/Backups/20261128-1500-textaudit`
- DB：`Build/Backups/20261128-032145`（原始）与 `deploy/textdb/backups/`


## NPC 对话文字重影修复（客户端源码，2026-11-28）

**现象**：NPC 对话框里黄色/彩色可点击文字出现"重影"，旧字没有完全盖住。

**根因**（Crystal 原有设计）：`Client/MirScenes/Dialogs/NPCDialogs.cs` 的 `NewText` 会先把整行文字（含链接文本）作为白色文本画一遍，再为每段链接在"计算出来的位置"叠加一个彩色 Label。
英文时代两次测量的宽度基本一致，彩色字正好盖住白字；换成中文雅黑后测量/换行路径不同，两份文字错开几像素，就变成重影；行内链接还会把后面的文字顶偏（"错位"）。

**修复**（框架级，一次修好所有 NPC，无需逐条改脚本）：
- 把每行解析成**分段**：白色普通文本、黄色可点击选项、青色物品/怪物/NPC 链接、`{文字/颜色}` 彩色文本；
- 每段渲染成独立的 MirLabel，按测量宽度顺序排布（x 累加），**只画一次**，不再叠加；
- 保留交互：悬停变色（选项→红、链接→橙）、点击回调（`@动作`、URL）、物品/怪物/NPC 悬浮提示；
- 补齐了 BigButton（`<<...>>`）标记的剥离，避免原始标记出现在正文。

**补丁文件**：`deploy/client-patches/npc-dialog-segments.diff`
**重建**：`dotnet build Client/Client.csproj -c Release`（输出直接进 `Build/Client/Release`）
**注意**：升级上游客户端时要重新应用该补丁，否则重影会回来。