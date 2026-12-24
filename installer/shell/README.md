# Brick Bite Shell formal installer（独立配套安装器）

此目录是正式 Shell 的独立安装器源码，**不修改也不依赖旧 `installer/main.py` 的安装流程**。旧 Bambu 补丁安装器保留原样。

## 文件

- `core.py`：纯标准库安装/卸载核心。读取内嵌清单，核验同目录 `payload.zip` 及全部成员 SHA-256，流式解压到暂存目录，成功后原子替换安装目录；部署官方签名网络插件、快捷方式、HKCU 卸载登记；卸载保留共享用户插件缓存并安排自删除。
- `main.py`：入口。正常启动为 PySide6 向导；`--silent` 为静默模式；安装后的 `Uninstall.exe` 是同一打包 EXE 的副本，由基名或 `--uninstall` 选择卸载模式。
- `使用说明.md`：随安装包发布的用户正式说明。
- `assets/app.ico`、`assets/app.png`：安装器/快捷方式图标。
- `../shell_packager.py`：构建脚本。`payload` 只打包大组件，`installer` 以当前正式 `shell/dist/BrickBite.Shell.exe` 及文档生成内嵌资源并 PyInstaller 打包，`all` 生成最终三件套与哈希。

## 构建

要求 `C:\Users\Administrator\bin\python.exe`（PySide6 6.8.3、PyInstaller 6.22.3、Pillow 仅用于生成图标时）。正式构建由主代理构建并验收正式 shell exe 后提供 SHA-256：

```powershell
& 'C:\Users\Administrator\bin\python.exe' 'D:\CAD_Workspace\10_opensource\installer\shell_packager.py' all `
  --output 'D:\CAD_Workspace\11_installer\installer_dist\shell_formal' `
  --work 'D:\CAD_Workspace\11_installer\installer_dist\shell_formal\build_work' `
  --log 'D:\CAD_Workspace\11_installer\installer_dist\shell_formal\build_logs\build_all.log' `
  --expected-shell-sha256 <正式 BrickBite.Shell.exe 的 SHA256>
```

脚本默认拒绝已知旧 v1.4/v1.5/试用构建哈希，除非测试明确传 `--allow-any-shell`。它会验证输入源文件并写出：

- `payload.zip` + `payload_manifest.json`（v1.7.0：15,433 个文件：由官方 v02.09.02.65 源码重编译的 feature-install 7,725、官方签名 official-2.9.2.65 7,701、network-plugins 7；每项大小与 SHA-256）。
- `BrickBite.Shell-Setup-1.7.0.exe`（单文件 windowed，内嵌正式 Shell、README、正式使用说明、图标、payload 清单）。
- `BrickBite.Shell-v1.7.0-Windows-x64.zip`（仅安装器 EXE 与同目录 payload.zip；payload 不再压缩）。
- `release_manifest.json`、`SHA256SUMS.txt`、`build_logs/*.log`。

## 隔离验收（不会启动安装后的应用）

```powershell
$setup = '...\shell_formal_v1.7.0\BrickBite.Shell-Setup-1.7.0.exe'
& $setup --silent --dir '...\_test\installed' --test-root '...\_test\env' --desktop --no-launch `
  --log '...\_test\logs\install.log' --result-json '...\_test\logs\install.json'
# 校验后：
& '...\_test\installed\Uninstall.exe' --silent --test-root '...\_test\env' --log '...\_test\logs\uninstall.log'
```

`--test-root` 把快捷方式、模拟卸载登记和两套网络插件 profile 重定向到测试目录，完全不动真实 `%APPDATA%`、桌面、开始菜单、HKCU。生产模式无此参数时会检查运行中的 Bambu/BrickBite 进程并写真实 HKCU 卸载项。静默模式默认不启动应用；只有明确 `--launch` 才启动安装后的 Shell。

## 新增功能预留

安装器只负责分发双组件、Shell 和官方签名插件，不硬编码某一种走线算法。未来新功能/新算法由正式 Shell 的 `FeatureRegistry` 注册、以及更新后的增强版组件纳入 payload；安装器验证清单与流式部署流程不变。INI 生成器固定写 `EnablePluginVersion=true`，纯原版关闭由正式 Shell 的开关/配置实现。
