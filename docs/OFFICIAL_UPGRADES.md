# 跟随官方 Bambu Studio 升级：适配步骤、风险与回归矩阵

> **v1.7.0 实践更新**：Brick Bite 已从回滚 `.62` DLL 升级为官方稳定源码 `v02.09.02.65` 的实际重编译增强版。可在新源码树 `git apply --check/apply` 后使用本机 VS2022BuildTools：CMake `-G "Visual Studio 17 2022" -A x64 -DCMAKE_PREFIX_PATH=.../bambu_deps/usr/local -DBBL_RELEASE_TO_PUBLIC=1 -DSLIC3R_MSVC_PDB=OFF -DSLIC3R_BUILD_TESTS=OFF` 配置，再 MSBuild Release `/p:CL_MPCount=4..5`（本机约68分钟，内存低时1–2路；中断后先确认已有有效 `.lib` 与对象并留有足够清理/重编时间）。安装时 `cmake --install` 可能使用缓存 `CMAKE_INSTALL_PREFIX`，应先核对不要误写系统安装目录或先配置隔离prefix。新 `BambuStudio.dll` 为本地未签名，官方签名宿主保持原样。实际回归用同配方三份真实 G-code 对照 `brick_wall_mode=none/half/wide` 与内墙线宽，证据 `release_evidence_v1.7.0`；不能只凭版本号或 UI label 宣称算法生效。正文旧的“仅可回滚 .62”限制已被本轮取代。


> 维护手册。本文实测证据以 v1.6流程试用构建 `4FB51663…` 为基线，同时纳入 brickbite-dual/src 截至 16:10 的正式编码增量（全局 `EnablePluginVersion`、`StartupOverlay`、隐藏内部弹窗、`ClickControl` 定向控件消息、`DismissFeatureStartupRecovery` 已写入源码；最终构建回归/仓库同步/发布由 root 后续完成）。通用安装器仍未完成。官方升级的目标是让**签名官方继续当宿主**、增强版继续只承担砖砌准备/预览；绝不把补丁 DLL 直接覆盖进新官方目录来“升级”。

## 1. 当前锁定的版本与证据

| 项 | 当前测试值 | 检查方法 |
|---|---|---|
| 官方主程序 | `E:\bambu-official-2.9.2.65\bambu-studio.exe`，文件版本 `02.09.02.65`（FileVersion MS `0x00020009`、LS `0x00020041`） | `[Diagnostics.FileVersionInfo]::GetVersionInfo(path).FileVersion`；PowerShell 四位格式化见 `Branding.ReadFeatureVersion` |
| 官方 DLL | 同目录 `BambuStudio.dll`，已核对 Authenticode `Valid`；先前记录 SHA-256 前缀 `9f918a94…` | `Get-AuthenticodeSignature`、`Get-FileHash` |
| 增强版 | `E:\bambu-test\feature-install\bambu-studio.exe`，文件版本 `02.09.02.62`，回滚的 v1.3.2 旧改装 `BambuStudio.dll` SHA-256 前缀 `25733cc8…` | 同上；不要与缺功能的 v1.3.3 `556de34e…` 混淆；`.brickbite-ours` 是新 DLL 备份 |
| 联网插件 | `%APPDATA%\BambuStudio\plugins\bambu_networking.dll` 等 7 个；从本机既有官方签名的内部插件副本恢复，`bambu_networking.dll` 26,134,048B，版本标记 `.brickbite_netplugin.json` 为 API 源 `02.09.02.50`，Authenticode `Valid`（Shanghai Lunkuo Technology） | 文件存在、签名、官方首页已登录且设备/发送窗可用 |
| 配置格式 | JSON `indent=4` CRLF + `\r\n# MD5 checksum <UPPERHEX>\r\n`；公开 profile `BambuStudio`，内部 `BambuStudioInternal` | 读取用 `json.JSONDecoder.raw_decode` 容忍校验尾；不要当普通整文件 JSON |
| 运行系统/区域 | Windows x64；`app.region=China`、`app.iot_environment="3"`、`app.language=zh_CN`、`app.enable_webview_devtools=False` | 从实际 `BambuStudio.conf` 只读核对；区域决定在线站可能为 `makerworld.com.cn` |

