---
version: alpha
name: MR2FLY-Tactical-HUD
description: MR2FLY 無人機搜索任務的介面設計系統。以專案現行「霧黑／暖白／戰術黃」情報介面為基底，吸收現代軍事射擊遊戲（決勝時刻系列一類）的 HUD 語言——高對比壓縮大寫字、邊緣漸層取代實心框、即時回饋浮字、擊殺確認標記、任務簡報式結算——但維持「稀疏、讓玩家看清人物外貌」的核心原則。

colors:
  # ── 基底（取自 MR2FLYBattlefieldUI.cs 現值）
  bg-night: "#0E1317"          # Background (.055,.075,.09)
  surface: "#171F22F7"         # Surface (.09,.12,.135,.97)
  surface-selected: "#292B1DFA" # 選中卡片 (.16,.17,.115,.98)
  hairline: "#5C686ECC"        # Line (.36,.41,.43,.8)
  ink: "#E8EDE8"               # White (.91,.93,.91)
  ink-muted: "#9EA8AB"         # Muted (.62,.66,.67)
  # ── 強調
  tac-yellow: "#E6BE36"        # Yellow：唯一主強調色（計時、目標、選取、主按鈕）
  warn-red: "#D9665C"          # Red：扣分、失敗、傷亡
  strike-red: "#F22633"        # 俯衝準星（MR2FLYBattlefieldUI.strikeReticleColor）
  damage-red: "#D9140F"        # 機體受損（MR2FLYDroneDamageFeedback.HitRed）
  confirm-green: "#8FB599"     # 結算成功圈 (.56,.71,.6)
  ink-on-yellow: "#171409"     # 黃底按鈕文字
  # ── 光學層（取自 MR2FLYDroneOptics.cs）
  optic-cyan: "#9ED9FF"        # 掃描圓環
  optic-orange: "#DB6B33"      # 名牌邊線系
  lens-tint: "#DBE0D6"
  # ── 新增（借鑑軍事射擊 HUD）
  scrim-edge: "#0E1317B3"      # 角落漸層遮罩終點色（70%）
  hit-white: "#FFFFFF"         # 命中／擊殺確認閃白

typography:
  # 字型全數來自 MR2FLYFonts.cs（SIL OFL）
  display-title:   { fontFamily: "Big Shoulders Stencil Display Black", fontSize: 96px, use: "遊戲標題、結算大標英文" }
  wordmark:        { fontFamily: "Saira Expanded Black", fontSize: 46px, letterSpacing: 4px, use: "MR2FLY 字標" }
  heading-zh-xl:   { fontFamily: "Noto Sans TC Black", fontSize: 80px, use: "結算狀態（任務完成／未完成）" }
  heading-zh:      { fontFamily: "Noto Sans TC Black", fontSize: 28-42px, use: "面板標題、目標名" }
  body-zh:         { fontFamily: "Noto Sans TC Medium", fontSize: 20-24px, use: "特徵、說明" }
  label-cap:       { fontFamily: "Saira Condensed Bold", fontSize: 22-24px, letterSpacing: 2px, case: upper, use: "英文眉標 TGT / HULL / AREA OF OPERATIONS" }
  numeric:         { fontFamily: "Chakra Petch SemiBold", fontSize: 18-40px, use: "計時、角度、%、分數" }
  numeric-hero:    { fontFamily: "Chakra Petch SemiBold", fontSize: 88px, use: "總分" }
  mono-micro:      { fontFamily: "Share Tech Mono", fontSize: 14-17px, use: "座標、刻度、掃描讀數" }

type-scale: { micro: 18, caption: 22, body: 24, title-sm: 28, title: 32, title-lg: 40, display-sm: 46, display: 54, hero: 80, hero-num: 88 }   # 鎖定 10 階，詳見 docs/DesignSystem/02-元件.md
spacing: { unit: 4px, scale: [4, 8, 12, 16, 24, 32, 48, 72], safe-margin: 48px }
shape:  { chamfer: 10px, corner-bracket: 28x3px, hairline: 1px, reticle-stroke: 1.5-2px, radius: 0 }
canvas: { reference: 1920x1080, scaler: "CanvasScaler Expand" }
---

# MR2FLY Tactical HUD 設計系統

## Overview

**一句話**：情報桌上的黑灰黃面板（部署／結算）+ 戰場上幾乎隱形的飛行 HUD。

