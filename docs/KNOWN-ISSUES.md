# 已知问题与处置（Known issues）

面向 **Brick Bite v1.3.3**（OrcaSlicer v2.5.2 / Bambu Studio 02.09.02.62）。
第 1–5 节保留了 v1.3.1 内部构建时期的排查记录；v1.3.3 的 Bambu 构建与安装器改动见
第 6–9 节。**最新状态以第 6–9 节为准**：设备页控制区已修复，实时摄像头受未签名限制仍未修复。

---

## 1. Bambu Studio：提示「请在登陆前安装网络插件」，点了也装不上

### 现象

Bambu Studio 首页左上角出现橙色提示「请在登陆前安装网络插件」。点其中的「安装」会弹出
「正在下载Bambu网络插件」，随后报 **「插件下载失败。请检查您的防火墙设置和vpn软件」**，重试也无效。
切片、导出、砖砌咬合功能都正常，但登录 / 云打印 / 设备页用不了。

### 成因（三条叠加）

1. **这个构建是 internal testing 版，数据目录和官方不同。**
   `version.inc` 在非官方发布环境下把 `BBL_INTERNAL_TESTING` 置为 1，而
   `src/slic3r/GUI/GUI_App.cpp::init_app_config()` 里有：

   ```cpp
   #if BBL_INTERNAL_TESTING
       data_dir += BBL_INTERNAL_TESTING == 1 ? "Internal" : "Beta";
   #endif
   ```

   于是程序读写 `%APPDATA%\BambuStudioInternal`，而官方版用 `%APPDATA%\BambuStudio`。

2. **网络插件在官方目录里，新目录里没有。**
   插件是 7 个 DLL（`bambu_networking.dll`、`BambuSource.dll`、`agora_rtc_sdk.dll`、
   `libagora-ffmpeg.dll`、`libagora-soundtouch.dll`、`libaosl.dll`、`live555.dll`），
   装在 `<数据目录>\plugins` 下。程序在自己的目录里找不到插件，判定「未安装网络组件」。

3. **应用内下载在这类构建里是坏的。**
   它会先查
   `https://api.bambulab.com/v1/iot-service/api/slicer/resource?slicer/plugins/cloud=02.09.02.00`
   （返回插件 02.09.02.50 的下载地址），再下载约 47 MB 的 zip。**网络本身是通的**
   （实测该 zip 4~10 秒下完），失败发生在程序自己的 HTTP 栈：构建出来的二进制里写死了
   编译机上的证书路径 `D:\CAD_Workspace\08_orca_build\bambu_deps\usr\local/cert.pem`，
   该文件不存在时它无法校验 HTTPS，于是下载直接失败。

### 处置

- **v1.3.1 起的安装器自动处理**：复制完文件后，安装器读取 `bambu-studio.exe` 的版本 →
  向 Bambu 资源接口查询匹配的插件 → 下载并解包到 `%APPDATA%\BambuStudioInternal\plugins`；
  离线时退化为复制官方安装的 `plugins` 目录。完成页会显示「网络插件已就绪」。
- **已经装了 v1.3.0 的**：手动把 `%APPDATA%\BambuStudio\plugins` 整个目录复制到
  `%APPDATA%\BambuStudioInternal\plugins` 即可；或用 v1.3.1 安装器重跑一次（会拉到版本匹配的插件）。
- 首次加载插件时 Windows 防火墙会弹框，务必选 **「允许访问」**，否则设备发现 / 云打印不可用。
- **根本修复（下一个构建）**：用公开版配置构建（`-DBBL_INTERNAL_TESTING=0`），数据目录回到
  `%APPDATA%\BambuStudio`，插件与官方版本通用；同时把 deps 里 OpenSSL/curl 的 CA 路径改成
  安装目录内的相对路径并随包分发 ca-bundle。

---

## 2. OrcaSlicer：没有同样的问题

- 数据目录就是标准的 `%APPDATA%\OrcaSlicer`（`GUI_App.cpp::init_app_config()` 没有 Internal 后缀逻辑），
  装完 Brick Bite 版的 OrcaSlicer 仍然读你原来的配置、预设与最近文件。
- 网络插件按**版本化文件名**存放（`plugins\bambu_networking_<版本>.dll`），程序按配置项
  `network_plugin_version` 选版本，最老的 `02.03.00` 系列也能加载（仅个别新功能不可用）。
