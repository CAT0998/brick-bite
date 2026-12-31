# Brick Bite 套壳架构：双进程、单向升级的双向工程同步

> **v1.7.1 全新安装首次启动修复（最新）**：v1.7.0 真正卸载、删除私有配置后首次启动时 Internal conf 不存在，旧 Shell 仅告警，新建 profile 默认 single_instance=false；自动交接会起第二个增强 GUI（实测 PID19512→额外15264）并显示配置向导。v1.7.1 在启动前对缺失 Internal conf：若已登录且已引导的官方 BambuStudio.conf 存在，则复制为增强独立配置种子（沿用语言/区域/机型/完成引导，单实例true）；否则只写最小 app.single_instance=true 并有效MD5，由原生补全其余默认，不伪造隐私同意。重清 Internal 后首次启动日志确认沿用种子，官方14048→增强2392自动导入后增强仍只有2392，无向导。Shell 84,480 B SHA-256 `089FAC0E2620A30475D936F5CD244843D73464F9260217959FFCCF640E91561E`。详见 `release_notes_v1.7.1.md` 与 `release_evidence_v1.7.0/fresh_reverify`。


> **v1.7.0 上游升级完成（最新）**：增强工作区不再使用回滚 `.62` 二进制，而是从官方稳定源码 `v02.09.02.65` 复制/下载到 `E:\bambu-v65-build\BambuStudio-02.09.02.65`，`git apply --check` 通过并应用 `brick_bite_bambu_02.09.02.62.patch`。用 D:\VS2022BuildTools MSVC14.44 + 现有 `bambu_deps` 完成 CMake VS17 x64 Release 配置；MSBuild 实际完整编译退出0（计时4113秒，包含中断续编），生成 `BambuStudio.dll` 92,118,528 B SHA-256 `12F61F71A3C55DEBAC7080871F0BF4712E384E6E4F6674ADF62906CD82C64207` 和 `bambu-studio.exe` 146,432 B version `02.09.02.65` SHA-256 `16D0B58F103AFEC99E88A596518B2959CFAFA6BE332B7D8F6A5EA261E7FB49F6`。新 DLL 内实测包含 Brick bite 参数/枚举标签；真实 UI 可选无/半宽/宽窄，P2S0.2/PETG同配方三次实际切片 G-code 对照：无→内墙仅0.22mm/7.14m/21.81g；半宽→0.125与0.22交替/6.87m/20.98g；宽窄→0.125与0.33等变化/7.36m/22.49g；详见 `release_evidence_v1.7.0` 与 `release_notes_v1.7.0.md`。新的 `.65` 增强版已通过套壳实际启动、自动导入tower与真实切片自动导出交官方同PID的集成验收；归属提示条与启动层自动显示 `.65`。最终 v1.7.0 Shell 83,968 B SHA-256 `45E8251618A110227B5A3B8F19454D71FB7BC90281B30145EC912BF872B14496`。下文 v1.6.x 为历史设计/修复记录；涉及 `.62` 增强路径/哈希的段落仅指旧版本。


> **v1.6.2 交互提示/启动层修订**：`StartupOverlay` 现在是拉起进程前先显示的不透明全屏覆盖层，原生主窗在加载期保持隐藏；RouterTick 在两个主窗都可用时先 `CloseStartupCoverBeforeReveal` 再 `DoRouterSwitch`。原 `ClickThroughNotice`/TopMost 徽标由 `PluginPromptBar` 取代：`UpdateEnhancedPrompt` 每 tick 设位置/可见性，以跨进程 `GWLP_HWNDPARENT` 归属增强主窗并用 `GetWindow(GW_HWNDPREV)+SetWindowPos` 置于增强窗口正上方，不置顶于其它应用；内置开关 `Toggled` 写 `EnablePluginVersion` 并同步托盘，点击后 `ActivateWindow(routerFeature)` 归还键盘焦点。`FlowControl` 等 wxWidgets 按钮创建后再处理已知延迟提示：“同步打印机信息”安全取消迁移、“保存或丢弃修改值”丢弃隐藏旧视图临时预设；未识别/按钮未齐不永久标 answered。自动同步失败记录 `autoSyncFailedTitle` 防同标题风暴重试。正式 v1.6.2 Shell 为 83,968 B，SHA-256 `DEB5DBDFCC07555CA92874E614427A0948B1588BEECBC16613142DF7F1C0EFF2`。


> **v1.6.1 真实事故修订（优先阅读）**：v1.6.0 仅一次 `WM_SETTEXT` 就点保存。实际安装版首次打开模型时，通用保存框尚未完成初始化，把文件名重置为下载目录的默认名称（与已有文件同名），触发“确认另存为”；幕布隐藏了确认，但旧收集器把所有标题含“另存为”的窗口都当作路径选择框跳过，官方主窗被隐藏模态禁用而卡住。v1.6.1 的 `FillSaveDialogVerified` 重新定位 Edit、写入受控目标、用 `WM_GETTEXT` 精确回读并保持稳定 220ms；`CollectTransferDialogs` 单独保留“确认另存为/Confirm Save As”并安全选“否”，绝不覆盖默认目录文件；点击保存后等待受控文件落盘或保存框关闭，未受理则最多重试三次。原生 Button 的 `ClickControl` 用带超时同步 `BM_CLICK`，避免隐藏确认只排队不派发。另修复幕布隐藏的延迟版本/配置更新提示：`SweepOfficialNags` 现在扫描隐藏 #32770、先关闭已启用的提示并重试其子提示，避免增强主窗长期禁用。正式 v1.6.1 Shell 为 78,336 字节，SHA-256 `5398C0B8BE3FC8CDD0EFCEE31870B8223C248D98FD17C95B99596C7CAB194570`。以下正文保留 v1.6.0 设计与正体验证经过；保存写入与提示清理细节以本修订为准。


> 技术笔记，面向维护者，不是用户教程。文中 `O` 指官方签名 Bambu Studio，`E` 指保留砖砌插件的回滚增强版。**正式源码已同步到 `D:\CAD_Workspace\10_opensource\shell`，与 `brickbite-dual/src` 全部 `.cs` 相同；仓库 `build.cmd` 最终构建 `BrickBite.Shell.exe` 为 76,288 字节，SHA-256 `1D294CF83127A1C77607BF43EE8782197935EE6B73A93BE620EAF05E248F41B5`。** 正式源码已实现并经同源候选 `2C03…` 与最终 `1D29…` 构建验证（证据 `formal_selftest_full.log`）：启动叠层显示、`EnablePluginVersion=false` 仅官方、官方→功能版自动同步及隐藏另存/脏选否、功能版切片隐藏 Ctrl+G 保存框并经消息保存、官方同 PID 后台导入、定向 `ClickControl` 主按钮及下拉、发送窗取消返回、恢复提示隐藏取消。最终 `1D29…` 于16:18实际启动，日志可见幕布安装、官方/功能版 PID `15400/10400`、恢复提示隐藏取消、官方首页及叠层就绪关闭。历史 v1.6 试用 `4FB51663…` 的日志/截图仍保留用于说明流程发现经过；凡两者行为不同，以正式源码/最终构建为准。