- **來源 A（現況）**：`MR2FLYBattlefieldUI.cs`、`MR2FLYTacticalGraphic.cs`、`MR2FLYDroneOptics.cs`、`MR2FLYFonts.cs` 與 `docs/UI_Design/` 三輪紀錄。特徵：切角面板、黃色角括號、中英雙語標題（中文主、英文 Muted 眉標）、開放式準星、上方羅盤、掃描圈名牌。
- **來源 B（借鑑）**：現代軍事射擊遊戲 HUD 的通用語言，只取「原則」不取任何官方素材／標誌／字型：
  1. 資訊貼四角，中央只留準星，**用邊緣漸層而不是實心框**承托文字。
  2. 壓縮大寫英文 + 粗數字，字距加寬，讀秒級辨識。
  3. **事件驅動浮現**：平時安靜，事件發生時才彈出（命中標記、加減分浮字、提示條），1–2 秒後淡出。
  4. 擊殺確認 = 短促白色 X 標記 + 音效；分數以「+100」類浮字在準星旁升起。
  5. 結算是「任務後簡報」：大狀態字 → 逐列統計逐一跳入 → 總分最後落定。
- **不借鑑**：彈藥／血條／小地圖透視、自動鎖定標記、敵我紅點、大量常駐數字。這些會破壞「靠外貌辨認目標」的玩法（延續 2026-10-28 決策）。

## Colors

### 角色分配
| Token | 用途 | 規則 |
|---|---|---|
| `tac-yellow` | 計時、目標資訊、選取、主按鈕、加分 | **每畫面最多 3 處**，黃色就是「看這裡」 |
| `warn-red` | 扣分、失敗、誤傷 | 只用於負面事件，不做裝飾 |
| `strike-red` | 俯衝準星 | 只在 `IsStrikeMode` 時出現 |
| `ink` / `ink-muted` | 主文字／英文眉標、次要讀數 | 英文眉標一律 Muted |
| `optic-cyan` | 光學掃描層 | 只屬於鏡頭層，不進入面板層 |
| `confirm-green` | 成功狀態 | 只在結算 |

### 層級
- **面板層**（部署、結算、目標卡）：`surface` + `hairline` 邊 + 黃角括號。
- **飛行 HUD 層**：預設**無底框**，文字靠 `scrim-edge` 角落漸層 + 1px 暗描邊（現行 Outline `#00050ABF`）。目前飛行的計時／HULL／目標卡仍是 `surface` 實底，列為遷移項目。
- **光學層**：暗角、掃描線、cyan 圓環，永遠在 HUD 文字之下。

## Typography

- 中文永遠用 Noto Sans TC（Black 標題／Medium 內文）；英數用 Saira Condensed（標籤）或 Chakra Petch（數值）。**不要用英文字型排中文**。
- 雙語標題公式：`[中文 Heading] [英文 label-cap, ink-muted]`，例：「目標 TGT」「目標識別 TARGET ID」。
- 數值一律等寬意識：計時固定 `00:00.0`、角度 `000°`、百分比右對齊，避免跳動。
- 英文標籤全大寫、字距 +2px；中文不加字距。
- 按鈕文字中文字間加空格（現行 `string.Join(" ", …)`），深色字 `#171409` 壓在黃底。

## Layout

- 參考解析度 1920×1080，安全邊距 48px；飛行 HUD 只用四角 + 頂中（羅盤）+ 正中（準星）。
- **飛行 HUD 區域圖**
  - 左上：任務計時（主）、HULL（次）
  - 頂中：羅盤（Y≈490，無底）
  - 右上：目標卡（照片 + 2 項特徵）
  - 正中：準星 + 掃描圈；**事件浮字區**為準星右上 60–120px
  - 左下：操作提示一行（Muted 80%）
  - 右下：保留給事件提示條（新增），平時空
- 部署畫面：左地圖（1060×840）＋右目標卡清單（730 寬）；結算：中央簡報單。

## Elevation & Depth

不用投影陰影堆疊深度，改用三種手段：
1. **切角**（`chamfer 10px`）與 1px 髮線框。
2. **黃角括號**標示「焦點容器」。
3. **角落漸層遮罩**（新增）：從螢幕角落 `scrim-edge` 到透明，半徑約 520px，取代飛行中的實心面板。

## Shapes

- 圓角 0；所有矩形使用 `MR2FLYTacticalGraphic` 切角（Panel）。
- 圓形只留給：部署區域圈、掃描圈、結算狀態圈。
- 準星：開放式（中心點、菱形括號、左右刻度、上下短線），永不封閉成完整圓。
- 新增 **斜切條（Slash Bar）**：右側 15° 斜切的條狀底，用於事件提示條與結算逐列，是借鑑軍事射擊 UI 的主要新形狀；只在事件／結算出現。

## Components