- 因此 OrcaSlicer 不会出现「装不上网络组件」的阻断。请注意版本：

  | 项 | 值 |
  |---|---|
  | 配置位置 | `%APPDATA%\OrcaSlicer\OrcaSlicer.conf` |
  | 键 | `"network_plugin_version"` |
  | 2.5.2 支持的最新系列 | `02.08.04`（文件 `bambu_networking_02.08.04.60.dll`） |
  | 回退系列 | `02.03.00` |

  想把旧版升级到最新系列：把 `win_02.08.04.60.zip` 里的 `bambu_networking.dll` 解出来，
  重命名为 `bambu_networking_02.08.04.60.dll` 放进 `%APPDATA%\OrcaSlicer\plugins\`，
  再把 `network_plugin_version` 改成 `02.08.04`。

---

## 3. Windows 防火墙

首次加载网络插件时系统会弹「Windows Defender 防火墙已阻止此应用的部分功能」。
勾选需要的网络类型后点「允许访问」。若曾误点「取消」，到「允许应用通过防火墙」里手动勾上
`bambu-studio.exe` 即可。

---

## 4. Bambu Studio 的安装目录必须是纯英文路径

中文或其它非 ASCII 路径会让程序启动即崩（`boost::filesystem::create_directories: Invalid argument`）。
安装器的「自动检测」给出的都是 ASCII 路径，手动指定时也请遵守。

---

## 5. 登录不了 / 没有微信、手机号登录

### 现象

Bambu Studio 首页显示「登录/注册」，点开的登录框只有 **邮箱 + 密码 / Apple / Google / Facebook**，
没有微信、没有手机号验证码；用账号登录也登不上。

### 成因

这类构建是 **internal testing 版**（`BBL_RELEASE_TO_PUBLIC = 0`），而
`src/libslic3r/AppConfig.cpp` 里：

```cpp
#if BBL_RELEASE_TO_PUBLIC
    if (get("iot_environment").empty()) set("iot_environment", "3");   // 生产环境
#else
    if (get("iot_environment").empty()) set("iot_environment", "2");   // 预发布（PRE）环境
#endif
```

`ENV_DEV_HOST="0" / ENV_QAT_HOST="1" / ENV_PRE_HOST="2" / ENV_PRODUCT_HOST="3"`。
所以内部版默认连 **预发布环境**（`api-pre.bambulab.net`），登录页走的是国际站
`bambulab.com/sign-in`（只有邮箱和海外第三方），而你的账号是**正式环境**的中国区账号
（`bambulab.cn` / `makerworld.com.cn`）——预发布环境里没有这个账号，自然登不上，也没有微信/手机号选项。

### 处置

把配置里的环境改成正式（安装器 v1.3.3 起会自动做）：

```
%APPDATA%\BambuStudioInternal\BambuStudio.conf
    "iot_environment": "3"      ← 原来是 "2"
