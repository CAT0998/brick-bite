# Brick Bite v1.3.2

> 本次是**功能更新**：砖砌咬合新增「保留原本外墙」选项，Bambu Studio 版界面文字改为中文。

## 新功能：保留原本外墙（错位从第几圈开始）

工艺 → 强度 → 墙 → **砖砌咬合：首圈半宽交替 (Brick bite)** 下方新增两项：

| 选项 | 默认 | 说明 |
|---|---|---|
| **保留原本外墙** | 勾选 | 勾选后最外若干圈外墙保持原有线宽不变，交错线宽只出现在更内圈的墙上，外表面不受影响 |
| **保留外墙层数** | 1 | 保留几圈原始外墙；1 = 第 1 圈原样、从**第 2 圈**开始交错，2 = 从第 3 圈开始，0 = 不保留（等同旧行为，改最外圈） |

- 勾选后「保留外墙层数」才会显示；「砖砌咬合」为「无」时两项都隐藏。
- 取消勾选即回到 v1.3.1 的行为（最外圈交替 0.5w / 1.0w 或 1.5w）。

### 实测（Bambu Studio 02.09.02.62，0.4 喷嘴 / 0.2 层高 / 2 圈墙）

同一模型、同一份 G-code 分析脚本，逐层统计墙线宽：

```
保留原本外墙 = 关：
  L2 outer={0.25} inner={0.45}
  L3 outer={0.42} inner={0.45}
  L4 outer={0.25} inner={0.45}      ← 外圈在交替（旧行为）

保留原本外墙 = 开，保留 1 层：
  L2 outer={0.42} inner={0.25}
  L3 outer={0.42} inner={0.45}
  L4 outer={0.42} inner={0.25}      ← 外圈恒定 0.42，第 2 圈在交替
```

## 界面文字改为中文

Bambu Studio 版此前显示英文（`Brick bite: alternating first-ring half width` / `Off` / `Half` / `Wide`），
现已与 OrcaSlicer 版统一为中文：

- 砖砌咬合：首圈半宽交替 (Brick bite)
- 无 / 半宽交替 (0.5w ↔ w) / 宽窄交替 (0.5w ↔ 1.5w)
- 保留原本外墙 / 保留外墙层数

## 实现要点

- `PerimeterGenerator` 新增 `brick_ring`（哪一圈做交替线宽）、`brick_width`、`brick_flow`、`brick_mm3_per_mm`。
- **Classic** 引擎：在生成该圈时把 inset 距离加上 `(w_brick - w_nominal)/2`，让该圈外侧面保持不动、内圈整体横移；该圈的挤出宽度由 `traverse_loops` 按环序号取 `brick_flow`。
- **Arachne** 引擎（Bambu 默认）：分两段生成——先用原参数生成外侧 N 圈，再用砖砌线宽作为「第一圈」从内侧边界继续生成剩余墙，`inset_idx` 顺延。
- 螺旋花瓶模式下仍跳过（连续外墙不能被逐层改宽）。

## 变更文件

`brick_bite_bambu_02.09.02.62.patch`、`brick_bite_2.5.2.patch` 均已更新（各 6 个文件：
`PerimeterGenerator.cpp/.hpp`、`PrintConfig.cpp/.hpp`、`Preset.cpp`、`Tab.cpp`）。

## 说明

- Bambu Studio 安装包已用新构建重新打包（`BrickBite-Bambu-Installer-02.09.02.62.zip`）。
- OrcaSlicer 的补丁已同步该功能，但 **OrcaSlicer 安装包仍是 v1.3.1 的构建**（尚未重新编译验证），
  下一版会用同一份补丁重编 Orca 并替换安装包。
