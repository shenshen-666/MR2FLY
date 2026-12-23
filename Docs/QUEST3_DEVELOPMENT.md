# MR2FLY — Meta Quest 3 開發基準

## 專案架構

- Unity 6000.0.60f1 與 Android Build Support
- Universal Render Pipeline（URP）17.0.4
- Input System 1.14.2
- XR Plug-in Management 4.5.3
- OpenXR 1.15.1
- Meta XR All-in-One SDK 83.0.1
- Meta XR Core SDK、Interaction SDK、MR Utility Kit、Audio SDK 等 Meta 套件

本專案採用 **Meta XR SDK + OpenXR**，並參照 `D:\UNITY\MR` 的 Quest 3 環境設定。舊專案只用於唯讀比對，沒有複製其中的遊戲物件或內容。

不要再加入 XR Interaction Toolkit、XR Hands、Unity Meta OpenXR 或舊版 Oculus XR Provider，以免同時存在兩套 Rig、輸入或 OpenXR 功能設定。

## 已建立的開發場景

主要遊玩場景（電腦版與 Quest 版相同）：`Assets/MR2FLY/Scenes/BattlefieldMission.unity`，`MR2FLY > Meta Quest 3 > Build Development APK` 會建置它與 `MR2FLY_Result.unity`。`CesiumPreview.unity`、`QuestDev.unity` 為舊版開發場景。

場景包含：

- Meta OVRCameraRig
- Meta Interaction SDK Comprehensive Rig
- 左右 Touch 控制器與手部追蹤錨點
- 測試地板、方向光與參考方塊

專案已設定 Quest 2、Quest Pro、Quest 3 與 Quest 3S 裝置支援；控制器、手部追蹤、Passthrough、Scene、Anchor、Body 與 Eye Tracking 的能力也已寫入 Meta 專案設定。實際使用權限仍應依遊戲功能需求調整。

## Quest 3 頭部追蹤與舒適性

- Quest 模式使用無人機 `FPSView` 下方唯一的 `OVRCameraRig`，實際顯示視角由 `CenterEyeAnchor` 相機負責。
- `useRotationTracking` 必須保持啟用，讓玩家轉頭、抬頭或低頭時，遊戲視野立即跟隨 Quest 3 頭戴裝置。
- `usePositionTracking` 目前保持關閉，避免 Floor Level 追蹤把玩家的實際頭部高度疊加到 `FPSView`，導致視角跑到無人機上方。這只是暫時配置，不是舒適性的最終方案；後續應以初始 HMD 位姿校準或重新置中，讓初始視點對準 `FPSView`，同時恢復相對頭部位移追蹤。
- 頭部旋轉仍直接控制觀看方向；Quest 左搖桿向前時會沿 `CenterEyeAnchor` Forward 飛行。攻擊飛行會以低反應速度持續追向頭部視野中央，但不限制或延遲頭部 Camera；沒有前進或攻擊狀態時，轉頭只改變視野，不會自行推動無人機。
- 場景不可同時啟用第二個 `OVRCameraRig`，否則可能出現追蹤來源衝突、視角不更新或多個 `MainCamera`。
- 每次建立 Quest APK 後都要在實機測試左右轉頭及上下抬頭，確認畫面沒有固定、延遲或突然跳回正前方，而且視角位置仍固定在 `FPSView`；這是降低 VR 暈眩感的重要驗收項目。

## Quest 3 與電腦暈眩防護（硬性設計需求）

降低 Quest 3 的 VR 暈眩與電腦版的模擬器暈眩，都是本專案的核心驗收條件，不是可延後處理的視覺優化。往後任何攝影機、飛行控制、碰撞、特效或效能改動，都必須在 Quest 3 與電腦兩種模式分別確認，不會增加視覺與身體感受之間的不一致；只要任一平台的遊玩測試明顯增加不適，該功能就不算完成。

### 攝影機規則