上表以文件版本实测为准：**官方 exe 为 `02.09.02.65`**。`Branding.EnhancedVersion` 动态从 FeatureExe 取 `02.09.02.62`；但 `InitializeBranding` 启动文案和 `StartApp/日志` 多处仍写死官方 `02.09.02.65`，升官方后必须统一改或从 `OfficialExe` 动态读取并补测试。

开发历程中还存在旧官方 `E:\BambuStudio-2.9.2-BrickBite`、`E:\bambu-official-2.9.2.62`、`E:\BambuStudio-官方` 等目录。套壳只按配置的精确 image path 认进程，不会纳管其它路径；用户若从旧快捷方式启动另一个官方，会出现多个原版窗口而看起来“又不同步”。正式安装器应替换/明确快捷方式与单实例入口。

## 2. 升级前必须理解的四条耦合

### 2.1 single_instance 与原生 `WM_COPYDATA`

双向同步不是直接改内存，而是让**已有同 PID 原生进程**载入另一侧生成的文件。前提是 `app.single_instance=true`。本机实测官方 `.65` 与增强 `.62`：

- 配置默认/false 时，直接启动带文件参数会新开进程；原 v1.4 因而每次关闭旧官方再起新 PID，被用户判为不同步。
- 上游 tag `v02.09.02.65` 的 `InstanceCheck.cpp` 支持 `--single-instance`/`--no-single-instance`；但本机官方二进制带这些参数立即退出码 `-2`。最后有效办法是 `ShellConfig.EnsureSingleInstanceProfiles()` 只改 profile 配置并重算 MD5。
- `StartForwarder` 启动第二客户端，给同一 exe 传文件路径；客户端通过 `WM_COPYDATA(dwData=1)` 把 C 转义命令行发给同版本 hash 主窗后退出；接收方 `EVT_LOAD_MODEL_OTHER_INSTANCE` 载入。主进程 PID 从未变（实测官方 `16728`/`20640`、增强 `12964`/`21464`）。
- 增强版上游较旧，但本机同样接受 `app.single_instance=true`；不要因为 `.65` 行为变化就认为旧增强会一样。升级后先分别验证两个二进制都真正转交而不是起新 PID。

**升级风险**：新版可能改键名、默认值、配置布局、命令行开关或锁文件/实例 hash 行为。`EnsureProfile` 当前用正则找任意 `"single_instance": false/true` 或向 `"app": {` 插键，假设字段仍在顶层 `app` 且 MD5 规则没变。升级后必须看启动日志“已启用”并看实际 PID 数；若校验尾/缩进规范变了，正式实现应改结构化解析，不能用错 MD5 覆盖用户配置。

配置备份：`BambuStudio.conf.brickbite-before-single-instance.bak` 仅在首次写入保留；另在 `release_evidence_v1.5.0-dual-sync-preview.1` 有改动前两份配置备份。官方运行时可能回写配置；应在官方关闭时检查/修改，首次没有配置时先正常启动一次再重启套壳。

### 2.2 官方联网插件与证书环境

官方在线模型依赖公开 profile 的 `plugins`。本机测试期间该目录曾缺失，官方虽然首页能看到缓存卡片，但设备/发送窗一度空白“无打印机”、点在线卡片报错。恢复 **Authenticode Valid** 的 `agora_rtc_sdk.dll`、`BambuSource.dll`、`bambu_networking.dll`、`libagora-ffmpeg.dll`、`libagora-soundtouch.dll`、`libaosl.dll`、`live555.dll` 到 `%APPDATA%\BambuStudio\plugins` 后官方恢复登录、设备绑定与正确发送窗。内部 `%APPDATA%\BambuStudioInternal\plugins` 有对应 `.brickbite.bak` 旧备份；不是所有机器都相同，正式安装器应带官方来源且有版本的插件部署/修复。

不要把旧版官方或无关插件 DLL 随意塞进新版公开目录；也不要 patch 官方签名。升级时应保留官方自己的插件更新，记录版本/来源/签名。官方内部 `.50` 插件曾被 `.65` 成功加载，但这不是长期兼容保证。

