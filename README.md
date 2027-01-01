# 砖砌咬合 Brick Bite

**逐层交替首圈半宽偏移 · 砖砌式 Z 轴堆叠交错咬合算法**
—— 一个用于 FDM 切片的墙体层间增强算法，以补丁形式提供给 OrcaSlicer / Bambu Studio。

> **重要声明：本仓库的全部内容（代码、分析、文档、编译脚本）均由 AI Agent 生成。**
> 具体为 **DeepSeek Harness 上的 `deepseek-flash`（DeepSeek-V4.1-Flash，build 1017）**。
> 人类项目发起人**只负责提供想法与方向**——“不改路径，只改首圈外墙线宽来平移整组内墙”。
> 研究、数学推导、实现、编译、排错与文档全部由 AI 完成。
>
> 免费开源，允许商业使用；**任何人不得就本算法申请专利以牟利或垄断**。

---

## 0. 多语言 / Multilingual

- **文档**：简体中文（本文件）· [English](README.en.md) · [繁體中文](README.zh-TW.md)
- **安装器**：自动跟随系统语言——简体中文 → 简体，繁体中文（台湾/香港/澳门）→ 繁中，其他语言 → English；
- 安装器界面左下角可**随时手动切换** 简体 / 繁體 / English；
- 也可用环境变量强制指定：`set BRICKBITE_LANG=en`（可选 `zh` / `tw` / `en`）。

---

## 1. 它解决什么问题

FDM 打印件在 Z 方向最弱：同一位置逐层堆叠的墙，层与层之间的接缝完全对齐，受力时沿接缝开裂。

业界已知的缓解思路叫 **“砖砌层 / 交错墙（Brick Layers / Staggered Perimeters）”**：让相邻层的墙在水平方向错开，像砌砖一样互相咬合。

现有实现大多靠：

- 对整圈墙做几何偏移（Clipper offset）——会改变轮廓、在圆环/孔洞结构中产生空隙；
- 在 G-code 里改路径——拿不到“第几圈、哪层”的语义，容易产生接缝；
- 隔层额外加一圈墙——增加材料与时间，且不是真正的错位。

**Brick Bite 的做法不同：一行几何关系解决全部问题。**

---

## 2. 核心原理

设模型边界为 `B`，外墙线宽 `w₀`，内墙线宽 `w₁`。

OrcaSlicer 生成墙时，各圈位置为：

```
第 0 圈（外墙）：中心线 = B − w₀/2            ← 外表面始终贴在 B
第 1 圈（内墙）：中心线 = B − (2·w₀ + w₁)/2
第 2 圈及以后：  再按 perimeter_spacing 依次内缩
```

由此得到一个关键关系：

$$
\text{内墙整组位置} = B - \frac{2w_0 + w_1}{2}
$$

**只改变首圈（外墙）的线宽 `w₀`，就会让第 1 圈及之后的所有内墙整体平移：**

$$
\Delta_{\text{内墙}} = \frac{\Delta w_0}{2}
$$

而且因为外墙中心线始终在 `B − w₀/2`，**外表面永远齐平**，不会凸出或凹陷。

同时，相邻两圈的间距恰好等于两者半宽之和：

```
间距(0→1) = (w₀ + w₁)/2 = w₀/2 + w₁/2
```

所以**不会产生重叠，也不会产生空隙**。

### 两种模式

| 模式 | 外墙线宽（奇数层 ↔ 偶数层） | 相邻层内墙位移 |
|---|---|---|
| 无 | — | 0 |
| 半宽交替 | 0.5w ↔ w | 0.5w（0.45 线宽时为 0.225 mm） |
| 宽窄交替 | 0.5w ↔ 1.5w | 1.0w（0.45 线宽时为 0.45 mm） |

---

## 3. 与已有方案的区别

| 方案 | 是否改几何 | 是否加路径 | 圆环/孔洞 | 外表面 |
|---|---|---|---|---|
| Bricklayers / 交错 perimeter | 是（offset） | 否 | 易空隙 | 需额外补偿 |
| 交替额外内墙 | 否 | 是（多一圈） | 好 | 不变 |
| G-code 后处理 | 是（改坐标） | 否 | 接缝难处理 | 易错 |
| **Brick Bite（本算法）** | **否** | **否** | **好** | **天然齐平** |

公开资料中未见“只改首圈线宽、让整组内墙平移”的同类实现，因此我们将其作为独立思路公开，用作**防御性发表（defensive publication）**。