- Quest 頭部旋轉必須 1:1、低延遲地套用到視角，不可加入平滑延遲、回正動畫、鏡頭晃動或獨立於頭部的視角旋轉。
- 第一人稱攝影機基準點跟隨無人機位置，但飛行控制不得強迫旋轉 XR Camera。機身朝向只在模型 `Root` 上視覺呈現，`FPSView` 不跟隨機身俯仰、翻滾、震動或碰撞反作用，必須維持此結構。
- 禁止使用改變 XR Camera `fieldOfView` 的方式製作衝刺、縮放或速度感。Quest 的雙眼投影由 XR Runtime 控制，執行時改變 FOV 可能造成視覺不一致；若需要變焦，應顯示在獨立的 Render Texture 螢幕，而不是改變玩家頭戴視野。
- 電腦模式的 FOV 會影響舒適度，但不是唯一原因。目前垂直 FOV 約為 `60°`，屬於正常起點；後續應提供靜態可調 FOV，並以不同螢幕尺寸及觀看距離測試。飛行期間不得自動縮放或快速改變 FOV。
- Near/Far Clip Plane 只用來避免近距離穿模與改善深度精度，不得當成治療暈眩的主要手段。Far Plane 應維持在場景真正需要的最短距離。
- 長期目標是保留完整 6DoF 頭部追蹤，同時把玩家的初始頭部位置校準到 `FPSView`；不可直接套用未校準的 Floor Level 高度，也不可把永久關閉位置追蹤視為最終解法。
- 第一人稱已刻意不顯示無人機本體，因此 Quest 與電腦畫面都應提供不跟著加速度搖晃的準星或水平儀。Quest 準星固定在頭部視野中央；PC 攻擊準心可以受滑鼠拉動，但它是 Screen Space UI，不接受碰撞或機身震動。

### 飛行與轉向規則

- 平滑人工移動、垂直升降與視線導向飛行是兩種平台共同的主要暈眩風險。目前 `BattlefieldMission` 一般水平飛行為 `27.7778 m/s（100 km/h）`、攻擊俯衝為 `33.3333 m/s（120 km/h）`，必須在 Quest 3 與電腦上分別重新測試；這兩個數值是軍用 FPV 模擬手感基線，不代表已通過舒適性驗收。
- PC 使用滑鼠旋轉 `FPSView`；按 `W` 時沿相機完整 Forward 前進，因此抬頭或低頭會改變垂直航向。Quest 左搖桿向前時沿頭部完整 Forward 前進。`Q/E` 與目標鎖定已移除，Rigidbody 鎖定所有物理旋轉，機身模型另外朝飛行方向轉。
- 只有按住 `Left Shift`／Quest 右手食指扳機時才啟用 120 km/h 且碰撞即爆炸的攻擊狀態；放開後立即退出攻擊狀態並回到最高 100 km/h 的一般飛行控制，不讀取敵人 Transform，也不把 Rigidbody 速度瞬間歸零。若仍有一般移動輸入，控制器會依既有加速度回到一般速度；沒有輸入時則自然減速。
- 目前靈活度基線為慣性模型（傾角上限 `55°`，水平推力約 `14 m/s²`）、垂直速度 `10 m/s`、模型最大視覺傾斜 `18°`；攻擊加速度 `38 m/s²`、方向反應 `2.4`、最大導引角 `45°`。這些數值用於呈現輕型 FPV 的快速反應，不代表特定軍規機型的精確飛控模型。
- PC 攻擊時滑鼠改為拉動可自動回正的浮動準心，無人機以加速與低反應速度追向準心；PC Camera 平滑跟隨實際航向，準心回正或放開攻擊鍵後不會跳回攻擊起點。Quest 攻擊時不使用 PC 的浮動準心偏移，無人機持續追向頭部視野中央；轉向慣性只作用於無人機飛行方向，玩家頭部視角仍必須維持 1:1 即時觀看，不得限制、延遲、平滑或由程式強迫旋轉 XR Camera。
- 視線導向會把「觀察」與「轉向」綁在一起，Quest 實機必須特別測試小幅頭部晃動是否造成路徑抖動、頸部疲勞或暈眩。若未通過，優先調低攻擊視線追隨速度或增加可選靈敏度，不可對頭部視角加入延遲。
- 後續兩種平台都必須提供「舒適模式」：較慢的飛行、升降與攻擊速度。這些數值須由實際遊玩測試決定，不可直接覆蓋目前的模擬模式手感。
- 起飛、降落、加速、減速及碰撞不得造成瞬間攝影機位置跳動。碰撞音效可以播放，但不能用鏡頭震動表現撞擊。
- 若降低速度仍不夠舒適，移動或轉向期間可加入可關閉、可調強度的周邊遮罩（Tunneling Vignette）；不得用改變雙眼 FOV 取代遮罩。
- 電腦模式預設關閉 Motion Blur、Head Bob、Camera Shake 與攝影機自動回正；攻擊準心本身可以自動回中央，但 Camera 只平滑跟隨無人機實際攻擊航向。滑鼠／搖桿靈敏度必須可調，避免小輸入造成過快旋轉。

### 效能與畫面規則