**网络与时钟**：实际点击 `makerworld.com.cn` 在线卡片出现 `NET::ERR_CERTIFICATE_TRANSPARENCY_REQUIRED`（“你的连接不是专用连接”）。导出实际 DER 检查： issuer Google Trust Services `WE6`，notBefore `2026-12-24 04:36 UTC`、notAfter `2027-02-22 03:35 UTC`，嵌入两张 SCT，时间约 `2026-12-24 05:36 UTC`；当时本机时钟早约14分钟，Python/openssl TLS 证书链验证成功（curl 经本机出口 HTTP403，不等价于证书无效）。用户已确认是电脑时钟问题。升级/联网验收前先查 `w32tm /query /status`、系统日期时区；套壳与测试脚本不得点“隐藏高级内容/继续访问”绕过警告。修正在操作系统层完成，之后重新实测真实在线模型下载→增强准备，而不是用本地 STL 代替还宣称在线已过。

### 2.3 GUI 自动化依赖（最易碎的升级面）

当前实现依赖下列中文界面/类名契约；新版任何一项变化都可能让探测超时或卡住：

| 依赖 | 使用处 | 升级检查/替代方向 |
|---|---|---|
| 主窗 class `wxWindowNR`、标题含 `BambuStudio`、排除更新提示 | `FindMainWindow`、标题基线/同步 | 用更稳定进程主窗引用/可访问标识；至少实测真实新标题 |
| 工具栏子窗 `wxWindowNR` 文本 `切片单盘/打印单盘` 等，位于顶部130px、右侧3/5 | `CaptureFeature/CaptureOfficial` | 换 UIA AutomationId/命令ID/菜单命令；不能只靠固定像素 |
| `Actions` 四动作精确中文 `打印单盘/打印所有盘/发送/发送所有盘` | `IsAction`、action转交、`FindOfficialRow` | 本地化表或命令ID；英文/其它语言当前未验收 |
| 子标签 class `wxWindow` 文本“准备/预览/设备/项目/校准/耗材管理” | `FindRouterTab` | UIA/控件ID；标签重命名或新增需同步路由 |
| 首页为无文本图标窗、左上尺寸/位置启发式 | `FindRouterTab("首页")` | 更稳标识；窗口DPI/缩放要测 |
| `Ctrl+G` 功能版“切片文件另存为”，`Ctrl+Shift+S` 官方“项目另存为” | `ExportCurrentSlice/CaptureOfficialProject` | 仍用 `keybd_event` 触发这两个键盘菜单快捷键（不是鼠标点击弹窗）；弹窗出现后先 `ShowWindow(0)` 隐藏，控件由定向消息驱动。新版若改快捷键会超时，可换菜单命令/UIA |
| 保存框 `Edit` id1001、`Button` id1 文本保存；WM_SETTEXT/BM_CLICK | 两方向保存 | 已是直接消息；UIA SaveDialog 可作替代；隐藏框上行为需正式实测 |
| 确认窗标题 `Bambu Studio - 保存/Save`，正文“当前项目包含未保存的修改”，按钮包括 wxWindow `否/是/取消` | `HandleTransferDialogs` | 自绘按钮不是 Button；正式换定向消息/UIA，不能靠物理鼠标 |
| 载入进度窗标题“载入中...”，正文“载入文件中: …”，按钮取消 | `HandleTransferDialogs` | 新版文案/延迟变化需记录；只观察不取消 |
| 发送窗 `#32770` 标题 `发送打印任务` 或 `发送到打印机存储` | `IsSendOwnedDialog`/`MonitorOfficialActionView` | 新标题可能漏过滤；发送类永远不自动点，未知需安全暂停 |
| 官方打印 popup class `wxWindowNR` 文本 `panel` 紧邻打印按钮，子窗文本为动作 | `FindOfficialRow`/`DismissFeaturePopup` | 布局/自绘变化会破坏；正式用UIA或菜单命令 |
| 恢复提示 `Bambu Studio - 恢复`（强制杀脏进程后出现） | 最新正式源码 `DismissFeatureStartupRecovery`：隐藏并程序化取消，不恢复旧草稿 | 正式增量待最终构建实跑；若新版改标题/按钮文案需更新；旧试用时是人工取消 |

升级后若还有英文/多语言或其他缩放，不要直接假定中文标签存在。正式实现应把界面契约集中、尽量改用控件ID/UIA；若继续兼容文本，至少针对目标语言做矩阵。

### 2.4 3MF/工程与插件二进制兼容