## 1. 定位：原版是宿主，增强版只是插件工作区

真正执行产品功能的是官方签名原版 `O`：登录、在线模型、本地打开工程、设备、项目、校准、耗材管理、发送窗口、打印进度、历史都属于它。`E` 不是第二套完整产品，只是把砖砌插件带进原生“准备／预览”的增强视图。

| 用户上下文 | 显示 | 原因 |
|---|---|---|
| 启动、未进入增强流程 | 官方首页 | 原版是默认主界面 |
| 首页／在线模型／MakerLab／登录 | 官方 | 联网与模型获取归官方 |
| 设备／项目／校准／耗材管理 | 官方同名页 | 普通功能不改、不重做 |
| 增强版可注册的“准备／预览” | 增强版 | 砖砌参数、砖砌路径预览需要插件代码 |
| 增强版点打印／发送 | 先临时显示官方发送模态 | 真正发送由官方完成；取消则回增强预览 |
| 用户确认真实发送之后 | 保持官方 | 任务／设备进度已由官方接管 |

`FeatureRegistry.OwnsWorkspace(title)` 是“这个工作区是否属于增强版”的判定入口；当前注册 `准备`、`预览`。原版自己的准备／预览除非是切片后短暂发送交接，不应当作为常规界面展示给用户。

## 2. 进程、线程与配置

### 2.1 单套壳进程 + 两个原生主进程

- 套壳是 .NET Framework x64 WinForms `winexe`，入口 `Program.Main`。具名互斥 `Local\BrickBite.Shell.v1` 防重复；`--export-once` 诊断走 `ExportCurrentSlice` 后退出。
- `AutoHandoffContext` 用多个 `partial` 文件拆职责：启动/托盘/钩子/切片导出在 `BrickBite.Shell.cs`；进程探测与路由在 `ShellRouter.cs`；工程传输在 `DualSync.cs`；弹窗监督在 `FlowControl.cs`；标识在 `Branding.cs`；路径与配置在 `ShellConfig.cs`；功能注册表在 `FeatureRegistry.cs`。
- 套壳内部：UI 线程跑 80ms `System.Windows.Forms.Timer` → `Tick()` → `RouterTick()`；后台单个 `ShellSyncWorker` 从 `jobs` 队列串行执行 `auto` / `action` / `tofeature`。因此交接期间 UI 计时器仍响应，工作线程不直接操作 WinForms 控件（只发 Win32 消息、更新 `activeKind` 等字段）。
- 托盘 `NotifyIcon` 文本为 `Brick Bite 已启用插件｜增强版 <EnhancedVersion>`；菜单能请求显示增强准备、官方设备、官方首页/在线模型、立即导出、暂停/恢复、打开 `auto\`、`project-sync\`、日志、退出。`pump` 隐藏窗仅作消息泵；活动热区/徽标 `ShowInTaskbar=false`，任务栏只留一个可见主窗口。

### 2.2 启动与接管

`Start()` 现行顺序：`enhancedFeatureEnabled=ShellConfig.Bool("EnablePluginVersion",true)` → 仅启用时 `EnsureSingleInstanceProfiles()` → 日志记录开关与路径 → **仅启用时** `InitializeDialogCurtain()`（WinEvent 幕布）、启动 `ShellSyncWorker` → 建隐藏 pump/托盘（含可勾选“启用 Brick Bite 插件版本（保存设置，下次干净启动生效）”；当前状态 bubble 提醒）→ 启动80ms timer → **若关闭**调用 `StartStockOfficialOnly()` 后立即 return；**若启用**才安装 `WH_MOUSE_LL`（`SetWindowsHookEx(14,…)`）→ `InitializeRouter()` → `InitializeBranding()`。关闭模式的 timer 仍运行，但 `routerReady=false`、worker 未启动、幕布/钩子未安装、未调用 LaunchMissingApps/InitializeRouter/InitializeBranding，不会自动同步或显示增强层。`Shutdown/Dispose` 会 `ShutdownDialogCurtain()`。

`InitializeRouter` 为 `RouterTabs = {准备,预览,设备,项目,校准,耗材管理,首页}` 各建透明 `ShellHotspot`；`LaunchMissingApps`：

1. `FindProcesses(OfficialExe)`，没有就 `StartApp` 拉起，有则复用；锁内设 `managedOfficialPid`。
2. `FindProcesses(FeatureExe)`，没有就拉起，有则复用。

`FindProcesses` **不用** .NET `Process.GetProcessesByName`：本机实测它看不到跨上下文既有实例，导致重复启动。改用 `RouteNative.PidsByName` → `EnumProcesses`（数组带 `[Out]` 封送）→ `QueryFullProcessImageNameW` 取真实路径，再 `SameExe` 与配置路径忽略大小写比较。`FindMainWindow` 枚举该 PID 的 `wxWindowNR`，标题含 `BambuStudio`、排除更新提示、宽>500 高>300 中面积最大者。

两个配置独立：官方用 `%APPDATA%\BambuStudio`，回滚增强版用 `%APPDATA%\BambuStudioInternal`。可执行文件及套壳运行目录应放纯 ASCII 路径；本机中文工作目录曾让子 Bambu 启动报 `boost::filesystem::create_directories: Invalid argument`。试用机可执行路径：

```
官方 E:\bambu-official-2.9.2.65\bambu-studio.exe   （02.09.02.65）
增强 E:\bambu-test\feature-install\bambu-studio.exe（回滚 DLL，文件版本 02.09.02.62，Brick Bite v1.3.2 插件）
```

### 2.3 路径配置 `ShellConfig`

路径优先级：环境变量 `BRICKBITE_OFFICIAL_EXE` / `BRICKBITE_FEATURE_EXE` → INI 键 `OfficialExe` / `FeatureExe` → 内置测试机默认。INI 默认 exe 旁 `BrickBite.Shell.ini`，可由 `BRICKBITE_SHELL_CONFIG` 指定；UTF-8 读取，忽略空行、`#`、`;`、`[section]`，支持引号、`%ENV%`、相对 exe 目录路径。每个路径来源记入 `ShellConfig.Notes` 并启动写日志。模板见 `shell/BrickBite.Shell.ini.example`。