- Quest 3 以穩定 90 FPS 為本專案目標，每幀 CPU 與 GPU 總預算為約 `11.1 ms`；任何情況都不得長時間低於 Meta VRC 的 72 FPS 最低要求。
- 電腦模式至少要穩定 60 FPS，並優先支援 90、120 FPS 等高更新率；不得用不穩定的平均 FPS 掩蓋明顯卡頓。
- 穩定的 Frame Timing 比短暫的平均高 FPS 更重要。必須避免執行中 Shader 編譯、資產同步載入、GC 尖峰及反覆啟停物件造成的卡頓。
- 不可使用 On-Demand Rendering 降低 VR 更新頻率；頭部姿態與畫面更新不同步會增加暈眩風險。
- 畫質功能只有在目標平台維持目標幀時間後才能保留；必要時優先降低陰影、透明 Overdraw、後處理與遠距離細節。

### 雙平台舒適性驗收

1. 每個 APK 都要在 Quest 3 實機測試，每個 PC Build 也要以鍵盤滑鼠與控制器各測一次；不可只看 Unity Game View。
2. 兩種平台都依序測試靜止觀察、起飛、前後左右移動、連續轉向、升降、降落及碰撞；Quest 另外測試左右與上下轉頭。
3. 至少連續遊玩 20 分鐘，並在第 5、10、20 分鐘記錄玩家的暈眩程度與發生操作。
4. 同時記錄 FPS、CPU/GPU Frame Time、掉幀與卡頓；不可只記平均 FPS。
5. 若玩家出現明顯噁心、失衡、眼睛疲勞或冷汗，應立即停止測試，並將觸發操作視為未通過驗收。
6. 優先修正順序：攝影機錯位或不必要晃動 → 掉幀與延遲 → 連續旋轉與移動速度 → 碰撞跳動 → 固定視覺參考與周邊遮罩。電腦 FOV 需要測試及可調，但 FOV 與裁切距離都不是唯一解法。