官方→增强拿到的是新版官方自己保存的**纯项目 `.3mf`**（当前 `.65` 实测约84KB塔工程，ZIP 必需 `3D/3dmodel.model` 与 `Metadata/project_settings.config`）。增强→官方是旧增强生成的**切片 `.gcode.3mf`**（实测322–357KB，含 `.gcode`；元数据 `printer_model=Bambu Lab P2S`、`printer_variant=0.2`、`nozzle_diameter=['0.2']`、`filament_type=['PETG']`、`print_settings_id=0.10mm Standard @BBL P2S 0.2 nozzle`、`brick_wall_mode=half`、`brick_wall_keep_outer=1`、`brick_wall_keep_layers=1`）。校验器当前只检查结构非空/ZIP/关键3DMF条目，不是完整 schema 或语义兼容验证。

官方升级可能改：
- 3MF `model_settings.config` 字段、对象/多盘/装配表达、耗材映射、工艺 preset ID；旧 `.62` 增强载入 `.65` 项目可能丢设置、报格式警告或直接拒绝。本次 `.65`→`.62` 的塔工程实测能载入且 P2S/Generic PETG/0.10 Standard 保留，但不代表未来版本。
- 旧增强生成的 gcode.3MF 可能被新官方以配置不匹配/红字拒绝。必须核对新官方发送窗实际显示机型 3DP-22E-043、P2S 0.2mm、PETG A1、绿色按钮可用；不能只看到预览图就算兼容。
- 机器配置/喷嘴/耗材预设：早期 PLA/A1 切片在 P2S 官方发送窗红字不可用；正式验收用真实 **Bambu Lab P2S、喷嘴0.2、Generic PETG、Textured PEI Plate** 匹配配置。不同机器需另建矩阵。
- `.gcode.md5` 缺失当前仅警告仍接受；正式应决定是否严格，以免接受不完整结果。
- 不要试图把回滚的插件 DLL 替换到新官方 `BambuStudio.dll`。增强版是固定在旧原生上的独立未签名构建；官方升级是换 `OfficialExe`/目录，不是升级增强基线。若将来要把砖砌插件移植到新版，应单独立项重新构建、签名边界与架构回归，不混同本升级流程。

## 3. 推荐升级流程（逐版本隔离）

1. **冻结与备份**：记录当前可用官方版本目录/hash/签名、增强目录/DLL hash、套壳 exe hash、两个 INI/配置（只备份不打印密钥）、已通过回归版本号。保留稳定发布和安装产物，确保可回滚。
2. **获取官方安装包**：从官方渠道取得完整新版本，安装/解压到独立 ASCII 目录（例 `E:\bambu-official-2.9.2.XX`）；不要覆盖运行中目录。核对 PE 文件版本与 Authenticode `Valid`，若签名无效停止，不降低校验。
3. **先单独验收原版**：在套壳未启动/只做原版的时候启动新官方，完成配置迁移/登录/插件安装；确认官方首页在线模型真实加载（先解决系统时钟/可信证书/网络，不绕过警告），设备绑定与真实发送窗正确。记录新 profile 是否仍 `BambuStudio`。
4. **检查 single_instance**：关闭官方，核对配置中 `app.single_instance=true` 且 MD5 尾合法；备份原文件。若结构变了先修 `ShellConfig`，不要带旧校验写回。启动后验证同 exe 第二客户端转发不新增主 PID。
5. **部署/恢复官方联网插件**：确保新版官方需要的签名插件完整；升级可能替换/清除 `%APPDATA%\BambuStudio\plugins`。记录来源与 hash，不混用内部改签 DLL。检查 `.NET WebView2` 运行时/系统时间证书。
6. **更新配置**：`BrickBite.Shell.ini` 的 `OfficialExe` 改新目录；`FeatureExe` 暂保持已验证旧增强。INI `BambuStudio.Shell` 的默认/日志/品牌里的 `02.09.02.65` 版本文案与 `Branding` 的官方目标描述统一为动态或新值；确认运行目录纯 ASCII。发布默认路径、INI 示例和安装器一并更新。
7. **不改变安全边界做首轮冒烟**：只以原版启动；验证官方标题无增强后缀/徽标；增强后台启动不显示；不要一开始就点真实打印。查看日志配置来源与实际 PID。
8. **跑下面的回归矩阵**，特别自动反向同步、切片后台交接、发送取消返回、四种动作和失败路径。每项保留日志/截图/样本；若失败先确定是官方UI契约变了、旧增强打不开新3MF、还是配置/网络问题，别用重启掩盖。
9. **版本锁定与发布**：记录“官方版本 ↔ 增强版本 ↔ Shell版本 ↔ 测试日期/机器/配置”兼容表；只在用户确认体验和正式回归通过后提交源码/发布。发布资产含 hash/回滚说明；失败版本标过时，不顶替稳定 latest。
10. **回滚**：INI 指向旧官方目录、恢复配置备份、换回旧 Shell exe/增强目录；确认旧官方仍签名有效。若新官方已迁移用户配置导致旧版不兼容，必须从备份恢复，不覆盖新数据；先试退出所有实例。