**插件版本开关（正式源码已实现）**：`EnablePluginVersion` 默认 `true`。`ShellConfig.Bool(key,fallback)` 优先读环境变量 `BRICKBITE_ENABLE_PLUGIN_VERSION`，其次 INI；`1/true/yes/on/enabled` 为真，`0/false/no/off/disabled` 为假，非法值回退默认；`PersistBool` 保留其它行/注释，在原键就地写 `true/false`，没有则追加说明注释和键，UTF-8 无 BOM。托盘勾选只写盘并提示下次干净启动生效，不改当前 `enhancedFeatureEnabled`，避免切片/交接中途切半状态。纯原版模式复用已运行官方或只启动官方；不启动增强版、不装鼠标钩子、不建热区、不显示启动叠层/徽标、不做同步。

### 2.4 `single_instance`：文件通道的前提

两版上游的 `InstanceCheck.cpp` 用 `single_instance` 配置（位于 `BambuStudio.conf` 的 `app.single_instance`）及 `--single-instance` 开关决定：已有同二进制同版本实例时，后启动进程通过 `EnumWindows` 找同 hash 主窗，`SendMessage(WM_COPYDATA,dwData=1,…)` 投递 C 风格转义的命令行；接收进程 `OtherInstanceMessageHandler.handle_message` 解析存在的路径并 `wxPostEvent(EVT_LOAD_MODEL_OTHER_INSTANCE)`，由 Plater 载入。发送进程退出；主 PID 不变。

本机 `.65` 与旧增强版配置原本均为 `false`。直接传 `--single-instance` 被当前二进制以退出码 `-2` 拒绝，所以 `ShellConfig.EnsureSingleInstanceProfiles()` 在启动时修改两个 `BambuStudio.conf`：

- 只把 `app.single_instance` 改/插为 `true`，其它设置保留；
- 首次改动前写 `<conf>.brickbite-before-single-instance.bak`；
- 去掉旧校验尾，按原格式 `indent=4`、LF 求 MD5 大写，再写 UTF-8 无 BOM、CRLF 和 `# MD5 checksum <HEX>` 尾；
- 配置尚不存在时返回“首次启动后需重启套壳”，不凭空造坏配置。

**正式注意**：升级官方后必须再次验证这个键仍有效；不要盲目假定命令行开关可用。两个配置是用户数据，套壳只应改该键并备份。

## 3. 显示状态机

### 3.1 两个独立概念

- `activeKind`：`1`=官方，`2`=增强版；是当前想呈现的窗口。
- `routerShownKind`：路由器上一次真正 `DoRouterSwitch` 呈现过哪边。若两者不同，`RouterTick` 主动补一次切换，修正“后台只改 activeKind、官方还隐藏导致等待死锁”。

`RouterTick` 每80ms：刷新两个 PID/HWND、关闭已知启动提示、首次就绪把 `routerEverSwitched=true` 并**默认 `activeKind=1` 显示官方首页**，不显示空增强准备。`activeKind=2` 只在完成后台同步、用户进入增强上下文或路由请求时设置。

### 3.2 真正切换窗口的方法

`DoRouterSwitch`：记录 shownKind；隐藏另一侧 `ShowWindow(B,0)`；通过 `SetWindowLongPtr(GWL_EXSTYLE)` 给隐藏侧加 `WS_EX_TOOLWINDOW` 去任务栏、可见侧去 toolwindow 加 `WS_EX_APPWINDOW`；必要时 `SW_RESTORE`，`ShowWindow(5)`；`SyncRouterGeometry` 用 `SetWindowPos` 把隐藏侧矩形对齐可见侧；`ActivateWindow(A)`。**最新正式源码**的 `ActivateWindow` 用 `AttachThreadInput` 处理前台锁，不再按 Alt 或注入鼠标键盘（试用 binary 曾有 Alt 辅助，现源码已清除）。`ShutdownRouter` 关闭热区，至少恢复当前活动侧可见，避免退出后两边都隐藏。

### 3.3 透明热区与导航

`UpdateRouterSpots(A)` 仅当活动窗口在前台/其子窗/自身热区、非最小化且未 `syncBusy` 时显示热区。活动为官方时只覆盖增强版拥有的 `准备/预览`；活动为增强时覆盖其余 `设备/项目/校准/耗材管理/首页`。`FindRouterTab` 找可见 `wxWindow` 文本 trim 后等于标签名；“首页”是唯一例外，按位置找左上无文本图标子窗。`ClickRouterTab` 对它 `PostMessage` `WM_MOUSEMOVE/WM_LBUTTONDOWN/WM_LBUTTONUP`，不移动系统鼠标。

`OnRouterHotspot(title)`：

- 目标是官方普通工作区：直接 `activeKind=1`、切窗、点官方同名标签。故增强准备点设备，看到的是官方设备页及已被后台导入的结果。
- 目标是增强准备/预览且当前是官方：先 `TryStartOfficialToFeature(title)`；需要同步则保持官方显示直到 worker 确认导入，再切增强对应页。若官方文档没变（标题等于 `syncedOfficialTitle`），只切窗口不改数据。
- `ShowFeatureTab` 托盘入口也走同一规则；`ShowOfficialTab` 对“首页”不映射为设备。

### 3.4 用户切片主流程与时机