### 既有（保留）
| 元件 | 來源 | 規格 |
|---|---|---|
| Panel / Frame | `MR2FLYTacticalGraphic.Panel` | surface + hairline，切角 10 |
| Corner Brackets | `Corners()` | tac-yellow，28×3 |
| Accent Tick | `Accent()` | 標題左上黃短條 28×3 |
| Primary Button | `Button()` | 黃底深字＋右側「›」；hover 1.1、pressed .74 |
| Appearance Card | 部署清單 | 序號 Numeric Muted、選中 `surface-selected` |
| Mission Clock / HULL | 飛行左上 | Numeric 40 黃 |
| Target Dossier | 飛行右上 | 照片 132×190 原色、特徵 24 |
| Compass | `BuildCompass()` | 5° 細刻、45° 標籤、黃中心指標、無底 |
| Flight Reticle | `FlightReticle` | 白→strike-red，速度收束，倍率 1.4 |
| Scan Ring / Name Tag | `MR2FLYDroneOptics` | cyan 35%、停留後出名牌 |
| Map Location Label | `MR2FLYMapLocationLabel` | 依序彈跳、hover 變黃 |

### 新增（借鑑，尚未實作）
| 元件 | 行為 | 觸發來源 |
|---|---|---|
| **Confirm Marker** | 回放撞擊時刻，在每位陣亡者螢幕位置出現 X：目標黃、誤傷 warn-red；.12s 放大→停 1.2s→.35s 淡出 | 回放 `ApplyBlast` 時刻（撞擊後飛行 HUD 已隱藏，不能放準星上） |
| **Score Popup** | Confirm Marker 右上浮字「+100 目標確認」黃／「-30 誤傷」warn-red，上升 24px；多筆垂直堆疊 | 同上 |
| **Event Toast** | 右下斜切條：左 4px 色條 + 中文訊息 + 英文眉標，滑入 0.18s、停 2s、滑出 | 目標出現在掃描圈、HULL 低於 30% 等 |
| **Edge Scrim** | 四角徑向漸層，取代飛行實心面板 | 常駐（飛行） |
| **Damage Vignette** | 受損時畫面邊緣 warn-red 脈衝 0.4s | 已有 `MR2FLYDroneDamageFeedback`，統一用此色 |
| **After-Action Rows** | 結算統計逐列以斜切條滑入，間隔 0.15s，總分最後以數字滾動落定 | 結算 |

## Motion

| 名稱 | 時長 | 曲線 | 用途 |
|---|---|---|---|
| snap | 0.12s | ease-out | 命中標記、選取 |
| slide | 0.18s | ease-out-cubic | 提示條、結算列 |
| fade | 0.35s | linear | 浮字、標記消失 |
| settle | 0.6s | ease-out-expo | 總分滾動 |
| bounce | 依 `MR2FLYMapLocationLabel` | — | 地名 |

- 動畫一律用 `Time.unscaledDeltaTime`（結算可能暫停）。
- Quest／XR：關閉周邊模糊與畫面閃爍類效果（延續 11-03 舒適限制）；浮字改為世界空間時距離固定 2m。

## Do's and Don'ts

### Do
- 先問「這個資訊玩家此刻需要嗎？」不需要就事件觸發，不常駐。
- 黃色當作指向，紅色當作代價。
- 中文主、英文副；數字用 Chakra Petch。
- 新增可調數值一律 `[Tooltip("中文說明")]`。

### Don't
- 不使用任何決勝時刻官方標誌、字型、圖示、音效或配色樣張；只借鑑版面原則。
- 不加透視敵人標記、自動鎖定、小地圖紅點——會讓外貌辨認失去意義。
- 不在飛行畫面加第二個主強調色。
- 不用圓角、投影或玻璃擬態。

## Responsive Behavior

- PC 優先：CanvasScaler Expand，16:9 為基準；21:9 時四角元件貼齊安全邊距，中心不動。
- 最小字級 18px（1080p）；操作提示可低至 20px Muted。
- Quest：另行驗收（世界空間、舒適性），本文件不宣稱已適配。

## Iteration Guide

1. 新色先加入本檔 `colors`，再進程式；程式內色值應與此表一致。
2. 建議下一步把 `MR2FLYBattlefieldUI` 的 7 個 `static readonly Color` 抽成共用 `MR2FLYPalette`（與 `MR2FLYFonts` 對稱）——**尚未授權實作**。
3. 新增元件依序：Confirm Marker + Score Popup → After-Action Rows → Edge Scrim → Event Toast（依玩法回饋價值排序）。
4. 完整稽核、元件文件與擴充規格見 `docs/DesignSystem/`。