## 4. 升级回归矩阵

标记：`[已有实测]` 为 v1.6 试用构建已做；`[正式源码已实现，待最终回归]` 为 root 随后写入 work 的增量，不能冒充试用日志已证明；`[仍需实现]` 是未落地或未证实。每次官方/Shell 正式改动均须重跑。证据建议日志关键行+窗口截图+PID记录+导出文件校验。

| ID | 场景 | 预期/通过标准 | 当前状态 |
|---|---|---|---|
| U01 | 新官方签名/文件版本/路径来源 | exe、官方DLL Authenticode Valid；日志 `OfficialExe=…（来源：配置文件）`；PID path匹配 | [已有实测 .65]；每次升级重跑 |
| U02 | 启动默认与层叠说明 | 默认官方首页；增强后台不显示；正式品牌启动层640×308居中叠官方上、明确已启用插件/两版本；就绪显示完成2.6s关闭，45s绝对上限；原版标题不被加后缀 | 官方首页[已有实测]；旧9秒顶栏[试用已实测]；`StartupOverlay`正式源码已实现，待最终实跑/截图 |
| U03 | 增强标识 | 进入准备/预览才出现窗内绿色徽标 `Bambu Studio 02.09.02.62【已启用 Brick Bite 插件】`，切官方隐藏；长文件名仍可辨认 | [已有实测]；官方版本升级后动态值要核 |
| U04 | single_instance 自动配置 | 两 profile true、MD5可被应用接受、备份存在；第二客户端退出但主 PID 不变 | [已有实测]；新官方改格式必须重验 |
| U05 | 官方打开全新模型→自动同步 | 官方加载稳定约1.7s触发另存快照；纯工程校验通过；同一增强 PID 载入同模型/打印机/耗材；自动显示增强准备 | [已有实测 tower.stl/本地转发]；真实在线下载受时钟证书阻挡[必须补测] |
| U06 | 原版仅改当前工程脏星号 | 不自动抢屏；用户点增强准备/预览时才同步最新修改；无变化只切显示不另存 | [已有 v1.6 标题规则/无变化路径]；新官方标题格式变需重验 |
| U07 | 增强旧视图脏时接收新官方工程 | 原生保存提示出现→先隐藏→`ClickControl` 定向消息选否→旧增强 PID 载入新塔变干净；旧 `auto\` 文件仍在 | 可见提示选否[试用已有实测]；隐藏后定向消息[正式源码已实现，待最终回归] |
| U08 | 切片完成后台交接 | 真实 Busy→完成；增强预览保持前台含砖砌标识/统计；官方同 PID 后台标题变 auto_*.gcode；官方窗不抢屏 | [已有实测:7.14m/21.81g/815层/5h56m；官方同PID] |
| U09 | 导出/导入弹窗 | 原生SaveAs、载入中进度、脏保存提示识别去重；内部进度/确认/存档窗 `ShowWindow(0)`；定向消息点控件，不使用全局鼠标；仅菜单快捷键保留合成键盘；未知不盲点且超时释放 | 监督日志/有界等待[试用已有]；隐藏/定向消息[正式源码已实现，待最终回归] |
| U10 | 普通标签往返 | 增强预览→官方设备（绑定真实打印机、显示已导入结果）→官方预览→增强同名页；徽标/热区正确 | [已有实测]；每版UI控件/标签需重验 |
| U11 | 官方缓存动作转交+取消 | 增强打印按钮被拦；官方在设备页会先切预览；官方发送窗统计/机型/耗材正确；关闭取消约0.5–1s回增强预览；PIDs不变 | [已有实测主按钮，未真实提交]；四动作正式全跑[正式要求] |
| U12 | 真实发送（仅人工授权） | 用户亲自确认后官方离开预览保持可见，设备/进度由官方；增强不代为最终发送 | 自动化验收只到发送窗；真实打印仅早期独立试验即取消；生产回归默认不打印 |
| U13 | 发送四动作兼容 | 打印单盘/所有盘→官方发送打印任务；发送/所有盘→官方发送到打印机存储；窗口与文件统计相符；取消返回；不点窗内最终发送 | v1.4旧架构四项曾验；v1.6只主路径实测；新官方正式重跑四动作 |
| U14 | 插件总开关 | `EnablePluginVersion=false` 纯官方，不启增强/不钩鼠/不启同步、无徽标/叠层/热区；ON正常；环境变量>INI>默认true、非法值回退；托盘写盘且下次干净启动生效 | [正式源码已实现，待最终构建 on/off 实跑；试用4FB51663尚无开关] |
| U15 | 新算法扩展 | 新 descriptor/开关/路由不回归现有砖砌默认；新算法切片样本经官方发送窗可接收；旧样本仍可开 | 仅砖砌已实测；新算法尚无 |
| U16 | 异常与恢复 | 官方意外退出可安全恢复/不丢数据；未知弹窗/超时不崩；功能版遗留恢复提示被隐藏并程序化取消，不恢复旧自动草稿、不使增强窗永不出现 | 部分有界失败已有；`DismissFeatureStartupRecovery` 正式源码已实现，待最终构建强制脏进程场景实跑 |
| U17 | 联网/时钟 | `w32tm` 时钟正常；可信证书；真实在线模型下载并自动进增强准备；不得绕过TLS警告 | 证书警告未验证通过；等待用户校时补测 |
| U18 | 大模型/多盘/长时间 | 各等待上限够用或明确提示；无内存/句柄/日志泄漏；自动快照/日志有保留清理 | 未充分测试；[必须重跑] |
| U19 | 回滚与发布资产 | 旧官方/外壳可回退，稳定latest不被失败预发布顶替，资产hash匹配 | v1.4过时标注/v1.5预发布经验；正式发布门禁 |

## 5. 文件格式快速体检与证据命令

只读样本，不改应用：

```powershell
# 签名与版本
Get-AuthenticodeSignature 'E:\bambu-official-2.9.2.65\bambu-studio.exe','E:\bambu-official-2.9.2.65\BambuStudio.dll' |
  Select-Object Status,Path