```

改完重启程序，登录框会变成**中国区**版本：手机号码 + 验证码、微信 / 微博 / 手机 / Apple 第三方登录。

- 配置文件位置：`%APPDATA%\BambuStudioInternal\BambuStudio.conf`（内部版数据目录；官方版是 `%APPDATA%\BambuStudio`）
- 修改前先备份（安装器会写成 `BambuStudio.conf.bak-iotenv`）
- 官方版（`%APPDATA%\BambuStudio`）里这个值本来就是 `"3"`，所以官方版没有这个问题

### 顺带说明

- 内部版和官方版用的是**两个不同的数据目录**，所以官方版里已登录的账号不会自动带过来；
  环境改对之后重新登录一次即可，预设/耗材配置不受影响。
- 换到正式环境后，程序也会开始提示官方新版本（当前最新 **v02.09.02.65**，2026-12-08 发布）。

---

## 6. 设备页右侧「控制」区显示 Not Found（v1.3.3 已修复）

### 现象

登录正常、在线模型能加载、设备页能看到打印机、相机快照和打印进度都在刷，
但右侧「控制」区只显示 `Home / About / App` 和一行 `Not Found`，
温度、轴运动、AMS、耗材、打印按钮全都点不动。

### 成因

构建补丁版时，`resources/web` 目录沿用了旧版本（2.8.x）的前端资源。
设备页加载的是 `resources/web/device_page/dist/index.html`，
2.8 的 Vue bundle 不认识 2.9.2 传进来的路由，直接落到 404 页。
C++ 侧（MQTT、设备连接、打印进度）一直是好的，所以进度和快照都正常，只有网页控制区挂掉。

判断方法：比对官方安装包里的 bundle 哈希

```
官方 02.09.02.62  resources/web/device_page/dist/assets/index.js  03a24a6f6c9921491d0f4b42493f3586
旧构建            resources/web/device_page/dist/assets/index.js  137e0b7d45034ffb3542142f2d2f427d
```

### 处置

v1.3.3 起，安装包内 `resources/web` 与官方 02.09.02.62 安装包逐文件同步：
官方 1263 个文件全部存在且 MD5 一致，旧载荷里 24 个不属于官方包的过期
`index.css` / source map 已移除。设备页控制区恢复正常渲染与操作。
若要手工修复一个已经装好的旧版：从官方安装包（NSIS，可用 7-Zip 打开）里提取
`resources/web` 整个目录，覆盖到 `<安装目录>\resources\web`，重启程序即可。

## 7. 相机直播 `1:403`（v1.3.3 未修复；与公开发布配置无关）

### 现象

设备页能显示相机快照（存档帧）和打印进度，点播放取实时流时提示
`链接失败。请检查网络后重试！[1:403]`。手机 Bambu Handy 用同一账号看直播正常。

### 排查过程（已排除的线索）

1. 打印机侧正常：局域网 MQTT 用 `bblp` + 访问码可连（8883），快照可从 LAN 取到；
   关闭局域网模式后打印机自报 `ipcam.rtsp_url=disable`，说明云端直播是唯一通道。
2. 官方 02.09.02.62 / 02.09.02.65 两个构建、同一账号同一打印机：摄像头都正常。
3. **把官方 02.09.02.62 的 `BambuStudio.dll` 放进我们的安装目录**（其他文件不动）：
   摄像头立刻正常；换回我们编译的 DLL 立刻 `1:403`。
4. 源码比对：`MediaPlayCtrl.cpp`、`DeviceManager.cpp`、`NetworkAgent.cpp/hpp`、
   `DeviceCore/*` 与官方 2.9.2.62 源码逐字节一致；网络插件 DLL 也一致；补齐官方
   安装包中的 8 个 CA 证书（`plugin/*.cer`）无效。

### 结论纠正

曾经把“内部测试配置编译（`BBL_RELEASE_TO_PUBLIC=0` / `BBL_INTERNAL_TESTING=1`）”
当作根因，并据此认为切换公开发布配置即可恢复直播；**这个结论已被后续对照推翻**。
最终确认的根因是 `BambuStudio.dll` 没有 Authenticode 签名，见第 9 节。
公开发布配置、调试/优化级别、资源、证书、插件版本都不能改变 `ttcode` 的
`verify_result=-2 → HTTP 403`，因此 v1.3.3 的实时摄像头仍然不可用。

### v1.3.3 实际采用的公开发布构建与安装器配套改动

- Bambu Studio 端确实改为公开发布配置构建，以对齐正式版的数据目录与生产默认值：
  `cmake -DBBL_RELEASE_TO_PUBLIC=1 -DBBL_INTERNAL_TESTING=0`，砖砌补丁不变。
  这不等于解决签名校验；设备页控制区正常来自第 6 节的 web 资源同步。
- 公开发布版的数据目录是 `%APPDATA%\BambuStudio`；旧内部版是
  `%APPDATA%\BambuStudioInternal`。安装器现在以公开发布目录为主安装/复用网络插件；
  从旧版升级时会先把旧目录的插件带到新目录，并把新取得的插件镜像到尚未有插件的旧目录。
- 安装器的生产环境修复（`iot_environment="3"`）现在真正能处理带
  `# MD5 checksum` 尾部的 `BambuStudio.conf`，写回后重新计算校验和；修改前保留
  `BambuStudio.conf.bak-iotenv`，两个数据目录都检查，已有值 `"3"` 的文件保持字节不变。

### 排查用的诊断手段（留档）

- 打印机实时状态：LAN MQTT `device/<SN>/report` + `device/<SN>/request` 发 `pushall`
- 摄像头端口：322（rtsps）、6000、8883
- 程序日志：内部版 `%APPDATA%\BambuStudioInternal\log\studio_*.log.0`（明文）；
  公开发布版为 `studio_*_enc_cn.log.0`（加密）
- 日志关键行：`MediaPlayCtrl.cpp:587 Play] <lan_proto><remote_proto><disable_lan>`、
  `MediaPlayCtrl.cpp:1269 SetStatus`、`DeviceImageFlow ... (LAN)`

## 8. OrcaSlicer Arachne 墙生成器下的「保留原本外墙」（本地源码与修复构建已验证，未纳入 v1.3.3 发布资产）

经典墙生成器（Classic）完全支持：勾选后最外圈线宽保持不变，从第 N 圈开始交替。

Arachne 下开启「保留原本外墙」曾经只剩一圈外墙、内墙与填充全部消失。根因有三处：

1. `WallToolPathsParams.min_bead_width / min_feature_size` 的单位是毫米，之前却传入了
   缩放后的内部单位（约 103539.5 mm），导致后续墙段被丢弃；
2. 第二段使用的外侧轮廓是临时对象，传给 Arachne 前已悬垂；轮廓必须命名保存使其存活；
3. 尾段取内轮廓后需要 `apply_brick_outer_width(*this)` 才能继续启用砖宽。

修复中改为：先保留外侧 `keep` 圈，再把命名保存的 `head_paths.getInnerContour()`
副本作为第二段输入，使用正确的毫米参数生成其余内墙并重新应用砖宽。修复后已用
Orca CLI 对比验证：`keep_outer=1` 时外墙 450 层恒为 0.400，内墙偶数层在
0.25 / 0.45 间交替；`keep_outer=0` 对照组外墙按层交替。本地
`E:\OrcaSlicer-2.5.2-BrickBite\OrcaSlicer.dll` 为新修复构建。

发布状态：上述修复目前只在本地 OrcaSlicer 构建树和新的
`E:\OrcaSlicer-2.5.2-BrickBite\OrcaSlicer.dll` 中；本仓库的 Orca 补丁文件、Orca 安装器载荷
和发布资产尚未同步。本轮仅重新编译并发布 **Bambu 版安装包**，不能把本轮的 Bambu 包当作
Orca 更新包。

---

## 9. 摄像头 1:403 的真正根因（2026-12-23 查明，v1.3.3 仍受此限制）：编译产物没有 Authenticode 签名

之前所有"编译配置/资源/插件/依赖"层面的猜测都排除了，真正原因是 **BambuStudio.dll 未签名**：

- 官方 `BambuStudio.dll` 带 Bambu 的 EV 代码签名（Signer CN="Shanghai Lunkuo Technology Co., Ltd"）；我们自编译的 DLL `Get-AuthenticodeSignature` = NotSigned。
- 网络插件（bambu_networking.dll，官方 VMProtected）在向云端发请求时会附带 `X-BBL-Executable-info` 头，内容是调用方可执行文件的签名校验结果：
  官方签名 DLL → `verify_result: "0"`；自编译未签名 DLL → `verify_result: "-2"`（证书字段全 null）。
- 云端相机取流令牌接口 `POST /v1/iot-service/api/user/ttcode` 要求该头为有效签名（verify_result 为非负整数字符串）。未签名的 `-2` 被拒绝 → HTTP 403 → 插件 `bambu_network_get_camera_url` 回调返回错误串（尾缀 [403]）→ MediaPlayCtrl 解析出 m_failed_code=403 → 界面显示 `[1:403]`。
- 登录、MQTT 设备状态、快照、模型库等接口不校验该头，所以其它功能都正常；agora RTC 模块只有在拿到 token URL 后才会被 BambuSource 加载，因此我们进程里看不到 agora_*.dll。
- 佐证：官方 DLL 放进我们的安装目录即正常；官方 exe + 我们的 DLL 仍失败；内部版/公开发布版、/Od 或 /O2、资源/证书/插件版本均无关。
  外部逆向资料（open-bamboo-networking research 06.06 / 10.05 / 08.11）记录了同版本库存插件的相同行为。

### 当前处置与未实施的方向

1. 在应用里覆盖该请求头（`GUI_App::get_extra_header()` 增加 `X-BBL-Executable-info`）—— 属于伪装客户端签名声明，可能违反厂商条款、且可能被插件覆盖或随时失效；仅作为实验，未实施。
2. 打印机开启局域网模式（LAN Only）并使用本地直播（不经过 ttcode）；P2S 在局域网模式开启时会提供 `ipcam.rtsp_url`。
3. 官方 DLL 负责设备页/摄像头，砖砌咬合补丁在 OrcaSlicer 中使用（或按需切换 DLL，见安装目录的切换脚本）。
4. 让已签名的官方 DLL 加载我们的补丁模块（运行时 hook 架构）—— 工程量大。

**v1.3.3 的处置**：不绕过签名校验。安装包内的自编译 DLL 只用于切片、预览和导出；
需要摄像头直播或云端发送/打印时使用官方签名版。该限制已写入安装包使用说明与发布说明。