1. **启动**：官方首页。增强版已拉起等待，原版标题不加后缀。
2. **在线/本地打开新工程**：官方下载或解析期间保持官方。`PollOfficialProjectForAutoImport`（UI线程）只在 `activeKind==1`、官方可见可用、非同步/导入中时观察标题。基线为空且标题为干净 `未命名 - BambuStudio` 只记基线，不导空工程；有弹窗时等；标题出现 `" - BambuStudio"` 空加载态或设置窗时重置。去前导 `*` 后与基线文档名不同即认为新工程；另特殊处理“干净空白首页 → `* 未命名`”（首个模型导入）。同一工程只出现脏星号**不自动抢屏**，等用户点我们工作区时再同步。标题须稳定 `1700ms` 才 `TryStartOfficialToFeature("准备")`。
3. **后台官方→增强**：见 §4.1。成功后 worker `activeKind=2`，等最多2.5s增强主窗真实可见，再 `ClickRouterTab(fm,target)`；准备页显示后才算切换完成。
4. **增强准备修改/切片**：全程增强版。官方隐藏。`Tick` 观察 `CaptureFeature` 工具栏状态；见 §4.2。
5. **切片完成**：增强版自己进入预览；`RunAuto` 导出后 `HandoffFile(path,false)` → `ImportSliceInPlace` 不设置 `activeKind=1`。日志“后台交接：官方 pid=…保持隐藏，前台继续显示功能版预览”。官方同 PID 后台载入后，`syncedOfficialTitle` 更新为 `auto_…gcode - BambuStudio`，屏幕仍是增强预览。
6. **查设备等**：切官方同名页，官方已经是刚切的版本。返回预览：标题等于 `syncedOfficialTitle`，只切显示，不重新另存/覆盖增强自己的砖砌输出。
7. **打印/发送**：显式用户意图才允许显示官方模态。见 §5。
8. **换另一个模型**：重复 2；若增强旧视图脏，进入 §6 的原生确认处理，丢弃旧隐藏视图后导入新工程。

### 3.5 显示规则的正式约束

- 同步完成只是数据事件，不得直接令 `activeKind=1`（发送动作显式转交除外）。
- 启动默认纯官方首页；只有插件版本启用时才允许增强工作区。
- 官方或增强的普通界面不能混入对方旧版本功能；增强版旧“设备/首页/登录”不展示。
- 当前用标题主体判断“新工程”是兼容启发式，不是官方 IPC 事件；若新版改标题格式，需更新 `PollOfficialProjectForAutoImport` 并回归。不要把它描述成内核级文件变更监听。

### 3.6 插件开关对状态机的作用（正式源码已实现）

`EnablePluginVersion=false` 时没有 `activeKind` 路由阶段：`StartStockOfficialOnly()` 只查找/启动 `OfficialExe` 并保留它，托盘仅留下开关与退出等基础项，不调用 `InitializeRouter/InitializeBranding`。因此不存在增强启动层/徽标、透明热区、WH_MOUSE_LL、后台 worker、诊断 watcher。开关在运行中仅持久化，当前进程保持原模式，**下次干净启动**才走对应分支；这与用户确认的正式策略一致。试用二进制尚无此逻辑，最终需分别实跑 on/off 两次启动。

## 4. 双向数据流

```
 官方原版 O，PID 常驻 ── 原生 Ctrl+Shift+S “项目另存为” ─┐
        ▲                                                  ▼
        │                                  project-sync\official_to_feature_*.3mf（纯工程）
        │                                                  │ ZIP/模型/配置校验；单实例转发到已有 E
        │                                                  ▼
        │                                      增强版 E，PID 常驻；原 E 载入工程
        │                                                  │
        │                                      用户改砖砌参数 → 切片 → E 预览
        │                                                  │ Ctrl+G “切片文件另存为”
        │                                                  ▼
        └── 同一 O PID 后台载入 ◄── auto\auto_*.gcode.3mf（含 .gcode）◄┘
           单实例 WM_COPYDATA；不关闭、不重启任何主进程
```

### 4.1 官方 → 增强：`RunOfficialToFeature(job)` / `CaptureOfficialProject`