---

## 4. 快速开始

### 4.1 应用补丁

**当前 OrcaSlicer 源码补丁支持 v2.5.5；Bambu Studio 最新稳定版 02.09.02.65 的原生增强已随 Shell v1.7.1 发布包提供。**

补丁以官方 tag 的源码为基线，`git apply -p1` 可直接应用：

```bash
# OrcaSlicer v2.5.5
git clone https://github.com/OrcaSlicer/OrcaSlicer -b v2.5.5 --depth 1
cd OrcaSlicer
git apply -p1 /path/to/brick_bite_2.5.5.patch
```

```bash
# Bambu Studio 02.09.02.62（历史源码补丁；最新 .65 增强为预编译组件）
git clone https://github.com/bambulab/BambuStudio -b v02.09.02.62 --depth 1
cd BambuStudio
git apply -p1 /path/to/brick_bite_bambu_02.09.02.62.patch
```

Bambu Studio 的 Windows 构建入口是仓库根目录的 `build_win.bat`（OrcaSlicer 见 [docs/BUILD.md](docs/BUILD.md)）。

补丁清单（旧补丁保留，仅用于对应旧上游）：

| 补丁文件 | 适用上游 |
|---|---|
| `brick_bite_2.5.5.patch` | OrcaSlicer **v2.5.5**（当前 v1.8.1；含 Classic 与 Arachne 完整适配） |
| `brick_bite_2.5.2.patch` | OrcaSlicer v2.5.2 |
| `brick_bite_bambu_02.09.02.62.patch` | Bambu Studio 02.09.02.62 |
| `brick_bite_2.4.2.patch` | OrcaSlicer v2.4.2 |
| `brick_bite_bambu.patch` | Bambu Studio 02.08.02.61 |
| `brick_bite.patch` | OrcaSlicer 2.3.2-dev（`staggered-perimeters-rebased` 分支，PR #8181 作者分支） |

相比 2.4.2 版，v1.3.0 的补丁多了两处护栏：**线宽夹紧**（≥ 1.25 × 层高、≤ 2.4 × 喷嘴直径，两份补丁都有）与**螺旋（花瓶）模式自动跳过**（仅 OrcaSlicer 版）。详见 [docs/ALGORITHM.md](docs/ALGORITHM.md)。

### 4.2 编译（Windows）

参考 `docs/BUILD.md`：VS 2022 Build Tools + CMake + Strawberry Perl，
依赖下载若被墙可把 URL 前缀改为 `https://ghproxy.net/https://github.com/`
（源码归档也可直接走 `https://codeload.github.com/<owner>/<repo>/zip/refs/tags/<tag>`）。

### 4.3 使用

编译后在 工艺 → 强度 → 墙 里：

```
砖砌咬合：首圈半宽交替 (Brick bite)
  ├─ 无
  ├─ 半宽交替（0.5w ↔ w）
  └─ 宽窄交替（0.5w ↔ 1.5w）
```

建议先用「半宽交替」验证效果，再试「宽窄交替」。

---

## 4.4 预编译安装器（推荐普通用户）

不想自己编译的话，可以直接用安装器（Releases 页面下载）：

| 安装器 | 适用版本 |
|---|---|
| `BrickBite-OrcaSlicer-2.5.5-Windows-x64.zip` | OrcaSlicer **v2.5.5** 自包含增强运行包（当前，解压即用） |
| `BrickBite.Shell-Setup-1.7.1.exe` | Bambu Studio **02.09.02.65** 原生增强与 Shell 安装器（当前） |
| `BrickBite-Installer-2.5.2` | OrcaSlicer v2.5.2（历史） |
| `BrickBite-Bambu-Installer-02.09.02.62` | Bambu Studio 02.09.02.62（历史） |
| `BrickBite-Installer-2.4.2` | OrcaSlicer **v2.4.2** 官方发布版 |
| `BrickBite-Installer-2.3.2` | 2.3.2-dev（staggered 分支构建） |

安装器会按 SHA256 比对文件，**只替换有差异的文件**，替换前自动备份为 `*.brickbite.bak`。
详见 [INSTALLER.md](INSTALLER.md)。

## 5. 已知限制

