# 客户端位图汉化工作手册（libtool）

本文件给并行工作的 agent 用。目标：把 Crystal 客户端 Data\*.Lib 里"烧录在图片里的英文/韩文"换成中文。

## 环境
- 工作目录：C:\Projects\Crystal
- 客户端 Lib：C:\Projects\Crystal\Build\Client\Release\Data\*.Lib
- 原始备份（改动前）：C:\Projects\Crystal\Build\Backups\20261128-145435-uilibs\
- 工具：C:\Projects\Crystal\deploy\libtool\bin\Release\net8.0-windows\LibTool.exe
- 已导出的每张图 PNG（原始状态）：C:\Projects\Crystal\deploy\ocr\<lib小写>\_<index>.png
  title / prguse / prguse2 / prguse3 / help
- OCR 结果（en-US，含每行文字和 bbox）：
  - 原始：deploy\ocr\<lib>-ocr.json
  - 已过滤英文候选（带图片尺寸 iw/ih）：deploy\ocr\candidates.json
- 字体：Microsoft YaHei（工具内置），文字风格与已有汉化窗口保持一致（金色渐变+深色描边）。

## LibTool 用法
    LibTool info    --lib <lib>
    LibTool export  --lib <lib> --indices "0-100" --out <dir>          # 导出原图 PNG
    LibTool grid    --lib <lib> --index N --scale 2 --step 20 --out grid.png [--cx --cy --cw --ch]
    LibTool dump    --lib <lib> --indices "1,2,3" --scale 2 --out dump.png   # 拼图总览
    LibTool cropsheet --lib <lib> --list crops.json --out sheet.png --cols 2 --scale 4
        crops.json: [{"index":313,"x":0,"y":0,"w":80,"h":25,"label":"313"}, ...]  # w/h 省略=整图
    LibTool localize --lib <lib> --config entries.json
    LibTool replace  --lib <lib> --index N --image page.png            # 整图替换（可选）

## localize 条目格式（JSON 数组）
{
  "index": 313,             // 图片序号
  "text": "购买",            // 中文；用 | 表示换行
  "style": "label",         // label=金色渐变(默认) | tag=白色 | tab(工具内部用，勿用)
  "x": 26, "y": 5, "w": 29, "h": 14,   // 需要抹掉的原文字区域（OCR bbox 四周各留 2~3px）
  "fill": "auto",           // auto=智能修补(推荐)；texture 需配 fx/fy 指定干净源；flat=纯色
  "size": 13,               // 字号(px)，建议 min(16, 原字高+5)
  "dx": 22, "dy": 3, "dw": 37, "dh": 18  // 画字区域，通常比抹除区域再大一圈，让字能大一点
}

## 工作步骤（每个 lib）
1. 先看候选清单（candidates.json 或自己检查 export 出来的 PNG），确定哪些图有可替换文字。
2. 逐图确定 bbox：可用 OCR 给的 bbox 做起点，再用 cropsheet/grid 放大核对。
3. 出中文：优先短词（确定/取消/关闭/购买/出售/仓库/公告/好友/组队/邮件/行会/设置/属性/等级 等），保持和游戏内其它 UI 用词一致。
4. 生成 entries.json → localize → cropsheet 复核（放大 4 倍看：字是否清晰、有无残留英文、修补色块是否明显）。
5. 不满意就改 bbox/字号/fill 再跑；确认后继续下一张。全部完成后写一份总结（改了哪些 index、证据图路径）。
6. 收尾：最后用 cropsheet 抽样 20 张复核，确保 lib 能正常 info 打开（LibTool info）。

## 注意
- 只改分配给自己的 Lib，别碰别的 Lib、别动 Client/Server 源码、别重启服务端/客户端。
- 不要改动图片里"截图/插画"部分（游戏截图里的英文属于画面内容，不改）。
- 抹除区域尽量贴合原文字，避免盖住边框花纹；宁可留 1px 也不能吃掉边框。
- 每次 localize 都会重写整个 Lib：先把该 lib 的所有条目攒齐再一次性跑，或分小批跑但都要复核。
- 已汉化过的窗口样式参考：deploy\screenshot-window-titles-cn.png、deploy\screenshot-chat-window-cn.png。
