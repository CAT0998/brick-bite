# 扩展功能与新走线算法指南

> 适用对象：在 Brick Bite 增强版里增加新功能、新的砖砌／挤出／走线算法，或以后把插件做成可单独启停模块的维护者。本文区分**已有注册表骨架**与**还需实现的分功能调度**。源码基准：`brickbite-dual/src` 截至 16:10 的正式编码 work 快照（全局 `EnablePluginVersion` 开关、启动叠层、隐藏内部弹窗与异常恢复提示、`ClickControl` 定向控件消息已落地）；流程真机证据来自此前 v1.6 试用 `4FB51663…`。不要只改文档或加一条 descriptor 就以为新算法已完成。

## 1. 先理解分工：套壳不负责算走线

套壳只做四件事：拉起并隐藏／显示两个原生进程、在真正的用户流程节点搬运工程与切片、把增强版的发送动作转交官方、标识与弹窗护栏。**切片路径计算发生在增强版二进制内**（回滚的 Brick Bite v1.3.2 DLL 及其插件实现）。因此“新增一个走线算法”通常分两部分：

1. **算法本体**：在增强版的原生 C++/插件层计算挤出路径，写入标准 project/gcode 结果；
2. **套壳描述与策略**：在 `FeatureRegistry` 登记它叫什么、在哪个原生工作区需要显示增强版、启用状态、输出是什么、可能需要的配置/校验。若它仍输出可由官方原版载入的标准 `.gcode.3mf`、仍使用同一个工具条切片动作，则**不需要改双向同步骨架**。

套壳不是动态链接进 Bambu Studio 的进程内插件加载器；当前 `FeatureRegistry` 是壳内的能力清单，不是任意 DLL 自动发现框架。正式实现如需外部模块，可在这一层增加配置/加载器，但不能绕过原生签名边界。

## 2. `FeatureRegistry.cs` 当前已有什么

```csharp
internal sealed class EnhancedFeatureDefinition {
    public string Id;                 // 稳定机器标识，例 brick-bite.wall-bite
    public string DisplayName;        // 人类可读，例 Brick Bite
    public string[] EntryWorkspaces;  // 需增强版的原生工作区，例 准备、预览
    public string Summary;            // 算法/功能说明，写启动日志
    public bool Enabled;              // 当前进程内是否启用
    public string OutputKind = "sliced-gcode-3mf";
}
```

`FeatureRegistry.CreateDefaults()` 是唯一内置登记处，目前只有一个 descriptor：`Id="brick-bite.wall-bite"`、`DisplayName="Brick Bite"`、`EntryWorkspaces={"准备","预览"}`、摘要“砖砌咬合首圈线宽交替与相邻层半砖偏移”、`Enabled=true`、`OutputKind="sliced-gcode-3mf"`。

已实际被其它代码消费的接口：

| 成员 | 消费者 | 实际作用 |
|---|---|---|
| `FeatureRegistry.All` | 未来管理 UI/测试 | 返回可变 `List`；目前仅只读式访问，不建议运行中直接改字段 |
| `EnabledNames()` | `Branding.cs` 的 `PluginBadge`、启动说明、日志 | 启用功能的 DisplayName 用 ` + ` 拼接；徽标变 `【已启用 … 插件】`，托盘/标题随之变化 |
| `OwnsWorkspace(title)` | `ShellRouter.IsFeatureTab` | 只要任一启用功能的 `EntryWorkspaces` 含该标题，则该原生标签归增强版显示；否则归官方 |
| `DescribeEnabled()` | `Branding.InitializeBranding` 写日志 | 逐条输出名称、ID、摘要、OutputKind，便于排障知道当前增强壳装载了哪些声明 |

**目前没有消费的保留字段／能力**：`OutputKind` 只写日志，没有按输出类型分派的导出器；没有每功能设置面板、动态 DLL 注册、独立启停、版本兼容检查或算法参数 schema。注释里的 “future per-feature algorithm slot / settings provider” 是预留位，不是既有运行功能。新增算法若不符合当前唯一 `sliced-gcode-3mf` 输出，就必须实现对应分派，而不是只把字符串改掉。

