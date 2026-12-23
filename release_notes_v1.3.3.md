# Brick Bite v1.3.3 — Bambu Studio 安装包

本版重新编译并发布 **BrickBite-Bambu-Installer-02.09.02.62.zip**（Bambu Studio 02.09.02.62，官方 2.9.2）。
OrcaSlicer 安装包不在本次发布范围内（见文末）。

## 一、设备页右侧「控制」区显示 Not Found —— 已修复

**现象**：登录、在线模型、设备状态、快照与打印进度正常，但设备页右侧「控制」只能看到
`Home / About / App` 和 `Not Found`，温度、轴运动、风扇、AMS、耗材和打印按钮都无法使用。

**原因**：补丁构建的 `resources/web` 沿用了旧版前端资源，2.8.x 的 Vue bundle 不认识
2.9.2.62 传入的路由，落到 404。C++ 侧的 MQTT、设备连接、进度更新一直正常。

**修复**：安装载荷的 `resources/web` 已与官方 02.09.02.62 安装包**逐文件核对 MD5**：
官方 1263 个文件全部一致；旧载荷中不属于官方包的 24 个过期 `index.css` / source map
已清理，不再夹带。重启后设备页控制面板正常渲染和操作。

## 二、安装器与网络插件配套修复

- Bundled `BambuStudio.dll` 更新为公开发布配置（`BBL_RELEASE_TO_PUBLIC=1`、
  `BBL_INTERNAL_TESTING=0`）的 Release 构建，包含砖砌咬合与中文界面；载荷内
  `BambuStudio.dll` SHA-256 为 `556de34e5477557da2f515d4f78f9fd99b52b10a204bac1dee2c07868e81c103`。
  公开发布版与官方版共用 `%APPDATA%\BambuStudio` 数据目录。
- 网络插件安装以 `%APPDATA%\BambuStudio\plugins` 为主：已有官方插件（即使没有本项目的
  marker）直接复用，不覆盖；从 v1.3.2 及更早内部版升级时，会把旧目录
  `%APPDATA%\BambuStudioInternal\plugins` 的插件带到新目录；新下载的插件也会镜像到
  尚无插件的旧目录，兼容回退。
- 生产环境修复（`iot_environment="3"`）现在能正确读取真实的 `BambuStudio.conf`：
  Bambu 在 JSON 后附加 `# MD5 checksum ...`，旧逻辑用 `json.loads` 整体解析会失败。
  新逻辑只解析前导 JSON，只改目标键，按应用同样的规范化 JSON 重算 MD5 后写回；
  修改前备份为 `BambuStudio.conf.bak-iotenv`，两个数据目录都检查，已是 `"3"` 的文件
  保持字节不变。已有的套餐/账号/访问码等键不做删改。
- 安装器 EXE 已用修正后的源码通过 PyInstaller 6.22.3 重新编译（2026-12-23）。
  发布前在隔离目录做了真实界面安装：**替换 7719 个文件、跳过 1 个相同的官方启动器**，
  7720 个载荷文件 SHA-256 全部复核一致，旧 DLL 已备份为 `BambuStudio.dll.brickbite.bak`。
  网络插件/配置修复的 11 项隔离回归测试全部通过。

## 三、重要：实时摄像头与未签名限制**没有**在本版修复

此前草案曾把“改用公开发布配置编译”写成摄像头 `1:403` 的修复，**该结论不成立，现已撤回**。
真正根因是：自编译的 `BambuStudio.dll` 没有 Authenticode 签名。Bambu 网络插件向云端附带
`X-BBL-Executable-info`，未签名结果为 `verify_result=-2`，相机令牌接口
`POST /v1/iot-service/api/user/ttcode` 返回 HTTP 403，界面显示 `[1:403]`。
内部/公开发布配置、优化级别、资源、证书、插件版本均不能绕过该检查。

- v1.3.3 的实时摄像头仍不可用；部分云端发送/打印功能也会被标记受限。
- 本项目**不伪造签名校验、不改写该请求头**。
- 需要实时摄像头或云端发送/打印时，请使用官方签名版做设备页、摄像头、发送；
  砖砌咬合补丁版用于切片、预览与导出，之后交给官方签名版打开/发送。
- 完整排查证据与已排除的假设见 `docs/KNOWN-ISSUES.md` 第 6–9 节。

## 四、发布文件与校验

| 文件 | 大小 | SHA-256 |
|---|---:|---|
| `BrickBite-Bambu-Installer-02.09.02.62.zip` | 233,358,109 字节 | `b3a81279e080d9e3fe7fb560326f109227e3ac9bbb2585999235d828c2f96db0` |
| 包内 `BrickBite-Bambu-Installer.exe` | 28,819,680 字节 | `4164c08b4cd6c006bb421c03badeb51180bb7a1c72df52fff8e380d3e4ca7037` |
| 载荷 `BambuStudio.dll` | 92,071,424 字节 | `556de34e5477557da2f515d4f78f9fd99b52b10a204bac1dee2c07868e81c103` |

发布 ZIP 经 7-Zip 全量测试并解包核对：7723 个文件（安装器、使用说明、载荷及清单），
与发布目录逐文件一致。载荷清单 `payload/manifest.json` 共 7720 个文件条目。

**升级说明**：关闭正在运行的 Bambu Studio 后覆盖安装即可；原文件首次替换前保存为
`*.brickbite.bak`，恢复时改回原名。安装后若发现设备页仍显示旧页面，请确认打开的是
被安装的同一目录并清理旧进程后重启。配置与用户数据不会被安装器清空。

## 五、OrcaSlicer 说明（不在本包内）

本地 OrcaSlicer 2.5.2 的 Arachne「保留原本外墙」修复已完成并做过 CLI 对比验证，但本轮
只重编并发布 Bambu 安装包；仓库补丁文件、Orca 安装器载荷和发布资产尚未同步，因此本版
不宣称 Orca 安装包已更新。进展与根因记录在 `docs/KNOWN-ISSUES.md` 第 8 节。
