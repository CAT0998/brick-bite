# 安装器（Installer）说明

本项目提供 Windows 安装器。最新发布 **v1.3.3 的 Bambu Studio 02.09.02.62 安装包**；
OrcaSlicer v2.5.2 安装器当前仍为较早构建（其 Arachne 修复待重新打包，不在 v1.3.3 发布资产内）。

| 版本 | 说明 |
|---|---|
| **BrickBite-Installer-2.5.2** | 基于 OrcaSlicer **v2.5.2**；现有发布包为早期构建，Arachne 后续修复尚未打入安装包 |
| **BrickBite-Bambu-Installer-02.09.02.62** | **v1.3.3 已更新**：Bambu Studio **02.09.02.62** 公开发布配置的 Release 构建，含砖砌咬合/中文界面；同步官方 web 资源 |
| **BrickBite-Installer-2.4.2** | 基于 OrcaSlicer **v2.4.2** 官方发布源码 + 本仓库补丁构建 |
| **BrickBite-Installer-2.3.2** | 基于 `staggered-perimeters-rebased` 分支构建（2.3.2-dev） |

## 它做什么

OrcaSlicer 与 Bambu Studio 都没有插件接口，砖砌咬合是编译进程序的，所以安装器不是“挂载插件”，而是：

1. 找到你已安装的 OrcaSlicer / Bambu Studio（自动检测或手动选择）；
2. 按 **SHA256 哈希**逐个比对文件：
   - 已经相同 → 跳过（不动）；
   - 缺失或不同 → 备份为 `*.brickbite.bak` 后替换；
3. 需要时创建桌面快捷方式；
4. 所有被替换的文件都可以恢复。

因为只替换有差异的文件，`resources/`（约 172 MB 的预设与图标）通常完全跳过。

## 使用

1. 解压安装器压缩包，得到：
   ```
   BrickBite Installer.exe
   payload\            （程序文件 + manifest.json）
   ```
2. 双击 `BrickBite Installer.exe`；
3. 阅读并同意许可与免责声明；
4. 选择「自动检测」或「手动选择」目标目录（OrcaSlicer 安装器选 OrcaSlicer 目录，Bambu 安装器选 Bambu Studio 目录）；
5. 点“下一步”开始，等待进度条完成；
6. 打开 OrcaSlicer / Bambu Studio → 工艺 → 强度 → 墙 → **砖砌咬合：首圈半宽交替 (Brick bite)**。

## 版本匹配（重要）

安装器只替换文件，**不改变程序版本**。请务必注意：

- 2.5.2 安装器用于 **OrcaSlicer v2.5.2**；
- `BrickBite-Bambu-Installer-02.09.02.62` 用于 **Bambu Studio 2.9.2（02.09.02.62）**；
- 2.4.2 安装器用于 **OrcaSlicer 2.4.2**；
- 2.3.2 安装器用于 2.3.2-dev 构建；
- 版本不一致时可能出现崩溃，安装器会尽量提示，但不保证拦截。

如果目标目录里没有对应的可执行文件（OrcaSlicer 是 `orca-slicer.exe`，Bambu Studio 是 `bambu-studio.exe`），
安装器会询问是否作为“全新安装目录”，此时会写入完整程序。

## 网络插件与生产环境（Bambu Studio 版）

v1.3.3 起打包的是**公开发布配置**的 Release 构建，数据目录改为与官方版相同的
`%APPDATA%\BambuStudio`；v1.3.2 及更早的内部构建使用 `%APPDATA%\BambuStudioInternal`。
Bambu 网络插件（`bambu_networking.dll` 及配套 DLL）必须位于 `<数据目录>\plugins`。

安装器在复制完文件后会在工作线程中：

1. 读取目标目录 `bambu-studio.exe` 的版本（例如 02.09.02.62）；
2. 以 `%APPDATA%\BambuStudio\plugins` 为主目录：已有官方插件或已有本项目的插件时直接复用，
   不覆盖、不联网下载；若主目录还没有插件而上一个内部版目录有，则先把旧插件带过来；
3. 没有现成插件时向 `api.bambulab.com` 查询匹配版本（当前系列为 02.09.02.50），下载解包到主目录；
4. 把新取得的插件镜像到尚无插件的 `%APPDATA%\BambuStudioInternal\plugins`，便于回退旧版；
5. 检查两个数据目录的 `BambuStudio.conf`，把 `app.iot_environment` 校正为 `"3"`（生产环境）。
   真实配置末尾带 `# MD5 checksum ...`，安装器会按应用同样的规则重算并写回校验和；
   修改前留下 `.conf.bak-iotenv`，已是 `"3"` 的文件保持原样。

完成页会显示「网络插件已就绪」。首次启动时 Windows 防火墙可能询问，选「允许访问」即可。

### 签名限制（v1.3.3 仍未解决）

自编译 `BambuStudio.dll` 没有 Bambu Authenticode 签名，官方网络插件会把未签名结果上报云端，
实时摄像头 `ttcode` 返回 403，部分云端发送/打印功能也会受限。公开发布配置不能解决该问题。
需要摄像头或发送打印时请使用官方签名版；本安装包的补丁构建用于切片、预览与导出。
完整证据见 [docs/KNOWN-ISSUES.md](docs/KNOWN-ISSUES.md) 第 6–9 节。

## 恢复原版

被替换的文件都有 `*.brickbite.bak` 备份。手动恢复即可：

```
把 OrcaSlicer.dll.brickbite.bak 改回 OrcaSlicer.dll
把 BambuStudio.dll.brickbite.bak 改回 BambuStudio.dll
```

## 安全与许可

- 安装器不收集、不上传任何数据；Bambu Studio 版在安装完成后会向 Bambu 官方资源接口发起一次查询并下载网络插件（见上一节），除此之外不访问网络；
- 许可：AGPL-3.0（与 OrcaSlicer 一致）；
- 免责声明见 [DISCLAIMER.md](DISCLAIMER.md)；
- 想法 / 方向 / 测试：**@CAT0998**；实现 / 分析 / 编译 / 文档：**AI — DeepSeek Harness / deepseek-flash**。