## 3. 新增一个走线算法：具体步骤

以下以假设的 `brick-bite.vase-spiral`（螺旋花瓶走线）为例；它不是已实现功能，只是接入示例。

### 第 1 步：在增强版原生项目实现并证明算法

- 在负责 Brick Bite 补丁的源码里实现参数解析、配置序列化、挤出路径生成、预览标识、切片后处理等。保持已有算法 ID／配置键兼容，给新参数稳定名称与默认值；例如 `vase_spiral_mode` 不应复用互不相关的砖砌字段造成回滚难。
- 明确哪些原生工作区需要让用户看到新控件。多数情况下仍是 `{"准备","预览"}`；仅增加“准备”里的参数和“预览”里的路径时可复用整套流程。
- 生成项目必须仍是官方可读的 3MF；切片结果应满足当前 `ValidateSlicedFile`：ZIP 完整、至少一个非空 `.gcode` 条目、通常伴随 `.gcode.md5`，大小≥500字节。保留或扩展 `Metadata/project_settings.config` 中参数，便于回归确认算法实际生效而非仅 UI。
- 用真实切片独立验证路径差异（按层/特征统计挤出线宽或轨迹），保存小样 `.gcode.3mf` 作为 golden sample；不要把“窗口里出现了一个选项”当作算法完成。

### 第 2 步：登记 descriptor

在 `FeatureRegistry.CreateDefaults()` 的 `list` 里添加新对象；若是同一补丁包里的第二个算法可新增条目，不必复制类：

```csharp
list.Add(new EnhancedFeatureDefinition {
    Id = "brick-bite.vase-spiral",
    DisplayName = "Brick Bite", // 若同属 Brick Bite 家族可沿用品牌名；或独立名称
    EntryWorkspaces = new[] { "准备", "预览" },
    Summary = "连续螺旋外壁走线实验功能",
    Enabled = true,
    OutputKind = "sliced-gcode-3mf"
});
```

注意：`EnabledNames()` 会把所有启用项的 DisplayName 用 ` + ` 拼起来。若同一家族两个算法都叫 `Brick Bite`，徽标可能出现 `Brick Bite + Brick Bite`；应把品牌摘要字段和具体功能名区分，或在正式版改为去重/显示产品名 + 功能数量。当前只是静态骨架，暂无独立 `FamilyName` 字段。

### 第 3 步：确认显示路由是否要改

- **仍只用现有准备／预览**：`OwnsWorkspace` 已返回 true，无需改 `ShellRouter.RouterTabs`。透明热区、切显示、官方后台载入、发回官方全部沿用。
- **需要新的增强原生标签**（例如“新算法实验室”）：只在 `EntryWorkspaces` 加中文标题不够。`RouterTabs` 当前固定七项，`FindRouterTab` 靠可见 `wxWindow` 文本，官方端也必须有可定位对应页才能从增强切出；需同步扩展 `RouterTabs`、`OnRouterHotspot` 对官方标签的映射和托盘默认页。若只有增强版有新标签而官方没有，应新增“仅增强拥有的页面”规则，点其它官方页直接切官方；不要假装官方也存在同名标签。
- **普通官方工作区仍原版所有**：设备、项目、校准、耗材管理、首页不被新 descriptor 占用，除非将来产品明确决定增强某个原生页；那属于 UI 契约变更，应单独评审，不应被某算法顺手占用。

### 第 4 步：全局插件版本开关（正式源码已实现）与未来分功能开关

正式 work 源码的 `ShellConfig.Bool/PersistBool` 已实现全局键：

```ini
EnablePluginVersion=true
```

