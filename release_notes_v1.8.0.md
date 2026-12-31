# Brick Bite v1.8.0 — OrcaSlicer 2.5.5 原生重编译与 Arachne 丢墙修复

本版跟随两个官方分支的最新稳定版：**Bambu Studio 继续保持 `02.09.02.65`（当时最新稳定版，无更新，不重编其组件）**；**OrcaSlicer 从 2.5.2 升至 2.5.5 正式版，重新编译带 Brick Bite 的 Windows x64 原生增强版**。这不是替换官方签名文件，也不是把旧 DLL 拷进新目录。

## 升级前差异与风险审阅

- OrcaSlicer 官方 `v2.5.5` 为正式 Release（2026-12-27 发布；非草稿、非预发布），2.5.2 → 2.5.5 包含崩溃/挂起、预设保留与继承、墙/实体填充/桥接/支撑等多类修复。2.5.5 的墙/填充改动可能改变相同的切片配方相对旧版的走线，因此不能只看版本号或能否启动，必须用相同模型和配方实际比较 G-code。
- 补丁所需的核心几何文件 `PerimeterGenerator.cpp/.hpp` 上游两版未改；将 2.5.2 的增强补丁应用到干净的 2.5.5 源码，只有上下文偏移，无冲突。静态审阅不能替代运行时验证。

## 本轮发现并修复的真实问题

最初直接编译出的 2.5.5 增强 DLL 可以启动，但用真实的 `MM slb` 自定义打印机/工艺/耗材预设实际切片时发现：

- `none` 正常：约 900 KB G-code、耗材 917.60 mm。
- `half` / `wide` 异常：只有约 318 KB、469.69 mm，且只剩 `Outer wall` / `Overhang wall`，内墙、填充大面积消失。

定位到补丁的 Arachne 分支把 `to_polygons(inner_after_head)` 的**临时对象**直接传给 `WallToolPaths`；其构造函数按引用保存 `outline`，临时对象在语句结束时销毁，后续生成内墙时引用了悬垂对象。受控试验中把轮廓保存在具名变量后，内墙和填充立即恢复；`libslic3r` 的经典墙生成器原本不受影响。

修复为在 `tail_paths` 整个生命周期内持有具名的 `Polygons inner_after_head_outline`，不改核心线宽算法、不改上游文件。最终 DLL SHA-256 为 `CF8275F7D242E179302B00DFB56287C7C3FB53775E579D8B720230F4CA7A850D`，大小 97,387,520 字节。修复后的可应用源码补丁为 `brick_bite_2.5.5.patch`（17,458 字节，SHA-256 `04C10BE1B7947D98848C94C02FC96420F47E09411B0E5606ABD3953F8800EA7A`）。

## 编译与验收

- 用官方 `build_win.bat`、VS2022 Release x64重新构建依赖与补丁后的 Slicer；主程序由修复后的 `libslic3r.lib` 重新链接。新增的 2.5.5 补丁较旧版增加 Arachne 引用生命周期修复。
- GUI 在**独立 datadir 副本**中实际启动为 `Untitled - OrcaSlicer`，日志确认 `gui mode, Current OrcaSlicer Version 2.5.5`，窗口有正常响应、非白屏；使用真实配置副本时能看到用户预设/最近工程界面。未修改真实用户配置。
- 升级前已完整备份 `%APPDATA%\OrcaSlicer`（825 文件）与 `%LOCALAPPDATA%\OrcaSlicer`（379 文件），总计 1204 文件 SHA-256 清单；包含 `MM slb` 系列 4 个自定义机器 JSON、3 个自定义工艺 JSON、1 个自定义耗材 JSON 及相关 info/备份。测试完成后真实 Roaming/Local 与升级前备份逐文件 SHA-256 零差异。

### 真实切片回归（模型 `bracket.stl`，用户真实 `MM slb 0.4 nozzle - 拷贝` / `0.40mm 标准 - 普通` / `Generic PETG @System - 拷贝` 配方，Arachne，3 墙，层高 0.2 mm）

| 模式 | 外墙 | 内墙实际线宽 | 结论 |
|---|---|---|---|
| none | 基线保持不变 | 全部正常生成 | 基线 |
| half | 与 none 的宽度多重集相比仅少 1 条 0.399999，整体保持；不随砖砌减宽 | 普通内层 0.45；交替层出现 0.25（计划半宽 0.225 按 1.25×层高夹到 0.25），其余内圈保持正常 | 内墙材料全部恢复，窄/恢复交替 |
| wide | 与 none 宽度多重集完全一致 | 交替层出现 0.25 与 0.675（偶数层保留 0.45 的其他内圈） | 内墙材料全部恢复，宽窄交替 |

- 修复后 half ZIP 215,429 B、耗材 908.96 mm、TYPE 398 处；wide ZIP 251,239 B、耗材 954.43 mm、TYPE 392 处；none ZIP 103,253 B、耗材 917.60 mm、TYPE 378 处。旧增强同配方 half 实测耗材 910.80 mm、内层 0.45 / 交替层 0.25 的分布与新版一致；新版 half 的外墙宽度集合与旧增强也一致。结果证明修复后没有丢内墙/填充，且新旧正常配方差异处于上游 2.5.5 输出变化范围。
- 额外验证 `brick_wall_keep_outer` / `brick_wall_keep_layers` 真实生效：`keep_outer=0` 时 half 外层奇数层为 0.25 mm、wide 为 0.25/0.60 mm 交替，内墙保持完整；`keep_outer=1,layers=2` 时外层保持，改变发生在更内圈，half/wide 均生成完整墙体与填充。`wall_generator=classic` 的 half/wide 也生成完整内外墙及填充。

## 本机安装与清理

- 新增强版位于 `E:\OrcaSlicer-2.5.5-BrickBite`；发布包解压后即为该 ASCII 路径运行目录，可直接启动 `orca-slicer.exe`。首次启动若被 Windows 标记为下载文件可正常确认来源；不要覆盖或删除 `%APPDATA%\OrcaSlicer`。
- 仅在候选版本通过实测后删除已确认过时的本地 OrcaSlicer 2.5.2 增强版、2.4.2 官方旧版与临时旧测试副本；旧快捷方式替换为新版快捷方式。Bambu Studio `02.09.02.65` 已是当前最新，保持其 v1.7.1 安装与用户配置不变。
- 原 2.5.2 的 `none_orca.gcode.3mf`、`half_orca.gcode.3mf` 与旧运行时基线等证据保留在 `11_installer\release_evidence_v1.8.0`，用户配置备份 `06_config_backup\OrcaSlicer_20261231_before_v255` 不删除。

## 发布资产

- `BrickBite-OrcaSlicer-2.5.5-Windows-x64.zip` — 自包含 Windows x64 运行包（主程序、DLL、依赖、Python、资源）；校验值见 `SHA256SUMS.txt`。
- `brick_bite_2.5.5.patch` — 可对官方 `v2.5.5` 源码树 `git apply` 的六文件源码补丁。
- `SHA256SUMS.txt` — 发布资产与关键二进制校验值。

上游官方发行页：https://github.com/OrcaSlicer/OrcaSlicer/releases/tag/v2.5.5
