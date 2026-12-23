# MR2FLY 專案現況

更新日期：2026-12-23。開工先讀本檔，再依工作內容讀下方列出的文件。

本檔只寫現況：狀態改變時直接改寫，不往上疊加。2026-07 至 2026-11-25 的完整紀錄在 `Docs/History/CONTEXT_2026-07_to_2026-11.md`，內容多已被取代，只在追查原因時搜尋，不必通讀。

## 目前狀態

- 遊戲名稱：**Operation: Rotor**。第一人稱自殺式無人機模擬，電腦與 Meta Quest 3 共用同一場景。
- 主場景：`Assets/MR2FLY/Scenes/BattlefieldMission.unity`；結算：`MR2FLY_Result.unity`。Build Settings 只有這兩個。`CesiumPreview`、`QuestDev`、`QuestDev_NPCPrototype` 為舊版開發場景。
- 玩法：每局從 10 種作戰任務隨機抽 4 種；玩家選任務與無人機起飛點。敵方完成任務即失敗。非主要目標的擊殺加分，不再扣誤傷分。
- 無人機：`Assets/MR2FLY/UsedAssets/ReconDrone/Prefabs/_Drone [Quad].prefab`。
- 工具版本：Unity 6000.0.60f1、URP 17.0.4、Unity CLI 固定 `1.0.0-beta.13`，未經使用者同意不升級。

### 尚未完成或驗證

- Quest 3 實機：HUD 與面板的距離和可讀性、記憶體（曾因記憶體不足閃退，已降載）、效能、暈眩。細節見 `Docs/QUEST3_DEVELOPMENT.md`。
- Quest 與電腦各 20 分鐘的舒適性驗收。
- 慣性飛行的手感調校。
- 人物腳部在少數陡坡會陷入地面，使用者 2026-11-25 決定先不修。

## 操作（預設值，鍵盤與手把可在設定中重新綁定）

| 功能 | 鍵盤 | 一般手把 | Quest 3 Touch |
| --- | --- | --- | --- |
| 起飛／降落 | `T`／`G` | A／B | A／B |
| 前後左右 | `WASD` | 左搖桿 | 左搖桿 |
| 視線方向 | 滑鼠 | 右搖桿 | 頭部；右搖桿左右為快速轉向 30° |
| 上升／下降 | `Space`／`Left Ctrl` | RB／LB | 右握把／左握把 |
| 俯衝攻擊 | 按住 `Left Shift` | 按住 RT | 按住右扳機 |

來源：`MR2FLYControls.cs`、`MR2FLYQuestGamepad.cs`。

## 飛行參數

有效值依序由「場景 > Prefab > 程式預設值」決定。改數值前先查來源，不以本表為準。

| 參數 | 2026-12-23 的值 | 來源 |
| --- | --- | --- |
| 一般速度 | 27.7778 m/s（100 km/h） | 無人機 Prefab |
| 俯衝速度／加速度 | 33.3333 m/s（120 km/h）／38 m/s² | 主場景的 `MR2FLYBattlefieldMission` |
| 升降／降落速度 | 10／5 m/s | 無人機 Prefab |
| 慣性模型 | 傾角 55°、放開煞車 0.35、阻力 0.008、垂直加速 12 | `MR2FLYDroneController.cs` 預設值 |

一般飛行已改用慣性模型。Prefab 中殘留的 `acceleration: 50` 已無作用；Rigidbody 阻尼由程式設為 0。

## 仍有效的決策

| 決策 | 原因 |
| --- | --- |
| 兩個平台的暈眩防護是硬性驗收條件 | 使用者確認兩個平台都會不適；規則見 `Docs/QUEST3_DEVELOPMENT.md` |
| Rigidbody 鎖定物理旋轉，只有模型 `Root` 做視覺傾斜；`FPSView` 不跟隨機身 | 避免鏡頭翻覆與晃動 |
| 只啟用一個 `OVRCameraRig`，放在 `FPSView` 下；暫時關閉 Position Tracking | 避免追蹤衝突與高度偏移；6DoF 校準待做 |
| 機身使用 `DroneBody` Layer，第一人稱鏡頭不顯示 | 不影響其他鏡頭 |
| 落地後改為 Kinematic | 避免抖動與碰撞音效連發 |
| 每種任務只有一個主要目標 | 自殺式無人機一擊就結算 |
| 擊殺回放用撞擊點旁的現場鏡頭，不切視角 | 使用者試玩後決定；第三人稱版已作廢 |
| NPC 對話用本機台詞庫，不接 AI 模型 | 使用者決定 |
| 坦克維持約兩倍尺寸 | 使用者偏好有份量 |
| 南入口不放營房與寢帳；動態草關閉 | 使用者決定；動態草為效能考量 |
| 道路只保留原主路、西包抄、東高地、渡口、河岸五線；橋用 36m 木橋模組 | 使用者否決寬灰橋與寬泥土路 |
| 遊戲素材先預覽、經使用者同意再採用 | 使用者要求 |

授權提醒：

- `YOLOv8n` 系列模型為 AGPL-3.0，公開發行前須開源或購買授權。
- Freesound #810922 為 CC BY 4.0，發行時須標示作者，見 `Gameplay/Audio/Boundary/RadioFX/CREDITS.txt`。

## 開發注意

- 取地面高度用 `mission.BattlefieldTerrain`，不要用 `Terrain.activeTerrain`（會拿到外圍遠景地形）。
- Play 中不要修改程式，重新編譯會造成物件狀態遺失與假錯誤。
- Editor 開著時不能對同一專案執行批次建置。
- 重跑 `MR2FLYBattlefieldSetup.BuildAppearances` 會把任務目標蓋回舊外貌。
- 開啟 Editor 可能刪除 `Assets/StreamingAssets/RuntimeActionBindings.json`。
- Inspector 可調欄位都要有中文 Tooltip。

## 相關文件

| 主題 | 位置 |
| --- | --- |
| Quest 3、舒適性、建置 APK | `Docs/QUEST3_DEVELOPMENT.md` |
| 主選單與改名 | `Docs/UI_Design/2026-11-25/主選單與改名.md` |
| 開場過場與字型 | `Docs/UI_Design/2026-11-09/開場過場與介面字型.md` |
| UI 設計系統 | `Docs/DesignSystem/README.md` |
| 載具防穿模與卡住 | `Docs/NPC/2026-11-26-載具防穿模與卡住.md` |
| 地圖外圍、飛行範圍與防空飛彈 | `Docs/Environment_Audit/2026-11-08/地圖外圍遠景與飛行範圍.md` |
| 營地布局 | `Docs/Environment_Audit/2026-11-06/三營套用南營樣板.md` |

## 紀錄規則

每完成一個關鍵步驟，改寫本檔的現況，並把以下過程紀錄寫進 `Docs/History/`（每次一個檔案，檔名以日期開頭；已有專題文件時寫在專題文件即可）：

1. 本次目標與成功標準。
2. 實際修改檔案與功能結果。
3. 使用的工具、關鍵命令與驗證結果。
4. 最終決策、被放棄方案與原因。
5. 已知限制、回歸風險與未完成項目。

只有在使用者確認後才更新下一步計畫。使用者說「告一段落」時，將目前階段標記為完成或暫停，並移除已失效的臨時假設。