- 默认 `true`；读取优先级为环境变量 `BRICKBITE_ENABLE_PLUGIN_VERSION` → INI → 默认。`1/true/yes/on/enabled` 与 `0/false/no/off/disabled` 大小写不敏感，非法值回退传入默认 `true`。启动日志明确 `插件版本开关 EnablePluginVersion=true…/false…`。
- 托盘第一项 `pluginToggleItem`：“启用 Brick Bite 插件版本（保存设置，下次干净启动生效）”。点击取反并 `ShellConfig.PersistBool("EnablePluginVersion",next)`：保留其它配置与注释，已有键就地写 `true/false`，缺键追加说明注释与键；用 UTF-8 无 BOM。当前运行 `enhancedFeatureEnabled` 不变，只弹托盘 bubble 提示下次生效；`Start()` 才重新读取。
- `false` 纯官方模式：`enhancedFeatureEnabled=false` 时跳过 `EnsureSingleInstanceProfiles`、不建 worker、不安装 `WH_MOUSE_LL`、不调用 `InitializeRouter/InitializeBranding`；`StartStockOfficialOnly()` 复用已运行官方或只启动 `OfficialExe`，不启动 FeatureExe、不建透明热区、无启动叠层/徽标、无自动同步。worker/timer 虽然后台消息循环存在，但不路由、不操作应用。退出托盘仍可退出。
- `true` 是前面所有章节的增强流程。开关只影响下一次**干净启动**，避免切片或交接半途改变进程/钩子状态。
- **分功能开关仍是未来项**：当前 descriptor 的 `Enabled` 是静态编译默认；全局 false 一票关闭所有，不能单独关闭某个算法而保留另一个。未来可增加 `FeatureSwitches`（按 `Id`）或配置区块，要求：无效值回退编译默认；关闭算法时其 `EntryWorkspaces` 不再因它抢占；若该工作区无其它启用功能则回官方；若全部关闭等价纯官方。届时需在安全空闲点重建运行时状态或重启，不能直接运行时改 `List` 字段就宣称安全。正式实现后同步更新本节。

### 第 5 步：输出、预览和官方接收验证

- 若仍是 `sliced-gcode-3mf`，套壳 `ExportCurrentSlice` → `ImportSliceInPlace` → 官方原生预览无需改代码。官方发送窗须实际识别新 gcode 并显示正确机型/喷嘴/耗材。
- 在官方预览检查文件统计与增强版预览一致：耗材重量/长度、时间、层数；可辅以导出 ZIP 中 `Metadata/project_settings.config`、路径层宽统计。
- 如果新算法需要不同输出（多文件、参数包、新建项目而非切片、增量模型等），在 `FeatureRegistry` 之外需定义新的传输适配器、校验器、导入机制、完成事件与失败回滚；当前没有通用插件 API，不能只改 `OutputKind` 字符串。

### 第 6 步：文档、版本与回归

- 给算法分配稳定 ID、首次版本、参数变化/迁移说明；保留旧 `.3mf` 样本。
- 记录哪些层改了、哪些公共层不用改（见下），在回归矩阵加该功能对应行。
- 算出的路径要与原版／旧版砖砌基线对照，避免新算法改变既有 Brick Bite 默认输出；若是实验算法默认关闭，确认开关关闭路径无副作用。

## 4. 哪些公共层通常无需改

| 公共层 | 源码 | 复用原因／边界 |
|---|---|---|
| 路径解析与 single_instance | `ShellConfig.cs`、`ShellRouter.LaunchMissingApps` | 仍用同一增强 EXE 时路径不变；新功能若另建可执行需新增进程管理，当前只支持一个 FeatureExe |
| 双进程显示路由 | `ShellRouter.cs` | 只认功能区标题；新增算法在现有准备/预览内完全复用 |
| 原版→增强同步 | `DualSync.CaptureOfficialProject/LoadProjectIntoFeature` | 原生项目另存纯工程为通用3MF；新算法参数随工程3MF保存。若新算法有增强独有且官方不能保存的配置，需设计侧车/转换，当前不处理 |
| 增强→原版切片自动交接 | `RunAuto/ExportCurrentSlice/ImportSliceInPlace` | 仍输出标准 `.gcode.3mf` 则复用；导出源是功能版原生保存文件，算法在生成 gcode 内生效 |
| 动作转交与取消返回 | `InvokeOfficialAction/MonitorOfficialActionView` | 官方同名打印/发送行为不变即复用；若新功能增加不同动作名称需更新 `Actions` 和官方定位 |
| 弹窗监督 | `FlowControl` | 原生保存、脏提示、进度等共通；新功能若引入新弹窗类型需加规则并测 |
| 标识与启动层 | `Branding` | 名称由注册表派生；正式新增算法摘要可能需要把品牌与功能名分开 |

