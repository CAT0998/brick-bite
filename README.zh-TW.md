# 磚砌咬合 Brick Bite

**逐層交替首圈半寬偏移 · 磚砌式 Z 軸堆疊交錯咬合演算法**
—— 一個用於 FDM 切片的牆體層間增強演算法，以補丁形式提供給 OrcaSlicer / Bambu Studio。

> **重要聲明：本倉庫的全部內容（程式碼、分析、文件、編譯腳本）均由 AI Agent 產生。**
> 具體為 **DeepSeek Harness 上的 `deepseek-flash`（DeepSeek-V4.1-Flash，build 1017）**。
> 人類專案發起人**只負責提供想法與方向**——「不改路徑，只改首圈外牆線寬來平移整組內牆」。
> 研究、數學推導、實作、編譯、除錯與文件全部由 AI 完成。
>
> 免費開源，允許商業使用；**任何人不得就本演算法申請專利以牟利或壟斷**。

---

## 0. 多語言 / Multilingual

- **文件**：[简体中文](README.md) · [English](README.en.md) · 繁體中文（本檔案）
- **安裝程式**：自動跟隨系統語言——簡體中文 → 簡體，繁體中文（台灣/香港/澳門）→ 繁中，其他語言 → English；
- 安裝程式介面左下角可**隨時手動切換** 簡體 / 繁體 / English；
- 也可用環境變數強制指定：`set BRICKBITE_LANG=tw`（可選 `zh` / `tw` / `en`）。

---

## 1. 它解決什麼問題

FDM 列印件在 Z 方向最弱：同一位置逐層堆疊的牆，層與層之間的接縫完全對齊，受力時沿接縫開裂。

業界已知的緩解思路叫 **「磚砌層 / 交錯牆（Brick Layers / Staggered Perimeters）」**：讓相鄰層的牆在水平方向錯開，像砌磚一樣互相咬合。

**Brick Bite 的做法不同：一行幾何關係解決全部問題。**

---

## 2. 核心原理

設模型邊界為 `B`，外牆線寬 `w₀`，內牆線寬 `w₁`。

```
第 0 圈（外牆）：中心線 = B − w₀/2            ← 外表面始終貼在 B
第 1 圈（內牆）：中心線 = B − (2·w₀ + w₁)/2
```

隔層把 `w₀` 換成 `0.5·w₀` 之後：

- 外牆中心線內移 `w₀/4`，外表面仍然齊平；
- 第 1 圈中心線變為 `B − (w₀ + w₁)/2`，整體橫移 `w₀/2`；
- 於是相鄰兩層的牆縫正好錯開半個線寬。

**不需要多邊形偏移、不需要額外掃描線，只改那一圈的擠出寬度。**

### 兩種模式

| 模式 | 效果 |
|---|---|
| Half（0.5w ↔ w） | 奇數層外牆 0.5×，偶數層 1× |
| Wide（0.5w ↔ 1.5w） | 奇數層 0.5×，偶數層 1.5× |

設定位置：**工藝 → 強度 → 牆 → Brick wall mode**

---

## 3. 安裝

**目前 OrcaSlicer 原始碼補丁支援 v2.5.5；最新穩定版 Bambu Studio 02.09.02.65 的原生增強已隨 Shell v1.7.1 發布包提供。**

1. 到 [GitHub Release](https://github.com/CAT0998/brick-bite/releases) 下載安裝程式 zip：
   - `BrickBite-OrcaSlicer-2.5.5-Windows-x64.zip` → OrcaSlicer **v2.5.5** 自包含增強執行包（目前，解壓即用）
   - `BrickBite.Shell-Setup-1.7.1.exe` → Bambu Studio **02.09.02.65** 原生增強與 Shell 安裝器（目前）
   - `BrickBite-Installer-2.5.2`、`BrickBite-Bambu-Installer-02.09.02.62` 保留為歷史版本
   - 舊版本（`BrickBite-Installer-2.4.2`、`BrickBite-Installer-2.3.2`）保留給對應舊版使用
2. 解壓後雙擊安裝程式，選擇你的 OrcaSlicer / Bambu Studio 目錄；
3. 原檔案會備份為 `*.brickbite.bak`，支援一鍵還原。

安裝程式支援 **簡體中文 / 繁體中文 / English**，自動辨識系統語言，也可在介面中手動切換。

### 從原始碼套用補丁

補丁以官方 tag 原始碼為基準，`git apply -p1` 可直接套用：

```bash
# OrcaSlicer v2.5.5
git clone https://github.com/OrcaSlicer/OrcaSlicer -b v2.5.5 --depth 1
cd OrcaSlicer && git apply -p1 /path/to/brick_bite_2.5.5.patch

# Bambu Studio 02.09.02.62（歷史原始碼補丁）
git clone https://github.com/bambulab/BambuStudio -b v02.09.02.62 --depth 1
cd BambuStudio && git apply -p1 /path/to/brick_bite_bambu_02.09.02.62.patch
```

舊補丁（`brick_bite_2.4.2.patch`、`brick_bite_bambu.patch`、`brick_bite.patch`）保留，僅供對應舊上游使用。
編譯步驟見 [`docs/BUILD.md`](docs/BUILD.md)；Bambu Studio 的 Windows 建置入口是 `build_win.bat`。

v1.3.0 起的補丁會把首圈線寬夾在 `1.25 × 層高` ~ `2.4 × 噴嘴直徑` 之間，OrcaSlicer 版另外在螺旋（花瓶）模式下自動跳過。

---

## 4. 已驗證

- 依賴全部編譯通過（OCCT / OpenVDB / wxWidgets / Boost / OpenCV 等）
- 主程式可正常啟動
- `BambuStudio.dll` 內含補丁字串，選項在介面正常顯示
- 安裝程式的替換、雜湊校驗、備份、還原邏輯測試通過

---

## 5. 授權與致謝

- 授權：AGPL-3.0（與上游一致）
- 想法與方向：[@CAT0998](https://github.com/CAT0998)
- 實作、分析、編譯、文件：AI — DeepSeek Harness / `deepseek-flash`
- 專案：https://github.com/CAT0998/brick-bite

使用、移植或借鑑本演算法時，請保留上述署名。