參考基準：[Unity VR 開發舒適性](https://docs.unity3d.com/Manual/VROverview.html)、[Meta Quest 效能與幀時間](https://developers.meta.com/horizon/documentation/unreal/po-perf-opt-mobile/)。

## Quest 3 VR 遊玩適配（2026-11-29）

同一份遊戲在電腦與 Quest 3 上執行；偵測到頭戴裝置（`XRSettings.isDeviceActive`）時自動切換，電腦版行為不變。

### 畫面呈現（`MR2FLYVRPresenter`，自動建立）

- **非飛行階段**（開場過場、主選單、部署、銜接鏡頭、回放、結算）：遊戲的運鏡攝影機不再直接出畫面（改成 URP Overlay 類型，不動 `enabled`），由 VR 呈現鏡頭（Input System `TrackedPoseDriver`）站到它的位置，玩家可自由轉頭觀看 3D 場景。朝向只在切鏡頭（單幀移動 > 4 m 或轉 > 25°）或鏡頭累積偏離 > 70° 時瞬間對準，不做連續旋轉。
- **介面**：所有 Screen Space 畫布自動轉成 World Space，版面仍為 1920x1080 參考像素。
  - 選單類：固定在空間中、玩家正前方略低 6°、距離 2.5 m、1080 高 = 42°。
  - 遠方背景（原 Screen Space Camera 且平面距離 ≥ 10 m，例如主選單背景與全息地球）：背景牆，3D 物件可在其前方。
  - 飛行 HUD：FPV 眼鏡 OSD 式，掛在 `CenterEyeAnchor` 下、距離 2 m、1080 高 = 36°；第一人稱區域中心（準星）對準視野中央，右側監看欄內折 30°。暫停時 HUD 與選單改為固定在空間中。
  - 介面改用 `MR2FLY/VR/UI On Top` 材質（ZTest Always、Overlay 佇列），不會被地面或建築擋住。
- **黑幕**：以 `MR2FLYVR.RegisterFade` 登記的全畫面黑幕，VR 中改為貼在眼前 15 cm 的黑幕，遮住整個視野。
- **VR 中關閉**：鏡頭暗角／掃描線（螢幕像素效果會閃爍）、電影黑邊、俯衝周邊模糊、飛行畫面右側裁切。
- 人形框以與 HUD 對齊的投影鏡頭換算（`MR2FLYVR.HudCamera`）；銜接鏡頭目標框以「眼睛→目標」與面板的交點定位（`MR2FLYVR.TryProjectToCanvas`）。

### 操作（`MR2FLYQuestGamepad`）

Touch 控制器轉成一支虛擬 Xbox 手把，所有選單、部署地圖、暫停、設定與飛行沿用既有手把邏輯，設定中的手把重新綁定同樣適用：

| Touch | 手把 | 飛行中 | 選單中 |
| --- | --- | --- | --- |
| 左搖桿 | 左搖桿 | 移動（沿頭部方向） | 移動選項／準星 |
| 右搖桿左右 | 右搖桿 | 快速轉向 30° | — |
| A / B | A / B | 起飛 / 降落 | 確認 / 返回 |
| X / Y | X / Y | — | 部署地圖：自動選點 / 部署 |
| 右扳機 | RT | 按住俯衝攻擊 | — |
| 右握把 / 左握把 | RB / LB | 上升 / 下降 | — |
| 左手選單鍵 | Menu | 暫停 | — |

- 原本無人機直接讀取 XR 按鍵（右 A/B 升降、左 X/Y 起降）已移除，避免與虛擬手把重複觸發。
- **頭部轉向**：一般飛行沿 `CenterEyeAnchor` 完整方向前進（低頭即下降）；俯衝時無人機持續追向頭部視野中央。VR 中不使用滑鼠／右搖桿平滑轉視角。

### 尚待實機確認

- HUD／面板距離與角度、背景牆大小、過場切鏡頭判定、右側監看欄可讀性。
- 介面材質（預乘透明度、RectMask2D 裁切、Mask）在 Quest Vulkan 多視圖下的正確性。
- 運鏡畫面在 Quest 上預設關閉後製；右側監看兩台鏡頭的 GPU 成本。

## 第一次在 Quest 3 上執行

1. 在 Meta Horizon 手機應用程式中啟用 Quest 的「開發者模式」。
2. 使用 USB 將 Quest 3 連接至電腦，並在頭戴裝置內允許 USB 偵錯。
3. 由 **Unity Hub** 開啟 `D:\UNITY\MR2FLY`，不要直接執行 `Unity.exe` 開啟專案。
4. 開啟 `Assets/MR2FLY/Scenes/BattlefieldMission.unity`。
5. 等待右下角的匯入與程式編譯完成。
6. 選擇 `MR2FLY > Meta Quest 3 > Build Development APK`。
7. APK 會輸出到 `Builds/Android/MR2FLY-Development.apk`。
8. 若要直接安裝並啟動，可在 Unity 的 Build Profiles 選擇 Android，再按 **Build And Run**。

## Unity 首次匯入注意事項

Meta XR Audio SDK 83.0.1 首次匯入 Unity 6 時，Console 可能短暫出現 `PhysicMaterial` 已淘汰的編譯錯誤。Unity Script Updater 完成後會自動改為 `PhysicsMaterial` 並重新編譯；只要 `Meta.XR.Audio.dll` 已成功產生且後續沒有新錯誤，這些舊訊息可以清除。

本機直接以命令列啟動 `Unity.exe` 曾觸發 `unknown software exception (0x80000003)`。這是 Editor 啟動路徑的原生例外，與 Quest 場景腳本無關；此專案固定由 Unity Hub 開啟。如果視窗再次出現，按「確定」終止該次程序，再由 Hub 重開，不要按「取消」進入偵錯。

## 常用選單

- `MR2FLY > Meta Quest 3 > Apply Project Setup`：重新套用 Android、Meta/OpenXR 與測試場景設定。
- `MR2FLY > Meta Quest 3 > Build Development APK`：建立 Development APK。
- Meta 的 Project Setup Tool：檢查並修正 Meta XR 建議與必要設定。

## 專案規範

- 遊戲本身的資產統一放在 `Assets/MR2FLY`。
- 第三方套件不要放進 `Assets/MR2FLY`。
- 不要直接修改 `Library/PackageCache`；該資料夾由 Unity 重新產生。
- Active Input Handling 維持為 **Input System Package (New)**；Android 不支援 Both 模式。
- Android 使用 IL2CPP、ARM64，最低與目標 Android API 為 32。
- 預設以 90 FPS 為效能目標；提高畫面成本前，先在 Quest 3 實機分析效能。
- Quest 單機版優先使用烘焙光照、簡單透明材質，並降低 Overdraw。
- 使用 Meta Interaction SDK 的輸入與互動元件，不要混用 XRI Rig 或 XRI Input Actions。

## 正式發佈前

- 如果最終工作室或產品名稱不同，替換套件名稱 `com.mr2fly.game`。
- 設定正式版 Keystore；目前 Development APK 使用偵錯簽章。
- 替換暫用的應用程式圖示與啟動畫面。
- 使用 Meta Project Setup Tool 修正 Android 的必要項目。
- 只宣告遊戲真正使用的裝置能力與 Android 權限。
- 在 Quest 3 實機持續測試至少 20 分鐘，確認溫度、記憶體與 Frame Timing 穩定。