## 5. 已知不能假设的耦合与正式改进方向

1. **中文标签硬编码**：`Actions` 四个动作、`CaptureFeature` 以“切片”开头识别、`FindRouterTab` 中文标签、`FindOfficialRow` 精确 CleanLabel。新增功能若改按钮文字、加图标-only按钮或多级菜单，现探测会漏。应优先换语义化控件ID/可访问性名称或稳定快捷键命令，至少集中成一份界面契约而非散落魔法字符串。
2. **工具栏位置启发式**：`CaptureFeature` 只扫顶部130px、右侧3/5；`CaptureOfficial` 同样区域。新布局改变可能误判 Busy/完成。需更新并用真实窗口枚举核对。
3. **单一输出类型**：`OutputKind` 目前不调度。多产物算法需新增适配器；不要让官方收到未经校验的私货格式。
4. **程序化控件现状**：正式 work 源码已用 `ClickControl`（原生 `BM_CLICK`，自绘 wxWindow 定向 `PostMessage(WM_MOUSEMOVE/DOWN/UP)`）和 `AttachThreadInput` 取代所有全局鼠标脚本；内部弹窗先 `ShowWindow(0)` 隐藏。`keybd_event` 仅保留给 Ctrl+G、Ctrl+Shift+S、Esc 重试的原生菜单快捷键，不用于点击弹窗。新功能自动化不得引入 `mouse_event/SetCursorPos` 或盲坐标物理点击；最终 binary 需回归新控件定向消息确实触发。
5. **动态注册/隔离**：`FeatureRegistry` 静态 list，已有全局 `EnablePluginVersion` 开关（见第4步），但仍无按功能的独立启停、算法版本/依赖检查或设置 UI。正式可引入 `IFeatureModule`/配置 schema，但算法仍需人工评审、测试与签名边界，不能热加载未经验证的 DLL 进官方进程。
6. **官方升级兼容**：新算法仍依赖增强版回滚原生；官方65保存的工程若能由增强打开才可用。更新官方可能改变保存快捷键、标题、单实例、3MF schema；新增功能不能绕过 `OFFICIAL_UPGRADES.md` 的回归。

## 6. 新功能接入检查清单

- [ ] 算法有唯一稳定 `Id`、中文显示名、明确工作区与输出类型。
- [ ] 在增强原生代码实现、默认值/序列化/旧工程迁移、预览标识完整。
- [ ] `FeatureRegistry.CreateDefaults` 登记；检查 `EnabledNames`、徽标、托盘中英文长度和同名拼接问题。
- [ ] 若占新原生标签，扩展路由器与官方返回路径；普通界面仍归原版。
- [ ] 插件总开关关闭时纯官方：无 FeatureExe、无钩子/徽标/叠层/同步；托盘勾选写盘且当前运行不中途切换，重启后生效（正式源码已实现，最终构建实跑）。
- [ ] 若实现分功能开关，关闭的算法不占增强显示/不加载逻辑，全部关闭等价纯官方。
- [ ] 用真实切片差异证明算法改变了目标路径；ZIP CRC/结构校验通过；记录样本与统计。
- [ ] 官方→增强导入新/旧工程均保留参数；增强切片→官方同PID后台载入；取消发送返回增强。
- [ ] 中文/英文界面、缩放、不同窗口尺寸下控件探测仍正常；未知弹窗不卡死。
- [ ] 不修改官方签名，不让增强版执行签名操作，不自动点最终发送。
- [ ] 更新架构/升级/用户文档和回归矩阵；除非正式发布获批，不推 GitHub Release。