1. **表面条纹**：外墙线宽逐层变化，外表面会呈现宽窄交替的纹理，属预期现象；
2. **外墙同时变化**：外轮廓与孔洞的外墙共用同一 flow，会同时变宽/变窄（方向一致，不会错乱）；
3. **挤出稳定性**：0.5w（0.45 线宽时 0.225）偏窄、1.5w 偏宽，实际打印可能需要微调流量/压力提前
   （v1.3.0 起线宽会被夹在 1.25 × 层高 ~ 2.4 × 喷嘴直径 之间，极端参数会被拉回可打印区间，错位量也随之等比缩小）；
4. **Arachne 变量宽度**：薄壁、悬垂场景本身线宽可变，叠加后效果需实测；
5. 仅验证过 PLA/PETG 常规参数，其它材料请自行测试。

---

## 6. 免责声明（摘要）

完整版见 [DISCLAIMER.md](DISCLAIMER.md)。

- 本软件按“现状”提供，**不附带任何明示或暗示的担保**；
- 使用本补丁可能造成打印失败、设备损坏或材料浪费，**风险由使用者自行承担**；
- 本项目**与 OrcaSlicer 官方无关**，不是官方功能；
- 本项目**不构成任何专利授权**，也不代表作者认可任何第三方专利主张。

---

## 7. 许可与反专利声明

- 代码以 **AGPL-3.0** 发布（与 OrcaSlicer 保持一致）；
- **允许商业使用**（包括在商业切片器中集成、销售打印服务）；
- **但明确禁止**：任何组织或个人就本算法（含其数学关系、模式划分、实现方式）申请专利，
  并以此收费、诉讼或制造垄断；
- 本仓库的公开时间戳、提交记录与文档构成**现有技术（prior art）**证据，
  用于阻止上述专利被授予。

### 使用边界（重要）

| 行为 | 是否允许 | 说明 |
|---|---|---|
| 用本算法打印模型并销售成品 | ✅ 允许 | 赚的是"做出来的东西"的钱 |
| 在自己的项目里使用/移植本算法 | ✅ 允许 | 需署名并遵守 AGPL-3.0 |
| 修改算法后发布自己的版本 | ✅ 允许 | 需保留署名、公开源码 |
| **把本项目的安装器/预编译包改名后售卖** | ❌ **不允许** | 这是把"免费的成果"本身拿去卖 |
| 把安装器打包进付费软件/付费下载 | ❌ **不允许** | 同上 |
| 删除署名、冒充作者 | ❌ **不允许** | 见下方署名要求 |
| 就本算法申请专利 | ❌ **不允许** | 见反专利声明 |

> 简单说：**可以商用，但不能把"我和你一起开发的这个免费插件"拿来卖钱。**
> 安装器代码另有许可（见 [INSTALLER-LICENSE.md](INSTALLER-LICENSE.md)），
> payload 中的 OrcaSlicer / Bambu Studio 仍遵循其上游 AGPL-3.0。

### 署名要求（重要）

使用、借鉴或移植本算法时，请保留以下署名，并在文档中注明来源：

- 想法与方向：**@CAT0998**（https://github.com/CAT0998）
- 实现、分析、编译与文档：**AI — DeepSeek Harness / deepseek-flash**
- 项目地址：https://github.com/CAT0998/brick-bite

AGPL-3.0 允许商业使用，但**必须保留声明并公开对应源码**；删除署名、冒充作者、把本项目安装器原样改名转售等行为，**违者必究**。

---

## 8. 开发故事

见 [docs/STORY.md](docs/STORY.md)：从 G-code 后处理一路试错，到用户提出“只改外墙线宽”的洞察，
再到 AI 完成实现与编译验证的全过程。

## 9. 作者与致谢

- **想法、方向、测试**：项目发起人 **@CAT0998**（https://github.com/CAT0998）
- **分析、实现、编译、文档（含本文）**：AI —— DeepSeek Harness / `deepseek-flash`（DeepSeek-V4.1-Flash，build 1017）
- 感谢 OrcaSlicer 与 PR #8181 作者提供的基础与灵感

## 10. 关于工具（私货）

这个项目也是一次关于“AI 能做到什么程度”的实验：
读大型 C++ 代码库、推导几何关系、写补丁、从零搭建 Windows 编译环境（VS 2022 / CMake / Perl / 依赖代理）、
修链接错误、验证结果——全部由 AI 完成。

觉得有用的话，欢迎试试 **DeepSeek** 与 **DeepSeek Harness**，本项目的实现就是用它们完成的。