- `TryStartOfficialToFeature(targetTab)`：`syncBusy` 防重入；刷新路由窗口；基线为空且官方干净未命名为 `未命名 - BambuStudio` 时仅设基线返回；基线非空且标题完全相等返回；否则 `syncBusy=true`，入队 `Job{Kind="tofeature",Action=targetTab,FeaturePid=routerFeaturePid}`。
- `CaptureOfficialProject(out officialTitle)`：取 `managedOfficialPid` 主窗；`ActivateWindow` 后发 `Ctrl+Shift+S`（正式版只保留键盘菜单快捷键合成 `keybd_event`，不用于鼠标点弹窗）。取快照阶段 `BeginInternalDialogSuppression(pid,35000)`，`finally EndInternalDialogSuppression(pid)`。等 PID 下目标 `#32770` 标题含“另存为/Save As”最多5.5s，重试2次；幕布可能在 `EVENT_OBJECT_SHOW` 已隐藏它，收集使用 `TopWindowsOf(pid,false)` + `GWL_STYLE WS_VISIBLE`（`Native.SelfVisible`）看控件自身可见位，不要求父窗当前可见。每次目标唯一 `official_to_feature_yyyyMMdd_HHmmss_fff[.n].3mf`，不覆盖。
- 找保存框可见子控件：`Edit` 且控件ID1001、`Button` 且ID1且启用标题含保存/save。`SendMessageTimeoutStr(WM_SETTEXT)` 写完整路径，再 `BM_CLICK`（失败用 `SendMessageTimeout`）。等待阶段 `HandleTransferDialogs("官方→功能版导出快照",false,…)`。
- **正式版已实现并验证**：WinEvent 幕布在 `EVENT_OBJECT_SHOW` 隐藏内部“项目另存为”；保存器以 `SelfVisible` 在隐藏框内取得编辑框/保存按钮句柄，`ShowWindow(dlg,0)`/`ActivateWindow(main)` 后仅向已保存句柄发 `WM_SETTEXT/BM_CLICK`。落盘等待每 **8ms** 轮询并调用 `HandleTransferDialogs` 补漏。root 最终自测观察另存窗只在数个约1ms采样中短暂形成，随后完全隐藏，快照正常落盘校验并导入。试用 `4FB51663…` 的旧日志是可见窗口行为，不用来证明新幕布。
- 文件存在、大小稳定至少350ms且对话框消失后 `ValidateProjectSnapshot`：`ZipFile.OpenRead`，必须同时有 `3D/3dmodel.model` 和 `Metadata/project_settings.config`。再等官方主窗标题去掉前导 `*` 且启用（最多5s），得到 `officialTitle`。落盘后日志曾标“[1/3]”，校验后 caller “[2/3]”；编号是叙述顺序不影响控制。
- `LoadProjectIntoFeature(featurePid,path)`：`StartForwarder(FeatureExe,path)` 是**第二个短命单实例客户端**，只投递路径后退出；不是新主进程。全程 `BeginInternalDialogSuppression(featurePid,65000)`，finally 结束；每 **8ms** 检查 feature 存活并 `HandleTransferDialogs("官方→功能版导入",true,…)`；确认 loading 后等原 PID 标题含快照 stem、不以 `*` 开头、主窗启用稳定350ms，最长60s。成功日志记录旧/新标题与已监督提示数。原目标是脏状态时旧视图被丢弃，已完成切片仍留 `auto\`；正式最终自测已通过隐藏进度窗/隐藏原生“否”确认。
- `RunOfficialToFeature` 成功后：`syncedOfficialTitle=officialTitle`；清 `latestExport/latestExportGen=-1/officialLoadedPath=null`，避免旧切片缓存误当新工程结果；`activeKind=2`；`syncBusy=false`；等增强窗口可见后点目标标签，日志“反向同步后切换到功能版…”。失败只清 busy，保持官方并记原因。

### 4.2 增强 → 官方自动：切片状态检测与导出

`CaptureFeature(featurePid)` 看可见 `wxWindowNR` 子窗，只取主窗顶部130px内、横向在右侧3/5区域；文本以“切片”且非“切片文件”者为 `SliceLabel/SliceEnabled`，其余按钮为 print 标签/区域/`PrintEnabled`。另收集展开的原生侧 popup 行作为 `Targets`（主按钮 `Kind=主按钮`，下拉项 `Kind=下拉项`，动作名属于 `Actions = {"打印单盘","打印所有盘","发送","发送所有盘"}`）。这是针对中文界面的控件文本采集，不是 GUI 截图识别。

`Tick()` 的 `Busy` 定义：工具条两按钮都存在且同时禁用。`sawBusy` 记住真实进入过忙碌；随后出现 `PrintEnabled && !SliceEnabled && IsAction(PrintLabel)` 才认为切片完成：`generation++`、清空旧 `latestExport`、入队 `auto`、`jobReady.Set()`。启动时已有旧切片不算完成跃迁，不会自动重导。仅当功能主窗可见时才采集；官方可见时 feature 被隐藏，不检测其内部。

`RunAuto`：同 generation 已导出存在则跳过；`ExportCurrentSlice(job.FeaturePid)`；成功后缓存 `latestExport/latestExportGen`。`HandoffFile(path,false)` → `ImportSliceInPlace(path,false)`。结果 `pid!=0` 日志“已由原版 pid=…在后台原地载入；屏幕继续显示功能版预览”。

### 4.3 `ExportCurrentSlice(featurePid)`：原生保存框转成自动导出

1. `DismissFeaturePopup` 关掉残留下拉 side panel；`ActivateWindow(feature main)`，必要时 `ClickRouterTab(main,"预览")` 再激活（Ctrl+G 只在预览工作区有效，动作可能从准备页发起）。
2. 正式版发 `Ctrl+G`（保留 `keybd_event` 仅作键盘菜单快捷键），进入导出全程 `BeginInternalDialogSuppression(featurePid,75000)`、finally 结束。轮询6s，每 **8ms** `HandleTransferDialogs("功能版切片导出",false,…)`；幕布/轮询可能已将目标框隐藏，所以用 `TopWindowsOf(...,false)` 和自身 `WS_VISIBLE` 找 enabled `#32770` 标题含“切片文件”或 `save sliced/save as`；官方另存与进度窗实测同样仅数个1ms采样后完全隐藏。
3. 唯一目标 `auto\auto_yyyyMMdd_HHmmss_fff[.n].gcode.3mf`。定位编辑框/保存按钮；`SendMessageTimeoutStr(WM_SETTEXT)` + `BM_CLICK`（已是直接消息，不是移动鼠标）。日志“已在保存框填入…并点击保存”。
   **正式版已实现并验证**：枚举取得原生切片保存框编辑框/保存按钮句柄后 `ShowWindow(dlg,0)` 隐藏并 `ActivateWindow(feature main)` 恢复增强前台，再向已有句柄发 `WM_SETTEXT/BM_CLICK`。最终自测确认隐藏状态下仍成功保存出合法 `.gcode.3mf`；`HandleTransferDialogs` 先收集按钮句柄，再对内部进度/确认窗 `ShowWindow(0)` 并用 `ClickControl`。
4. 最长60s等文件非空、大小连续相同≥350ms且保存框消失；`ValidateSlicedFile`：len≥500、ZIP 可读、存在非空 `.gcode` 条目；缺失 `.gcode.md5` 仅记原因仍接受。失败/超时 `LogTransferTimeout` 采样仍留弹窗与正文按钮，返回 null，不把半成品交给官方。

### 4.4 `ImportSliceInPlace(path,revealOfficial)`：同一官方 PID 接手

- `ValidateSlicedFile` 再校验；`sliceImportInFlight=true` 抑制反向自动 watcher。取 `managedOfficialPid`；仅官方意外不在时 `LaunchOfficialDaemon` 启动常驻并等主窗，正常流程不重启。
- `revealOfficial=false`：不设置 `activeKind`，保持增强版预览。`true`（用户点打印而缓存尚未载入）才 `activeKind=1` 并等待180ms。
- `StartForwarder(OfficialExe,path)` 第二客户端投递文件路径，官方因 `single_instance=true` 收 `WM_COPYDATA`；sender 退出不是主进程退出。
- 导入全程 `BeginInternalDialogSuppression(pid,65000)`，finally 结束；最长60s每 **8ms** 轮询：官方存活、`HandleTransferDialogs("功能版→官方版导入",true,…)`（隐藏载入进度等内部窗）、主窗启用、标题含导出 stem（`Path.GetFileNameWithoutExtension("auto_x.gcode.3mf")=="auto_x.gcode"`）、不以 `*` 开头、连续420ms。成功记 before/after 标题、`syncedOfficialTitle=title`、`officialLoadedPath=path`、`managedOfficialPid=pid`，日志“进程未重启”及“后台完成/官方预览可见”。失败 `LogTransferTimeout`，返回0。`finally` 清 `sliceImportInFlight` 并撤销幕布。
- 实测该调用使隐藏的官方 PID `20640` 从 `official_to_feature_…` 变 `auto_20261224_131541_319.gcode - BambuStudio`，前台一直是 feature PID `21464`，统计同步，无重启。独立可行性阶段也验证了官方 UI 原生预览与发送窗可用。

## 5. 用户动作、官方发送与返回值

`WH_MOUSE_LL` 只对增强版的主按钮/展开下拉行命中坐标且前台是 feature 主窗或 side popup 时吞掉 down/up，入队 `Job{Kind="action",Action=…,FeaturePid=…}`；不碰官方普通输入。`RunAction`：