# ZIP 完整性与结构（Python 标准库，不必安装大型CAD库）
python -c "import zipfile,sys; z=zipfile.ZipFile(sys.argv[1]); print(z.testzip(), z.namelist()); print(z.read('Metadata/project_settings.config')[:200])" 'E:\path\sample.gcode.3mf'
```

工作区已有 `_tools/gcode_walls.py` 可统计每层外/内墙线宽（早期 v1.3.2 P2S/PETG 样本显示 L1 0.25、L2起需保留外墙约0.22恒定、偶数层内墙多出约0.125的走线、奇数层没有；这是插件实际改变路径的证据）。新官方若改变gcode注释格式/路径语法，先更新统计器再据其判失败。对 `.gcode.3mf` 可同时检查 `Metadata/project_settings.config` 的砖砌键、机型/喷嘴/耗材和统计层数/重量；归档哈希与原始日志，不只截图。

## 6. 从编写经过提炼的升级经验

1. **先证明增强插件可用，再谈套壳**：v1.3.3 发布后发现插件功能未生效，回滚旧 DLL 到 `25733cc8…` 才恢复 UI/实际线宽差异。升级后不能用“版本号在”代替功能在。
2. **签名路由必须真数据**：v1.4 的官方重启用新 PID 只是单向切片交接，官方在线模型永远不进增强，用户实测判失败并过时标注。v1.5 证明同 PID `WM_COPYDATA` 双向后才有资格做正式壳。
3. **同步不能抢屏**：v1.6 曾切片完成立刻显示官方预览，用户检查不了砖砌结果；修订为后台载入保持增强预览，用户显式动作才显示官方发送模态，取消自动返回。
4. **UI自动化的脆弱点要列清单**：wx自绘按钮不是Button、标题“另存为”有全半角差异、载入中窗口是正常进度不是错误、更新提示会晚到、强制崩溃留下恢复提示。每升官方逐一实测，不靠猜。
5. **不绕过安全**：不重签、不伪造证书、不点未知高级/继续/最终发送；遇到登录/时钟/插件缺失先修可信环境。
6. **可观测与可回滚**：`brickbite_shell.log` 的 PID/标题/导出大小/统计/弹窗处理就是验收凭据；每次升级保持小步、备份、先试用后正式更新，不把开发预览当稳定版。