1. `DismissFeaturePopup` 关残留菜单。
2. 缓存 `latestExport` 存在则复用；否则 `ExportCurrentSlice` 并缓存。
3. 官方 pid 不存在、已退出、`officialLoadedPath != path` 或找不到主窗 → `HandoffFile(path)` 默认 `revealOfficial=true` 原地导入；否则复用已载入的原版 PID。
4. `InvokeOfficialAction(pid,action)`：先 `activeKind=1`；`EnsureOfficialPreviewForAction` 若官方原在设备/首页等，等主窗可见后 `CaptureOfficial` 无可用打印工具条则 `ClickRouterTab(main,"预览")`；`WaitOfficialInteractive` 最多10s（清扫启动提示、主窗可见启用、有 enabled 打印动作、健康450ms）。`CaptureOfficial` 以顶部右侧 `wxWindowNR` 识别动作按钮并找紧邻下拉箭头；标签不同时打开官方下拉、`FindOfficialRow` 找目标行、`WaitOfficialLabel` 确认；最后点官方同名主按钮并 `WaitOfficialDialog` 等非主顶层窗或 `main-disabled`。官方最终“发送”从不被套壳点击，自动脚本只点到打开官方确认框为止。
5. 成功后 `MonitorOfficialActionView`：每180ms看官方可见 enabled `#32770`，首次日志列标题不改写发送窗；等模态消失且主窗重新启用稳定520ms。若官方仍在普通预览（`CaptureOfficial.HasPrint && PrintEnabled`）→ 判定用户取消/关闭（未提交），`activeKind=2` 返回增强预览；否则官方可能已确认发送、进入任务/设备进度，保持官方可见。上限15分钟，`stopping` 可退出。自测关闭 `发送打印任务` 后约半秒日志“取消/关闭，未提交→自动返回功能版预览”。
6. 失败则记录原因并 `activeKind=2`，不把用户留在官方预览；能重试的只有 `InvokeOfficialAction` 内下拉/按钮尝试。

**正式源码现状**：已删除 `MouseClick`、`mouse_event`、`SetCursorPos/GetCursorPos` 路径。`ClickControl(h)` 对原生 `Button` 发 `BM_CLICK`，对 wxWindow 自绘控件先 `ScreenToClient` 取本控件中心，再直接 `PostMessage(h,WM_MOUSEMOVE/WM_LBUTTONDOWN/WM_LBUTTONUP)`，不移动系统光标、不注入全局鼠标。`FlowControl.ClickDialogButton` 委托 `ClickControl`；`InvokeOfficialAction` 的官方下拉箭头、行、绿色主按钮改用保存的 `ArrowHandle/row.Hwnd/PrintHandle` 调 `ClickControl`，缺句柄则安全失败；`DismissFeaturePopup` 残留时用 `ActivateWindow(main)` 重获焦点，不再点标题栏。`ActivateWindow` 用 `AttachThreadInput`。仍保留 `keybd_event` 用于 Ctrl+G、Ctrl+Shift+S、失败重试 Esc 这些**键盘菜单快捷键**，不用于点击弹窗；若未来要求完全无合成键盘，再改用菜单/命令ID或UIA。以上为正式源码已实现、待最终 binary 逐项回归的结论。

## 6. 弹窗与失败保护

`FlowControl.cs` 是弹窗监督中心。`TransferDialog` 保存 HWND、标题、Static 正文、Button/wxWindow 子控件文本。`CollectTransferDialogs(pid)` 只取该 PID 可见 enabled `#32770`，排除 `IsNagTitle` 已知更新提示、发送类对话框、原生“另存为/Save As”路径选择器（由各自专门的填写器处理）。`HandleTransferDialogs(pid,phase,discardDirty,answered)`：

- **WinEvent 幕布（正式版已验证）**：`Start` 启用增强模式时 `InitializeDialogCurtain()` 调 `SetWinEventHook(EVENT_OBJECT_SHOW=0x8002, OUTOFCONTEXT|SKIPOWNPROCESS)`，回调 `DialogCurtainCallback` 只处理 `idObject==0`、PID 等于 `dialogGuardPid`、在 `dialogGuardUntilTicks` 有效期内、class `#32770` 的窗口，立即 `ShowWindow(hwnd,0)`。四个交接阶段在 worker 中 `BeginInternalDialogSuppression(pid,时长)` / finally `EndInternalDialogSuppression(pid)`：官方快照35000ms、功能版导入65000ms、功能版导出75000ms、官方切片导入65000ms。结束后不长期拦截该 PID，发送窗等用户交互不会进入幕布。`CollectTransferDialogs` 改为 `TopWindowsOf(pid,false)` + `Native.SelfVisible`（读 `GWL_STYLE WS_VISIBLE`），因此即使幕布已隐藏父/对话窗，仍能枚举按钮；同时跳过停止的 wx 资源模板 `Import SLA archive`、`BambuStudio - 设置/Preferences`，只取 enabled `#32770` 且标题非空并过滤发送/nag/路径选择。
- `answered HashSet<IntPtr>` 每个窗口只处理一次，避免轮询日志风暴和重复点击；终自测中幕布+轮询使官方另存、载入进度等内部窗只在数个约1ms的轮询采样短暂出现，之后完全隐藏，文件仍正确生成/读取。
- 标题含“载入中/Loading”或正文载入且仅取消按钮：识别为读取进度，只记一次、`ShowWindow(d.Handle,0)` 隐藏内部进度窗、不点取消、继续有界等待。最终正式自测已确认官方后台导入和功能版导入的隐藏进度窗正常结束。
- `savePrompt`（`Bambu Studio - 保存/Save` 或标题含保存且正文含未保存）且 `discardDirty`：先 `ShowWindow(d.Handle,0)` 隐藏，再按顺序匹配 `否/不保存/No/Don't Save/Discard`；`ClickDialogButton→ClickControl` 原生 Button 用 `BM_CLICK`、自绘 `wxWindow` 用定向鼠标消息。日志含窗口标题、正文、所选按钮。最终正式自测：隐藏的原生脏保存提示仍能被定向消息选择否，旧增强 PID 正常载入官方新工程，无循环/无鼠标脚本。
- 导入/导出阶段普通确认 `继续/确定/确认/是/OK/Yes/Continue` 可程序化确认，用于兼容性告知；按钮文本先去 `&`。涉及“覆盖”的弹窗不自动确认，交回用户；未知弹窗只记录 `DescribeDialogs` 一次，不自动关闭。发送窗 `IsSendOwnedDialog` 永不进入自动确认。
- `LogTransferTimeout` 记录 phase、pid、当前主窗标题、仍存在的弹窗正文/按钮；所有读循环都有自己的毫秒上限（6000/25000/60000/10000/900000等），不无限占用 worker。

其它弹窗：`SweepOfficialNags` 仅 `WM_CLOSE` 标题含“新版本的Bambu/配置更新/New version/Configuration update”的提示，由 UI timer 对两个 PID 扫，关闭晚到提示。`DismissFeaturePopup` 对 side `wxWindowNR panel` 发 `WM_CLOSE`，残留时用 `ActivateWindow(main)` 重获焦点而不是点标题栏。强制终止带未保存修改的功能版后重启，实测出现 `Bambu Studio - 恢复`（wxWindow 按钮“恢复/取消”）；正式版在 `RouterTick` 每次调用 `DismissFeatureStartupRecovery(featurePid)`：匹配 `Bambu Studio - 恢复/Recover/Recovery` 的 `#32770`，先枚举并保存可见 Button/wxWindow 按钮句柄，按文本找 `取消/Cancel`，再 `ShowWindow(h,0)` 隐藏并对已保存句柄 `ClickControl` 程序化选择，丢弃不可靠的未保存自动恢复草稿，不阻塞官方首页。**正式最终自测已通过恢复提示隐藏并取消**；试用时该提示是人工取消清掉的，历史记录不混淆。

**正式版验证结论**：内部另存/切片保存框由 WinEvent 幕布在显示事件立即隐藏并辅以8ms补漏，进度/确认/恢复提示也隐藏并用定向消息处理；`ExportCurrentSlice/CaptureOfficialProject` 隐藏后重新激活前台。实测官方另存窗仅数个1ms采样后完全隐藏，进度窗同理；隐藏控件消息仍成功保存/取消。发送窗仍由 `MonitorOfficialActionView` 保持可见且永不自动确认；覆盖类提示不自动确认，未知提示记录一次并受超时保护，不隐藏也不乱点。

## 7. 身份说明与启动层

`Branding.cs`：`ReadFeatureVersion` 从 `FeatureExe` 的 `FileVersionInfo` 取四位，当前为 `02.09.02.62`；失败回退同值。`FeatureRegistry.EnabledNames()` 拼 `PluginBadge = "【已启用 Brick Bite 插件】"`。原版窗口永不被套壳改名。

- **正式源码已实现 `StartupOverlay`**（试用 binary `4FB51663…` 则是旧9秒顶栏）：`InitializeBranding` 创建并 `Show()` 一个640×308、屏幕工作区居中的 TopMost 叠层，深绿背景、左侧绿色强调条；标题 `Brick Bite`，副标题 `增强工作区 · 已启用 Brick Bite 插件`，版本区列增强版 `Bambu Studio 02.09.02.62 + 插件名` 与官方主程序 `02.09.02.65（原版保持不变）`，状态 `正在启动官方原版与增强工作区…`，页脚“原版负责常规功能、设备与最终发送 · 增强版只提供砖砌准备/预览”。窗口 `WS_EX_NOACTIVATE|WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW`、`ShowWithoutActivation`，鼠标穿透不抢前台、不进任务栏。它从 `Start` 的 `InitializeBranding` 起叠在原版启动层上；内部 Timer 45秒绝对上限自动关闭，不阻塞后台初始化。`UpdateStartupNotice` 等 `routerEverSwitched` 后 `SetStatus("启动完成 · 已进入官方原版首页")`，2.6秒后 Dispose/隐藏；若两界面一直未就绪则到45秒上限记日志关闭。开关关闭时 `InitializeBranding` 不被调用，纯官方无此叠层。正式构建尚需最终实跑确认叠层 z-order/关闭时机及关闭模式。
- `enhancedBadge` 仍为430×26的 `ClickThroughNotice` 深绿条，显示 `Bambu Studio 02.09.02.62【已启用 Brick Bite 插件】`，仅增强前台时出现在其窗口顶部；试用已验证清晰，正式源码保留。日志同时写 `DescribeEnabled` 的功能 ID、摘要、输出类型。
- `MaintainEnhancedIdentity` 每 tick：增强 feature 主窗标题不含 badge 时 `SetWindowTextW(title+" "+EnhancedVersion+PluginBadge)`；若 Bambu 改工程名会再次补。`enhancedBadge` 是430×26深绿小条，仅当 `activeKind==2`、feature 可见且前台时显示在增强窗口顶部中央；切官方即隐藏。即使原生标题因长工程名截断，窗口内徽标仍可辨认。官方无 badge/后缀。
- 显示规则总结：增强启动层仅开关开启时叠官方上方，就绪显示完成后关闭回官方首页；固定版本徽标只在增强窗口，原版窗口始终无标识；开关关闭只有纯官方启动，无增强叠层/徽标。

## 8. 文件、运行目录与状态

套壳 `baseDir=AppDomain.CurrentDomain.BaseDirectory`：

| 路径 | 内容 | 现状 |
|---|---|---|
| `brickbite_shell.log` | 带毫秒、线程号的 UTF-8无BOM追加日志 | 主要排障证据；目前无自动轮转 |
| `auto\auto_<时间>.gcode.3mf` | 增强版 Ctrl+G 输出的切片；官方原地载入同一文件 | 唯一命名不覆盖；当前不自动清理 |
| `project-sync\official_to_feature_<时间>.3mf` | 官方原生项目另存快照；纯工程无 `.gcode` 预期 | 唯一命名；当前不自动清理，应正式加保留策略 |
| `BrickBite.Shell.ini` | 路径等本机配置 | 必需视部署；模板另存 `.example` |
| `%APPDATA%\BambuStudio\BambuStudio.conf` | 官方用户配置 | 仅备份后改 `app.single_instance` + MD5 |
| `%APPDATA%\BambuStudioInternal\BambuStudio.conf` | 增强用户配置 | 同上；不混用两套配置 |
| `%APPDATA%\BambuStudio\plugins` | 官方联网插件 | 必须存在且 Authenticode Valid；恢复/安装归部署，不是运行时下载 |

内存状态（均只在当前 Shell 生命周期有效）：`generation/latestExport/latestExportGen/officialLoadedPath` 用于切片缓存；`managedOfficialPid` 托管官方；`syncedOfficialTitle` 文档基线；`autoWatchedOfficialTitle/autoWatchedSince` 标题稳定计时；`syncBusy/sliceImportInFlight` 防重入与抑制自触发；`paused/sawBusy` 检测控制；`routerShownKind/routerEverSwitched/routerLastState` 路由。Shell 重启内存缓存清空，但文件仍在磁盘。

## 9. 安全边界与失败处理

- 不改、不重签官方 EXE/DLL；不让未签名增强版执行登录、云端发送、打印或摄像头。Windows Authenticode 仍由原版自身校验。回滚的插件 DLL 只用于本地增强准备/预览和切片。
- 套壳不点官方最终“发送”，只点官方打开动作。真正提交打印必须由人确认。开发早期独立可行性实验确实由官方发送过一块测试切片并立即在官方设备页取消（任务已取消，温度目标归零）；后续套壳验收只到官方发送窗再关闭，没有新增实体打印。
- 数据取舍：官方换工程是数据源，脏增强视图的未保存改动自动选否丢弃；已切好的导出留在 `auto\`。正式版可增加草稿备份/提示，但必须明确告知，不得假称“只是切窗草稿还在”。
- 失败：找不到主窗/进程退出/保存超时/文件校验失败/未知弹窗都写日志并返回 false/null/0；调用者保持最近正常可见界面或返回增强；不把未校验文件交给官方。若官方崩溃，仅 `LaunchOfficialDaemon` 异常恢复会启新 PID，正常链路 PID 不变。
- 资源边界：单 worker 串行，modals监视最长15分钟；若用户一直不关发送窗属于有意等待，不是死锁；`stopping` 可退出。多个用户自启官方实例只会选配置 exe 路径第一个；正式安装器应防重复和明确归属。
- 证书/时钟：实测官方 WebView 打开 `makerworld.com.cn` 遇 `NET::ERR_CERTIFICATE_TRANSPARENCY_REQUIRED`；证书 Google Trust Services WE6（notBefore `2026-12-24 04:36 UTC`、notAfter `2027-02-22 03:35 UTC`，以实际导出的 DER 为准），嵌入 SCT 时间 `05:36 UTC` 比当时系统时钟快约14分钟；Python TLS 校验与证书本身正常（curl 经本机出口 HTTP403 是应用层响应）。用户确认是系统时钟问题。套壳不得绕过证书警告；启动自检/诊断可提示校准时间。

## 10. 试行以来的经验教训

| 阶段 | 做法 | 结果/教训 |
|---|---|---|
| v1.3.2 回滚 | 发布 v1.3.3 后载荷缺插件功能；从 `.bbbak` 回滚 DLL 到 hash `25733cc8…` | 先确认增强二进制真实可用；版本号不等于功能存在 |
| v1.4 单向套壳 | 双进程但只做 show/hide + 增强 Ctrl+G 后**关闭旧官方、启动新官方 PID** 导入切片 | 红字兼容需匹配 P2S/PETG；虽打通发送，但官方在线/工程从未同步回增强，用户实测直接指出“并不同步”；标签是假的同步 |
| v1.5 双 PID 同步 | 官方原生另存纯 3MF → 单实例导入增强；增强切片 → 单实例导入同官方 PID | 真正双向工程数据；保留官方原进程；新增首页归属原版；修复缓存复发 dropdown 残留、router activeKind 不主动展示、官方停设备页等 |
| v1.6 流程修订试用 | 启动显示官方首页；新工程自动反向同步；切片后台交接不抢屏；官方模态取消返回增强；版本徽标/启动说明；统一弹窗监督；功能注册表 | 试用 `4FB51663…` 自测通过流程；发现启动说明早于界面就绪、标题过长原生截断→改为就绪后显示+窗内常驻徽标；wx 自绘“否”不是 Button；强制杀进程留下“恢复”提示需正式处理 |
| 正式编码增量（16:04–16:10 work 快照） | 根据体验反馈与正式要求：全局 `EnablePluginVersion` +托盘勾选下次生效、纯官方启动；`StartupOverlay` 真启动层；内部弹窗 `ShowWindow(0)` 隐藏；`ClickControl`/`AttachThreadInput` 取代全局鼠标；进度窗、异常恢复提示识别 | 已写入 work 源码；最终 binary 回归、repo 同步、开关 on/off、隐藏控件是否仍能点击/保存、启动层视觉须以 root 最终测试为准，不能拿试用旧证据冒充 |

最核心的架构教训：**可见性切换与数据同步必须解耦**。窗口同步不是数据同步；数据同步完成也不是切换窗口的理由。只有用户上下文与明确的里程碑才决定显示哪个版本，真正签名程序始终在背后工作。

## 11. 当前正式缺口清单（交接给正式编码）

1. **开关状态**：最新正式源码已实现全局 `EnablePluginVersion`（§2.3/§3.6）；试用构建 `4FB51663…` 及更早 binary 没有该开关。分功能独立启停仍未实现。
2. **后台弹窗隐藏已实现于最新源码**：`FlowControl` 对进度、保存确认、普通继续确认先 `ShowWindow(h,0)`，原生保存框在 `ExportCurrentSlice/CaptureOfficialProject` 也先隐藏；试用 binary 的实测日志是旧可见窗口行为，最终 binary 必须重跑验证控件消息在隐藏框仍生效。
3. **全局鼠标脚本已移除于最新源码**：`MouseClick/mouse_event/SetCursorPos/GetCursorPos` 声明与调用已删除；`ClickControl` 用 `BM_CLICK` 或向控件定向 `PostMessage(WM_MOUSEMOVE/DOWN/UP)`；窗口前置用 `AttachThreadInput`。仍保留 `keybd_event` **仅**用于已确认的原生快捷键 Ctrl+G、Ctrl+Shift+S、重试 Esc，不用于点击弹窗；若要求连合成键盘也零使用，需再替换为菜单命令/UIA。
4. **品牌启动层已实现于最新源码**：`StartupOverlay` 640×308 居中叠原版上方，45秒绝对上限，两界面就绪显示“启动完成”2.6秒后关闭；试用 binary 只有旧9秒顶栏。最终实跑/截图/开关关闭路径待 root 回归。
5. **通用安装/升级未完成**：路径与开关 INI 可配；官方联网插件部署、配置首次生成、版本校验、自动更新后的重回归、发布签名等仍需正式安装器。
6. **本地化与版本耦合**：动作标签中文硬编码、窗口类/标题启发式、文件版本号动态读取但官方目标版本文案目前多处写死 `02.09.02.65`；升级需统一配置化。详见 `OFFICIAL_UPGRADES.md`。
7. **清理/长期运行**：`auto\`、`project-sync\` 无保留上限；日志无轮转；未见多用户并发/长时间测试。旧 `CloseManagedOfficial/WaitOfficialReady` 等 v1.4 残留方法仍在源码但新流程不调用，正式版应移除避免误用。
