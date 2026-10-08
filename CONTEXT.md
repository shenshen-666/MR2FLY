# MR2FLY 結構化專案狀態

## 目前檢查點

- 檢查點：`光圈通過音效與敵人驚嘆號 — 已完成，15 項執行檢查通過`
- 日期：2026-09-23（Asia/Taipei）
- 使用者確認：新增經過光圈時的音效，並將敵人發現玩家時的驚嘆號放大一些。
- 用途：這是上下文壓縮後的專案現況來源。後續開始工作前先讀本檔，再讀相關專門文件。
- 版本狀態：`D:\UNITY\MR2FLY` 已是 Git Repository；本檢查點保存目前執行結果與決策，但本次沒有建立 Commit。

## 本輪執行狀態（2026-09-23）

- 唯讀盤點確認 Git 起始工作樹乾淨；現況已有每個光圈只完成一次、任意順序通過及 `PlayCheckpointScoreSound`。沿用既有判定，避免另加觸發器造成重複播放或改變計分。
- 新增自行合成的 `Assets/MR2FLY/Gameplay/Audio/Checkpoint_Pass.wav`：0.48 秒、44.1 kHz、單聲道 16-bit PCM、雙音上行提示，波形最高振幅 0.8，首尾漸入／漸出。Unity 使用預載 PCM，首次經過無須臨時解壓縮音效。
- `CesiumPreview` 與 `QuestDev` 的 Mission 均引用新音效，音量 0.65；沿用原 2D AudioSource，不因無人機離地圖原點很遠而變小聲。重新安裝任務的 Editor 工具同步設定新音效。
- 新增 Mission 的 `Enemy Alert Scale`，預設 1.6，附中文 Tooltip；傳入敵人產生驚嘆號，提示中心由 2.35 公尺提高到 2.56 公尺。紅色、出現時機及持續時間沿用原本設定。
- 工具紀錄：`rg`／PowerShell／`git` 盤點，`apply_patch` 精準修改，PowerShell `BinaryWriter` 合成 WAV，`computer-use` 檢視及刷新既有 Unity；確認原場景無未保存變更後載入本輪更新，不啟動第二個 Editor。
- Unity 6000.0.60f1 已編譯，Play Mode 共 15 項檢查通過，見 `Logs/CheckpointFeedback-Probe.txt`。檢查正式場景引用與 PCM 非靜音資料、引導期間不播放、呼叫光圈原有 OnTriggerEnter 後 AudioSource 實際播放、同一光圈不重播／不重複計分、其他光圈仍可播放，以及敵人偵測後的驚嘆號。
- `view_image` 已比較 `Logs/EnemyAlert-Original.png` 與 `Logs/EnemyAlert-Larger.png`，相同鏡頭下可見放大效果且不遮住頭部。圖中使用正式 Survivalist Prefab、停用圖磚，沒有把測試姿態保存到場景。
- 臨時檢查腳本已移出 Assets，原始檢查內容保存在 `.scratch/checkpoint-feedback/MR2FLYFeedbackProbe.cs.txt`；Unity 回到原本的 `CesiumPreview` Edit Mode。清理後 Editor 組件於 12:29 重新編譯，Editor.log 無 C# 編譯錯誤，`git diff --check` 通過。硬體喇叭／耳機及 Quest 的聽感沒有由執行狀態推定為已驗證。
- 可調整入口：Hierarchy 的 `MR2FLY Mission` → `Checkpoint Score Clip`、`Checkpoint Score Volume`、`Enemy Alert Scale`，欄位均有中文 Tooltip。
- 使用者已確認的下一步僅限完成本輪音效與提示大小；沒有確認新增其他玩法。Quest 實際聽感尚待裝置驗收；本輪不建立 APK 或 Commit。

## 前次執行狀態（2026-09-09）

- 中鍵觀看已同步到配置輸入、Tooltip 與遊戲說明文字。
- 任務拆成準備與啟動：先生成正式敵人及 10 個光圈，引導期間敵人 AI、計分、攻擊與計時暫停，無人機留在出生點。
- 相機移動 `FPSView` 的世界位置，不搬動無人機本體、不新增第二個 Camera Rig。PC 會平滑看向敵人，再接回原本第一人稱方向；Quest 只平移 Rig、保留世界朝向與即時頭部追蹤。
- 預設移近 2.5 秒、敵人停留 3 秒、沿光圈倒序返回 8 秒、最後附身 1.25 秒；觀察距離 6 公尺、高度 3 公尺，6 個欄位均有中文 Tooltip。
- 回程使用本局光圈位置建立平滑路徑，對已載入表面取樣提高鏡頭高度；進入機身前恢復第一人稱的 DroneBody 隱藏。
- 程式已完成，Unity 編譯及完整 Play Mode 流程通過；包含移近敵人、至少 2.9 秒的三秒停留、返回機身外側、精確接回原本 FPSView 位置與方向，以及交接時無位置跳動。
- 工具／決策：`rg`／PowerShell 檢查現況、`apply_patch` 精準修改、`dotnet build` 編譯；`computer-use` 檢視並刷新既有 Unity。使用者要求繼續時，程序清單與 Editor.log 已確認 Unity 正常關閉，才啟動單一隱藏批次程序；每次結束後才執行下一次，沒有同時開兩個 Unity。
- `diagnose` 定位的是測試輸入問題：失焦時 `InputState.Change` 預設寫入 Editor 緩衝區，與遊戲讀取階段不同；修正為明確使用目前遊戲更新階段後，按鍵狀態正常。其次測試在建立 UI 同一回呼立即點擊，需先 `Canvas.ForceUpdateCanvases` 完成版面。修正測試後通過，沒有為此改動正式飛行輸入或 Input System 專案設定。
- 已移除臨時 `MR2FLYIntroValidationBridge.cs` 與其 `.meta`；保留正式選單驗證器供後續重跑。清理後 Unity 重新編譯及正式場景驗證通過，程序以 return code 0 結束。
- 使用者已確認下一步：完成本輪中鍵與鏡頭引導並驗證，已依此實作；待使用者試用回報。真實圖磚及 Quest 舒適性尚待驗收，沒有確認新的玩法或下一輪開發。

### 本輪驗證證據與交接

| 工具／證據 | 結果與界線 |
| --- | --- |
| Unity 6000.0.60f1、`MR2FLYEnemyPlacementValidation.Run` | `Logs/EnemyIntro-UnityBatch-3.log` 共 65 項斷言 PASS，含場景配置檢查；`Logs/EnemyPlacement-Introduction-Result.txt` 為 PASS。 |
| 中鍵與配置回歸 | 中鍵按下／放開、右鍵不進入觀看、虛擬輸入確實送達、配置移動／停止、原放置／旋轉／刪除／種類流程及 UI 排版均通過。 |
| 實際播放鏡頭流程 | 敵人／無人機於引導期間固定、偵測與光圈計分不累計、重按開始不重建、機身在外側可見、附身完成恢復第一人稱遮罩、控制權及時間從交接才啟動、重複啟動不重置計時，均通過。 |
| `view_image` 渲染檢查 | 已檢視 `Logs/EnemyIntro-NearEnemy.png`、`EnemyIntro-BeforeDock.png`、`EnemyIntro-FirstPerson.png`；敵人位於畫面中央、接近時可見完整無人機、交接後機身隱藏且 HUD 為 0.0 秒。`EnemyPlacement-Preview.png` 已確認中鍵說明及配置面板無重疊。使用固定測試地面及第二種類方塊，驗證替代 Prefab，不是 Google 地形畫面。 |
| 清理後編譯 | `Logs/EnemyIntro-FinalCompile.log`：0 個 C# 編譯錯誤、正式場景驗證 PASS，明確記錄 return code 0。 |
| 清理與靜態檢查 | 6 個新增鏡頭欄位均有中文 Tooltip，場景預設值同步，`git diff --check` 通過。沒有修改 Drone Controller；批次測試產生的 OpenXR 暫時變更已自動恢復。 |
| 限制 | Windows Play Mode／固定幾何通過；尚未驗證真實 Google 圖磚 LOD 變化、狹窄障礙物、Quest 雙眼畫面及舒適性。本輪沒有建置 APK、沒有建立 Commit。既有無頭戴裝置的 OpenXR 啟動訊息不代表已修復。 |

- 調整入口：`CesiumPreview > MR2FLY Global Scenario > MR2FLY Global Scenario Flow Controller > 開始前鏡頭引導`。
- 操作與擴充文件：`Docs/ENEMY_PLACEMENT_EDITOR.md`。測試選單：`MR2FLY > Map > Validate Enemy Placement Play Mode`。

## 前次執行狀態（2026-09-08，右鍵配置及直接開始已由本輪取代）

- 已完成唯讀盤點：目前整合場景是 `CesiumPreview`，原配置為固定概覽視角加紅色標記，單目標任務於確認後啟動；開始前 Git 工作樹乾淨。
- 本輪範圍：配置視角自由移動、真實模型預覽、重新放置、水平旋轉、刪除、敵人種類資料資產，以及將 Prefab／位置／朝向傳入任務。
- 單目標是依現有玩法採用的本輪假設，已向使用者提出單目標／多目標選項；尚未收到回答，不視為使用者確認多敵人或新計分。
- 已完成程式及場景接線、Unity 編譯、Play Mode 行為驗證與配置畫面渲染檢查。Inspector 新增欄位均附中文 Tooltip。
- 決策：用 `MR2FLYEnemyDefinition` 資產保存名稱與 Prefab，避免把種類寫死在流程內；目前沿用士兵 AI，沒有擴張到不同 AI、多人目標計分或配置存檔。
- 工具紀錄：`rg`／PowerShell／`git status` 唯讀盤點、`apply_patch` 精準修改、PowerShell 替換已辨識的舊配置方法。本機 Unity 已核對為 `C:\Program Files\Unity\Hub\Editor\6000.0.60f1\Editor\Unity.exe`，當時沒有 Unity Editor 程序。
- 使用者已確認下一步：本輪功能已實作並完成 Unity 驗證；等待使用者在 `CesiumPreview` 試用回報，其他玩法尚未確認。

### 實作入口與決策

- `Assets/MR2FLY/Geospatial/Runtime/MR2FLYEnemyPlacementEditor.cs`：PC WASD／Space／Ctrl、Shift 加速、按住右鍵觀看；Quest 左搖桿水平移動、右搖桿升降、即時頭部追蹤。移動已載入碰撞面前會停止，水平位置不超出選區。
- 左鍵／Quest 右扳機放置或重新定位，Q/E／Quest 右搖桿左右旋轉，Tab／X 切換種類，Delete／B 刪除，Home／Y 返回概覽，Enter／A 開始任務。PC 同時提供按鈕。
- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYEnemyDefinition.cs` 與 `Gameplay/Prefabs/MR2FLY_SurvivalistDefinition.asset`：名稱＋Prefab 的種類資產。新增種類不必改流程程式；目前仍共用士兵 AI，並要求 Prefab 原點在腳底、+Z 為正前方。
- `CesiumPreview > MR2FLY Global Scenario > MR2FLY Enemy Placement Editor`：場景已掛好配置元件與預設士兵種類；場景重建工具同步加入相同設定。
- `MR2FLYGlobalScenarioFlowController` 保留地圖載入與任務切換，配置輸入與預覽交給新元件；開始成功才清理預覽並恢復 Drone，避免失敗時丟失擺放結果。
- `MR2FLYMissionController.StartConfiguredRound` 新增 Prefab／旋轉參數，保留原兩參數入口及隨機出生流程；計分、攻擊、爆炸、10 個光圈與結算未改。
- 配置預覽停用 Behaviour 與碰撞，不參與 AI 或射線；確認前重驗表面。最近射線命中牆壁就拒絕，不跳過牆去選後方地面。
- Quest 配置初始根節點保持直立，不將 PC 的概覽俯視角套在頭部 Rig 上；配置時不寫入 XR 眼睛的追蹤姿態。
- 完整操作與擴充說明：`Docs/ENEMY_PLACEMENT_EDITOR.md`。

### 驗證與工具結果

| 工具／檔案 | 結果 |
| --- | --- |
| Unity 6000.0.60f1 批次編譯與 `ValidateGlobalTrainingScene` | PASS；`Logs/EnemyPlacement-Compile.log` 明確回報既有場景驗證成功與 return code 0，無本輪 C# 編譯錯誤。 |
| `MR2FLYEnemyPlacementValidation.Run` | 第二次 45 項斷言 PASS；`Logs/EnemyPlacement-PlayMode-2.log` 含 `ENEMY PLACEMENT PLAY MODE VALIDATION PASSED`。使用正式場景及固定地面／牆壁，沒有以網路圖磚時序決定成敗。 |
| Play Mode 覆蓋 | 無敵人禁止開始、牆壁遮擋、越界、重新放置、旋轉、略過空種類、切換種類保留姿態、預覽停用、刪除、表面卸載仍保留配置、鍵盤移動／停止／邊界、返回概覽、非預設 Prefab 生成、位置與朝向一致、10 個光圈、清理預覽與 UI 輸入恢復。 |
| UI 驗證與 `view_image` | 文字 preferredHeight 全數不超過文字區域；已檢視 `Logs/EnemyPlacement-Preview.png` 的 1920×1080 渲染，按鈕、說明及狀態無重疊。背景為測試平面，不是 Google 真實圖磚。 |
| Tooltip／場景／Git 靜態檢查 | 新種類及配置元件的序列化欄位均有中文 Tooltip；Scene 212 個物件 ID、0 重複；`git diff --check` 通過；沒有修改無人機控制器。 |
| 測試過程修正 | 首次 Play Mode 是測試程式建立多餘 EventSystem 造成斷言失敗，改為沿用 `EventSystem.current` 後通過；不是產品輸入故障。 |
| 受限環境差異 | 最初 Unity 在沙箱內未正常啟動；停止本輪建立的程序後，經工具授權在一般使用者環境完成 Unity 驗證。額外 dotnet 檢查受本機 SDK 資料夾 ACL 阻擋，未當作 PASS；以已成功的 Unity 編譯為準。 |

### 限制與待使用者實測

- 尚未在 Quest 3 實機驗證新配置搖桿、X/Y/A/B、雙眼 UI、移動舒適性或效能；本輪沒有建置新 APK。
- 自動測試使用固定碰撞幾何；仍需真實 Google 圖磚串流下的近看／穿梭與重放位置驗收。尚未載入的幾何沒有碰撞保護，平坦屋頂／樹冠無法由圖磚語意排除。
- 無裝置環境的驗證日誌含既有 OpenXR runtime 啟動失敗及 Cesium ion 連線重載訊息；本輪功能斷言通過，不代表這些整合警告已修復。
- 配置僅維持當次場景，不含磁碟存檔；新種類目前共用士兵 AI。多目標計分、不同 AI、存檔或新玩法均尚未確認。
- 本輪沒有建立 Git Commit。

## 產品目標

製作同時支援 Meta Quest 3 與電腦操作的第一人稱無人機模擬飛行遊戲。基本操作包含起飛、降落、前後左右移動、視線導向升降與轉向、槳葉動畫、飛行音效與碰撞音效。Quest 與電腦的暈眩防護是硬性驗收條件。

## 已完成並接受的功能

### 資產與渲染

- 使用中的無人機資產已整理至 `Assets/MR2FLY/UsedAssets`，只保留 `DronePack` 與相關 `Scripts`。
- `ProfessionalAssets` 路徑已不存在；使用中的材質與資產集中保存。
- 粉色材質已改為 URP：機身與徽章使用 URP Lit，動畫／透明相關材質使用 URP Unlit。
- 採用直接材質設定，不保留執行時自動掃描或自動轉換材質的系統，避免不必要的 Editor 複雜度。

### 飛行控制

- 主要執行腳本為 `Assets/MR2FLY/UsedAssets/Scripts/Runtime/MR2FLYDroneController.cs`。
- Rigidbody 現在鎖定全部物理旋轉；滑鼠／頭部只改變速度方向，機身 `Root` 另外做視覺朝向與傾斜，避免攝影機跟著翻覆或累加旋轉。
- 模型 `Root` 可做最多 18° 的視覺傾斜，但不影響 Rigidbody 與第一人稱攝影機。
- 地面狀態使用 Kinematic；起飛才解除 Kinematic，降落接觸朝上的地面後停止並重新鎖定。
- 所有可在 Inspector 調整的控制器欄位均使用中文 Tooltip。

### 操作對照

| 功能 | 鍵盤 | 一般手把 | Quest 3 Touch |
| --- | --- | --- | --- |
| 起飛 | `T` | South 按鍵 | 左手 Primary |
| 降落 | `G` | East 按鍵 | 左手 Secondary |
| 前後左右 | `WASD` | 左搖桿 | 左手搖桿 |
| 視線／前進方向 | 滑鼠 | — | 頭部方向 |
| 上升 | `Space` | 右肩鍵 | 右手 Primary |
| 下降 | `Left Ctrl / C` | 左肩鍵 | 右手 Secondary |
| 攻擊飛行 | 按住 `Left Shift` | — | 按住右手食指扳機 |

### 目前場景的有效飛行參數

實際值依序由「場景覆寫 > Prefab 序列化值 > C# 欄位初始值」決定。目前整合與遊玩場景是 `CesiumPreview`，有效值如下：

| 參數 | 有效值 | 來源 |
| --- | ---: | --- |
| 一般水平速度 | 22.2222 m/s（80 km/h） | Drone Prefab |
| 攻擊俯衝速度 | 38.8889 m/s（140 km/h） | `CesiumPreview` Mission 場景值 |
| 垂直速度 | 10 m/s | Drone Prefab |
| 滑鼠視線靈敏度 | 0.08 | Drone Prefab |
| 最大抬頭／低頭 | 75° | Drone Prefab |
| 加速度 | 50 | Drone Prefab |
| 降落速度 | 5 m/s | Drone Prefab |
| 最大視覺傾斜 | 18° | Drone Prefab |
| 槳葉最高轉速 | 2500°/s | Drone Prefab |
| 槳葉減速 | 1300°/s | Drone Prefab |
| 飛行聲最大音量 | 0.7 | Drone Prefab |
| 碰撞音效門檻 | 0.5 | Drone Prefab |

`CesiumPreview` 由全球選區流程在玩家確認區域與敵人位置後才開始回合，因此執行時 Drone 位置不是固定座標。80／140 km/h 是 2026-09-04 的軍用 FPV 模擬手感基線；因為屬高速第一人稱飛行，Quest 與 PC 都必須重新進行暈眩測試。

### 槳葉與音效

- 四個槳葉以各自 Local Y 軸旋轉，相鄰槳葉方向相反。
- 只有起飛後槳葉與飛行聲才啟動；落地後依 `rotorSlowdown` 慣性減速，音量隨槳葉轉速淡出並停止。
- 只保留槳葉／馬達飛行聲與碰撞聲；不使用警察對講機、警鈴或聊天音效。
- 碰撞音效有速度門檻與 0.3 秒冷卻，避免降落時反覆播放。

### 碰撞與落地

- 根物件使用 Convex MeshCollider，網格改為包含四支腳架的完整 `Quad [Mesh]`。
- 碰撞器、Rigidbody 與視覺模型分工：物理根節點保持穩定，模型傾斜只提供視覺回饋。
- 地面接觸以碰撞法線 `normal.y > 0.5` 判斷，避免側面碰撞被誤認為降落完成。

### 第一人稱與 Quest Camera Rig

- 唯一使用中的 `OVRCameraRig` 掛在 Drone 的 `FPSView` 下；場景中重複的頂層 Rig 已停用。
- `FPSView` 在 Drone 物理根節點下，不在會視覺傾斜的模型 `Root` 下，因此不會跟著機身外觀俯仰／翻滾。
- Quest 頭部旋轉追蹤已啟用，轉頭、抬頭與低頭會改變觀看方向。
- `usePositionTracking` 目前關閉，以避免 Floor Level 玩家身高疊加到 `FPSView`。這是暫時決策；最終應以初始 HMD 位姿校準後恢復相對位置追蹤。
- 可見無人機模型使用 Layer 6 `DroneBody`。XR Center／Left／Right Eye Camera 排除此 Layer，所以第一人稱不會看到機身；其他相機維持包含 `DroneBody`，仍可看見無人機。

### 舒適性規範

- Quest 3 與電腦版都必須降低暈眩；詳細規則與雙平台驗收流程記錄於 `Docs/QUEST3_DEVELOPMENT.md`。
- XR FOV 由 Runtime 控制，不用動態改 FOV 製造速度感。電腦垂直 FOV 目前約 60°，後續應提供靜態可調設定。
- 第一人稱隱藏機身後，下一階段應考慮不晃動的準星或水平儀，補回固定視覺參考。
- 尚未實作舒適模式、分段轉向、Tunneling Vignette、PC FOV 設定與正確的 Quest 6DoF 初始位姿校準。

## 關鍵決策與原因

| 決策 | 原因 |
| --- | --- |
| 控制、槳葉與音效集中在單一 Runtime Controller | 減少腳本數量與跨元件狀態不同步，符合簡單優先。 |
| Rigidbody 鎖定全部物理旋轉，模型另外朝飛行方向轉並傾斜 | 滑鼠／頭部視線決定速度方向，但不強迫 XR Camera 或物理根節點旋轉，避免翻覆與視角累加。 |
| 落地後 Kinematic | 防止腳架接觸地面時持續抖動、滑動與碰撞音效連發。 |
| 槳葉以 Local Y 軸旋轉 | 符合模型實際槳軸，避免世界軸或錯誤局部軸造成翻轉視覺。 |
| 飛行聲跟隨槳葉轉速，而非按鍵直接切換 | 讓起飛與降落慣性保持一致，避免聲音突然中斷。 |
| Camera Rig 直接成為 `FPSView` 子物件 | 視角可靠跟隨無人機，不靠每幀搜尋或位置呼叫。 |
| 暫時關閉 Position Tracking、保留 Rotation Tracking | 先修正 Floor Level 高度偏移，同時保留轉頭；完整 6DoF 校準列為後續工作。 |
| 使用 `DroneBody` Camera Culling Layer | 只對第一人稱隱藏機身，不影響第三人稱／其他視角。 |
| 手動指定 URP Lit／Unlit | 不需要常駐的資產掃描或修復程式，降低 Editor 複雜度。 |
| Quest 與 PC 暈眩防護列為硬性驗收 | 使用者已明確確認兩個平台都會不適，後續功能不得忽略舒適性。 |

## 驗證與工具調用紀錄

| 工具／方式 | 用途 | 關鍵結果 |
| --- | --- | --- |
| 本機圖片、影片與 Unity Game View 檢視 | 重現粉色材質、槳葉錯軸、相機掉落、翻覆、落地穿模與視角問題 | 問題逐項定位到材質、Transform、Rigidbody、Collider 與 Camera Rig。 |
| Unity Inspector／Play Mode 視覺驗證 | 確認 MeshCollider、腳架接地、Rig 階層與執行穩定性 | 完整腳架 Collider 可見；先前測試時物理位置保持穩定。 |
| `rg` 與 PowerShell 唯讀掃描 | 搜尋腳本、Prefab YAML、Scene 覆寫、Package Cache 與材質 GUID | 確認有效參數、URP Shader、Camera Rig、Layer 與資產範圍。 |
| `apply_patch` | 對腳本、Prefab、Scene、ProjectSettings 與文件做精準修改 | 所有功能修改均限制在 MR2FLY 使用資產與必要專案設定。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore` | 驗證 C# 編譯 | 2026-09-04 驗證為 0 errors、7 warnings；包含 2 組既有 MSB3277 組件版本衝突與 5 個 Survivalist Editor API 過時警告。 |
| Unity 官方／Meta 官方網路文件查詢 | 核對暈眩、FOV、幀率與 Frame Time 基準 | Quest 目標 90 FPS／11.1 ms；Meta VRC 最低 72 FPS；相機與頭部不同步會增加不適。 |

沒有保存冗長原始終端輸出；本表保存可重現的命令、用途與結論。敏感資料與無關系統資訊不進入檢查點。

## 已知限制與回歸監看

- 尚未完成 Quest 3 與 PC 各 20 分鐘的雙平台舒適性驗收。
- 80／140 km/h 高速第一人稱飛行本身可能增加暈眩；目前場景、Prefab 與程式初始值已同步，但仍不能取代雙平台舒適性實測。
- Position Tracking 暫時關閉可能讓頭部平移與畫面不一致；需要正確校準方案，不應永久擱置。
- 先前曾觀察 Meta Haptics 套件的 `HapticClipPlayer` 釋放／NullReference 訊息；本檢查點沒有最新 Quest 裝置日誌可確認是否完全消失，後續測試需監看。
- `dotnet build` 的兩個 MSB3277 警告來自 Unity／Meta Editor 組件版本參考；目前不阻止編譯，但需在套件升級後重新確認。
- 本次沒有建立 Git Commit；需要回滾時必須先辨識並保留同一工作區內其他人的修改。

## 單關玩法垂直切片進度（2026-07-14）

### 已實作

- `QuestDev` 已加入 `MR2FLY Mission` 場景根物件，Inspector 可調欄位都有中文 Tooltip。
- 每局從校園地面合法空間隨機抽樣無人機與敵人出生點，優先採用 500–1000 公尺；地圖無法滿足時會使用最遠合法點對並輸出警告。
- 固定生成 10 個直徑預設 5 公尺的程序化半透明中空光圈；只有目前指定光圈會亮綠色並計 10 分，已完成光圈關閉觸發，不能重複得分。
- 敵人可待機、隨機巡邏、以距離／視角／建築遮擋判定無人機；發現時顯示驚嘆號、扣 10 分並逃跑預設 100 公尺。
- PC 按住 `Left Shift`／Quest 按住右手食指扳機時進入不鎖定目標的攻擊飛行，放開便回到一般飛行；PC 滑鼠拉動可自動回正的浮動準心，無人機以慣性逐步追向準心；Quest 仍以即時頭部中央視線導引。碰到任何 Collider 觸發爆炸，命中敵人加 50 分並結束回合。
- 第一人稱前方建立準星與任務 HUD；準星在一般飛行與 Quest 視角維持中央，PC 攻擊時才作為虛擬搖桿浮動。爆炸後淡入全黑並切換至 `MR2FLY_Result` 獨立結算 Scene，顯示時間、光圈數／分數、是否擊殺、被發現次數／扣分與總分。PC `R`／Quest 右手食指扳機載入 Scene List 第 1 項重新開始。
- `Survivalist (1)` 已建立為 MR2FLY 專用敵人 Prefab 並指定到 `QuestDev`；舊材質逐槽換成素材附帶的 URP 材質，FPS 專用手臂／衣服網格停用，缺少 Collider 時仍會自動補基本 CapsuleCollider。

### 主要檔案

- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYMissionController.cs`
- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYCheckpointRing.cs`
- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYEnemySoldier.cs`
- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYMissionHUD.cs`
- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYResultScreen.cs`
- `Assets/MR2FLY/Gameplay/Editor/MR2FLYMissionSceneSetup.cs`
- `Assets/MR2FLY/UsedAssets/Scripts/Runtime/MR2FLYDroneController.cs`
- `Assets/MR2FLY/Scenes/QuestDev.unity`
- `Assets/MR2FLY/Scenes/MR2FLY_Result.unity`

### 決策與驗證

| 項目 | 結果／原因 |
| --- | --- |
| 敵人移動 | 場景沒有已烘焙 NavMesh，因此使用地面 Raycast、視線 Raycast 與 SphereCast 避障；避免 Quest 執行時建立 NavMesh 的額外成本。 |
| 視線導向飛行 | `W`／Quest 左搖桿前進沿相機完整 Forward。PC 攻擊時滑鼠不直接旋轉 `FPSView`，而是拉動浮動準心要求轉向；無人機與 PC 視角平滑追上該方向。Quest 攻擊仍沿頭部中央視線且不強迫 XR Camera 旋轉。 |
| 正式士兵 | 使用單一 `Survivalist (1)` 角色建立 `Assets/MR2FLY/Gameplay/Prefabs/MR2FLY_SurvivalistEnemy.prefab`；不使用包含多角色／多皮膚的展示 Prefab，避免多餘 Renderer 與材質。 |
| C# 編譯 | `dotnet build Assembly-CSharp-Editor.csproj --no-restore`：0 errors；保留 2 個既有 MSB3277 Unity／Meta 組件版本警告與匯入 Starter Assets 的 5 個 Editor-only 過時 API 警告。 |
| 場景靜態檢查 | `QuestDev` 共 200 個序列化物件 ID，0 重複；`MR2FLY Mission` 腳本 GUID 與 SceneRoots 參考存在。 |
| Tooltip 掃描 | Gameplay Mission 與 Drone Controller 的所有 `[SerializeField]` 欄位均找到中文 `[Tooltip]`。 |
| Unity 匯入／Play Mode | Unity 已進入 Play Mode生成正式士兵與 10 個光圈；一次性 Smoke Test 實際完成「俯衝命中 → 爆炸 → 淡黑 → 結算顯示」並回報 PASS，測試檔與一次性入口均已移除。 |

## 垂直切片增量檢查點（2026-07-15）

### 本次目標與結果

- 任務 HUD 使用最高排序的 Screen Space Camera Canvas，避免淡黑被建築物遮擋；左上任務資訊為 40 號中文字，顯示區域同步放大為 600×190。結算 UI 已移到獨立全黑 Scene。
- `Survivalist (1)` 的 14 個實際材質槽已對應到 `Materials URP/URP_*.mat`。這些材質使用 Unity URP 的 Autodesk Interactive Shader，保留 Base Color、Normal、AO、Metallic 與 Roughness 通道；FPS 專用網格不參與敵人顯示。
- `Q/E` 與目標鎖定已移除。一般飛行時 PC 滑鼠旋轉 `FPSView`，Quest 使用 `CenterEyeAnchor` 頭部 Forward；按 `W`／左搖桿前進仍沿完整 3D 視線方向。Rigidbody 鎖定全部旋轉，模型 `Root` 獨立朝速度方向轉向與傾斜。
- PC 攻擊飛行改為虛擬搖桿式準心：滑鼠只拉動準心，不直接旋轉視線；停止輸入後準心以 `strikeAimReturnSpeed = 1.4` 自動回正，顯示半徑為 180 px。準心最外圈代表相對畫面中央最多 30° 的導引角，無人機以 `strikeTurnResponsiveness = 1.2` 與 `strikeAcceleration = 18` 追向該方向；PC 視角平滑跟上實際航向，因此準心回正後會維持新航向。Quest 攻擊不使用滑鼠準心偏移，持續以即時頭部中央視線導引。
- 撞擊優先生成 `JMO Assets/WarFX` Mobile 的 `WFXMR_Nuke`，場景倍率 0.8，並播放 `Assets/MR2FLY/Gameplay/Audio/Explosion_Nuke.mp3`。音效物件跨 Scene 保留至 Clip 播完；Nuke Prefab 遺失時才使用程式化粒子備援。
- 爆炸預設保留 1.1 秒觀看，再以 0.65 秒淡入全黑；完成後載入 Scene List 索引 1 的 `MR2FLY_Result`。該 Scene 只有黑色 Camera／Canvas 與中文結算資料，按 `R`／Quest 扳機載入索引 0 的 `QuestDev`。
- 修正回合重設時對 Kinematic Rigidbody 寫入線速度／角速度造成的 Unity 警告。
- 匯入素材的舊 Starter Assets Deploy Menu 依賴 Cinemachine 2 命名空間，但專案使用 Cinemachine 3；該非必要選單以 `MR2FLY_ENABLE_STARTER_ASSETS_DEPLOY_MENU` 額外 Define 隔離，遊戲功能與 Runtime 不受影響。

### 工具、驗證與最終決策

| 工具／方式 | 關鍵結果 |
| --- | --- |
| `rg`／PowerShell GUID 與 Prefab YAML 檢查 | 確認 Survivalist URP Shader 指向 URP Autodesk Interactive；正式場景引用 MR2FLY 專用 Prefab GUID，14 個材質槽完成 URP 對應。 |
| `apply_patch` | 精準修改 HUD、Mission、Drone Controller、Starter Assets 條件與 Editor 套用命令；沒有保留背景資產掃描。 |
| Unity 一次性 Editor 套用命令 | 只處理指定 `Survivalist (1)`，產生專用 Prefab、停用 FPS 網格、寫入 `QuestDev`；一次性自動入口執行後即移除，僅保留手動重建選單。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore` | 最終 0 errors、7 warnings；警告為既有 Unity／Meta 參考衝突與匯入素材的 Editor-only 過時 API。 |
| Unity Play Mode + 可重現 Smoke Test | PASS：正式士兵生成、俯衝碰撞、爆炸轉場完成、結算面板可見；暫存測試腳本與 `.meta` 已刪除。 |
| JMO 增量 Play Mode Smoke Test | PASS：JMO Mobile Small 的多個粒子系統正在播放、材質未使用 `Hidden/InternalErrorShader`、中文 25 號 HUD 與前景結算正常；俯衝 0.3 秒速度為 4.3 m/s。最新測試區段的 Particle duration、Burst、NullReference 與 Haptics 釋放錯誤皆為 0。 |
| 視線飛行／Nuke／切場 Play Mode Smoke Test | PASS：FPSView 低頭 45° 後攻擊飛行垂直速度為 -4.0 m/s；WFXMR_Nuke 粒子與指定 MP3 播放；淡黑後載入 Scene List 索引 1；全黑中文結算 UI 可見。一次性測試腳本與 `.meta` 已刪除。 |
| 浮動準心／攻擊慣性 Play Mode Smoke Test | PASS：Mission Status 為 40 px；測試把準心拉到右側 107.1 px，停止輸入後回到 0；無人機形成並維持新的 8.0° 航向，PC Camera 與實際攻擊方向誤差 0.0°。一次性測試腳本與 `.meta` 已刪除。 |

最終採用「一份單兵 Prefab + 精準材質對應」，不採整包 `URP.prefab` 展示物件，也不加入執行時材質轉換器；原因是前者只保留本關需要的 Renderer，後者會增加 Editor／Runtime 複雜度。爆炸只引用 JMO `WFXMR_Nuke` 單一 Prefab，不加入執行時掃描整套特效；程式化粒子僅作 Prefab 遺失時的備援。

### 新增限制與回歸監看

- Survivalist 匯入內容未提供可直接使用的 `.anim`／Animator Controller；目前敵人巡邏會移動角色本體但沒有走／跑動畫。若下一步要加入動作，需要使用者確認動畫來源後再接 Humanoid Animator。
- HUD 的 Canvas 模式、中文內容與 40 號字已由 PC Play Mode 自動驗證；Quest 3 每眼投影、中文字型與實機可讀性仍需裝置測試，若過大只調文字尺寸／邊距，不改頭部追蹤或相機姿態。
- JMO Mobile Nuke 在 Editor 沒有粉色錯誤 Shader，但素材包含舊 WFX 粒子 Shader；仍須在 Quest 3 單通道實例化渲染確認雙眼與效能都正常。若實機粉色或單眼缺失，只轉換此 Nuke Prefab 的材質，不批次修改整套 JMO Assets。
- 視線導向已通過功能 Smoke Test，但 Quest 實機必須驗證小幅頭部晃動是否造成路徑抖動、頸部疲勞或暈眩；不得以平滑或延遲頭部 Camera 來修正，只能調整移動／攻擊的追隨參數。
- PC 浮動準心的 0.008 靈敏度、1.4 回正速度、180 px 半徑與 30° 導引角已通過邏輯測試，但最終手感仍須由實際滑鼠 DPI、解析度與 Quest 3 實機測試確認；若需調整只修改已有 Inspector 參數，不新增另一套控制器。

## 下一步狀態

- 目前狀態：`IN PROGRESS — 單關玩法垂直切片`。
- 本階段已由使用者確認：隨機無人機／敵人出生、10 個順序光圈、敵人巡邏與警戒逃跑、自由視線導向攻擊、Nuke 爆炸與音效、獨立結算 Scene、計分與重新開始。
- 士兵正式素材已匯入並套用為 MR2FLY 專用 Prefab；開發替身只在 `Enemy Prefab` 遺失時作為 fallback。
- Quest 攻擊按鍵為按住右手食指扳機；PC 為按住 `Left Shift`。兩者放開即退出俯衝且都不鎖定敵人；PC 使用可回正浮動準心，Quest 使用頭部中央視線。若實機手感不合，再由使用者確認後調整準心靈敏度、回正速度、導引角、追隨速度或按鍵。
- 地圖實際範圍約 500×600 公尺；出生距離以 500–1000 公尺為目標，無法達到 1 公里時選取地圖內最遠的合法點對並記錄警告。

## 後續檢查點規則

每完成一個關鍵步驟，都更新本檔以下內容：

1. 本次目標與成功標準。
2. 實際修改檔案與功能結果。
3. 使用的工具、關鍵命令與驗證結果。
4. 最終決策、被放棄方案與原因。
5. 已知限制、回歸風險與未完成項目。
6. 只有在使用者確認後才更新下一步計畫。

當使用者說「告一段落」時，將目前階段標記為完成或暫停，移除已失效的臨時假設，保留可恢復工作的最小結構化狀態。

## 飛行速度與按住俯衝檢查點（2026-08-27）

### 本次目標與成功標準

- 一般水平飛行速度改為每小時 60 公里。
- 攻擊俯衝速度改為每小時 100 公里。
- PC 只有按住 `Left Shift` 才維持俯衝，放開便退出；Quest 右手食指扳機採相同的按住／放開邏輯。
- 保留既有浮動準心、Quest 即時頭部視線、撞擊爆炸與第一人稱舒適性邊界。

### 實作結果

- Unity 以 1 單位等於 1 公尺計算，60 km/h 寫為 `16.6667 m/s`，100 km/h 寫為 `27.7778 m/s`。
- 一般速度已同步到 Drone Controller 的 C# 初始值與 `_Drone [Quad]` Prefab；攻擊速度已同步到 Mission Controller 初始值、`QuestDev`、`CesiumPreview` 與場景重建工具，避免日後重建恢復舊值。
- Mission Controller 改為讀取按鍵／扳機的持續狀態：按住時進入攻擊，放開時呼叫 `EndStrike()` 回到一般飛行。
- PC 退出攻擊時將目前實際視角同步為一般滑鼠視角基準，避免畫面跳回進入攻擊前的方向；Quest Camera 不被程式平滑、延遲或強迫旋轉。
- 退出攻擊不會把 Rigidbody 速度瞬間設為零。持續按住一般移動鍵時會依既有加速度回到 60 km/h；沒有移動輸入時自然減速。
- 本次新增／修改的 Inspector 說明均為中文 Tooltip。

### 工具、驗證與執行結果

| 工具／方式 | 關鍵結果 |
| --- | --- |
| `rg`／PowerShell 唯讀掃描 | 找出 C# 初始值、Drone Prefab、兩個 Scene 覆寫、場景重建工具與原本的一次觸發輸入邏輯。 |
| `apply_patch` | 只修改速度、按住／放開狀態、PC 退出攻擊視角同步、中文 Tooltip 與本次文件。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:q` | Unity 最終重新匯入後為 0 errors、7 warnings；警告為 2 組既有 Unity／Meta 組件版本衝突與 Survivalist 的 5 個 Editor-only 過時 API。 |
| 隔離的 Unity Hidden PlayMode Smoke Test | PASS：一般速度 `60.0 km/h`、攻擊速度 `100.0 km/h`、按住／放開／再次按住皆通過，退出攻擊視角跳動 `0.00°`。 |
| 臨時測試清理 | 一次性測試腳本與 Unity 產生的 `.meta` 已刪除，不會留在正式專案。 |

前幾次 Smoke Test 曾因虛擬鍵盤狀態被實體鍵盤更新覆蓋，以及隱藏 Editor 的牆鐘時間快於物理模擬而失敗；這些是測試夾具問題。最終測試改用明確的物理步數後通過，沒有為了迎合測試而改變正式飛行邏輯。Windows Computer Use 因本機 ACL 沙箱錯誤無法啟動，因此改用獨立的隱藏 Unity 測試程序；測試程序完成後均已停止。

### 最終決策與原因

| 決策 | 原因 |
| --- | --- |
| 保留既有序列化欄位名稱，只改數值 | 避免 Scene／Prefab 遺失 Inspector 參考，符合精準修改。 |
| Quest 扳機與 PC Shift 都採按住進入、放開退出 | 兩平台操作語意一致，也符合使用者指定的新模式。 |
| 放開攻擊後回到一般控制，不瞬間停止 | 避免高速飛行中產生不自然的速度斷點與攝影機不適。 |
| 不修改 Quest Camera 頭部追蹤 | 頭部視角必須維持 1:1；攻擊慣性只能作用於無人機航向。 |
| 保留浮動準心與撞擊爆炸 | 本次只調整速度和模式生命週期，不改已確認的玩法。 |

### 限制與下一步狀態

- 已通過 Editor PlayMode 邏輯與速度驗證，但尚未在 Quest 3 實機 APK 驗證扳機放開、100 km/h 轉向手感、效能與暈眩程度。
- 60／100 km/h 均高於先前基線，PC 與 Quest 必須重新執行舒適性驗收；不把這次邏輯 PASS 視為實機舒適性 PASS。
- 使用者尚未確認新的後續功能計畫；目前只等待使用者試玩本次速度與按住俯衝手感。

## 全球 2D 選區到寫實 3D 訓練流程檢查點（2026-08-03）

### 本次目標與成功標準

使用者已確認的流程為：

1. 遊戲開始先在 2D 全球地圖選擇中心與正方形範圍。
2. 切換到該位置的 Google 寫實 3D 場景。
3. 玩家在 3D 表面放置一名敵人。
4. 啟動既有無人機、10 個光圈、敵人 AI、打擊、爆炸與結算玩法。
5. 不修改無人機飛行控制、PC 浮動準心或 Quest 頭部追蹤。

成功標準為：Unity 可編譯、`CesiumPreview` 同時包含最新 Drone／Mission／全球流程、固定南臺校園不會疊到任意地點、任務不會在選區前自行開始、Build Settings 含遊戲與結算兩個 Scene、Play Mode 基線與 Quest APK 建置通過。

### 已完成實作

- 採用 `Cesium for Unity 1.24.0 + Cesium ion Google Photorealistic 3D Tiles` 作為全球 3D 串流層，使用既有 ion 資產 `2275207`。
- `CesiumPreview` 已由目前最新的 `QuestDev` 重建，所以包含既有無人機、Meta XR Camera Rig、任務控制器、Survivalist 敵人、爆炸與音效參考。
- 全球場景停用 `MR2FLY Generated STUST Campus` 固定模型與碰撞，避免換到其他城市時仍出現南臺校園。
- Google 寫實 3D Tiles 啟用 `createPhysicsMeshes`、畫面標示與 256 MB 快取上限，供無人機碰撞、玩家放置敵人及敵人貼地移動。
- 新增 Google Roadmap 2D 圖磚面板、Web Mercator 座標換算、地名 Geocoding 搜尋、中心準星與 250–1000 公尺正方形範圍選擇；預設為南臺科技大學 600×600 公尺。
- 2D 圖磚只在目前執行工作階段保留可見 Texture，不寫入磁碟、不做離線快取或資料擷取。
- PC 可用 `/` 輸入地名、WASD／滑鼠拖曳平移、Q/E／滾輪縮放、`[ ]` 改範圍、Enter 載入 3D。
- Quest 可用左搖桿平移、右搖桿上下縮放、A/B 改範圍、右扳機載入 3D；目前 Quest 沒有螢幕文字鍵盤，地名文字搜尋需 PC 或實體鍵盤。
- 選區確認後會更新 `CesiumGeoreference` 經緯度、嘗試取樣最精細高度、等待初始圖磚進度，再進入敵人配置。
- 3D 配置時 PC 用滑鼠點擊、Quest 用頭部中央視線加右扳機，把敵人放到選定範圍內已載入且有碰撞的 Google 3D 表面；PC Enter／Quest A 開始任務。
- 任務仍只有一名敵人。無人機開始點會自動放在選區另一側的已載入表面上方，然後呼叫既有任務控制器產生 10 個光圈。
- `MR2FLYMissionController` 保留 `QuestDev` 原本的自動隨機開局；只新增可關閉的 `beginRoundOnStart` 與 `StartConfiguredRound` 入口。全球場景關閉自動開局，原本場景行為不變。
- `MR2FLYEnemySoldier` 在有 `campusGround` 時維持原邏輯；全球場景沒有固定地面時才改用附近動態碰撞表面貼地。
- Build Settings 固定為第一項 `CesiumPreview`、第二項 `MR2FLY_Result`；Quest 開發建置腳本也會打包這兩個 Scene。
- 所有本次新增或修改的 `[SerializeField]` Inspector 欄位均有中文 Tooltip。

### 主要檔案

- `Assets/MR2FLY/Geospatial/Runtime/MR2FLYMapSelectionPanel.cs`
- `Assets/MR2FLY/Geospatial/Runtime/MR2FLYGlobalScenarioFlowController.cs`
- `Assets/MR2FLY/Geospatial/Editor/MR2FLYGlobalScenarioSetup.cs`
- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYMissionController.cs`
- `Assets/MR2FLY/Gameplay/Runtime/MR2FLYEnemySoldier.cs`
- `Assets/MR2FLY/UsedAssets/Scripts/Editor/MetaQuestProjectSetup.cs`
- `Assets/MR2FLY/Scenes/CesiumPreview.unity`
- `Assets/MR2FLY/Scenes/MR2FLY_Result.unity`
- `ProjectSettings/EditorBuildSettings.asset`
- `Builds/Android/MR2FLY-Development.apk`

### 供應商與費用決策

| 部分 | 採用方案 | 原因 |
| --- | --- | --- |
| 全球寫實 3D | Cesium for Unity + Cesium ion 的 Google Photorealistic 3D Tiles | 與現有 Unity/Cesium 專案直接相容，Quest 不必內嵌另一把無限制 Google 3D Web Service 金鑰，原點與大型地理座標處理也已有套件支援。 |
| 2D 選區 | Google Map Tiles API Roadmap | 與 Google 地圖外觀、座標和全球覆蓋一致；本次只做可視化，不快取或解析圖磚。 |
| 地名搜尋 | Google Geocoding API | Unity Runtime 沒有 Cesium ion 通用地名搜尋 API，因此測試版由 Google Geocoding 提供文字轉經緯度。 |
| 正式金鑰架構 | Quest → 已驗證使用者 → 安全代理 → Google | Google 將 Map Tiles／Geocoding 列為 Web Service；正式 APK 不應保存可被擷取的共享金鑰。 |

2026-08-03 官方價格快照：Cesium ion Community 個人非商業／評估可免費使用，每月 1,000 次 Google 3D root tile；Commercial 個人版 149 美元／月、5,000 次；Premium 個人版 499 美元／月、10,000 次。Google 2D Map Tiles 每月前 100,000 個成功圖磚請求免費，之後第一級為每 1,000 次 0.60 美元；Geocoding 另按自己的 SKU 計費。價格與授權可能變動，正式上線前須再查官方頁面。

### 金鑰與第一次使用狀態

- 專案目前沒有保存任何 `AIza...` Google API 金鑰，掃描結果為 `GoogleApiKeysFound=0`。
- `CesiumPreview > MR2FLY Global Scenario > MR2FLYMapSelectionPanel > Google Maps Api Key` 目前刻意留空。
- 測試 2D 地圖時需在獨立 Google Cloud 測試專案啟用 Billing、Map Tiles API 與 Geocoding API，建立限制 API 種類、設定每日配額／預算通知的金鑰，再由使用者自己貼入 Inspector；不得把金鑰貼到對話紀錄或 `CONTEXT.md`。
- Editor／Windows 測試也可使用環境變數 `MR2FLY_GOOGLE_MAPS_API_KEY`，避免寫入 Scene；Quest APK 無法依賴電腦環境變數。
- 金鑰留空時仍可從南臺科大預設中心直接測試 Cesium 3D 流程，但 2D 圖磚與地名搜尋會顯示停用說明。

### 工具與驗證紀錄

| 工具／方式 | 關鍵結果 |
| --- | --- |
| 官方 Cesium／Google 文件查詢 | 核對 Cesium ion 方案、Google Map Tiles 最新價格、API 金鑰安全代理建議、禁止離線快取／物件擷取及 attribution 要求。 |
| `rg`、PowerShell 唯讀掃描 | 確認 Unity 6000.0.60f1、Cesium 1.24.0、場景參考、Build Settings、Google 資產 2275207、API 金鑰為 0 與 52 個序列化欄位皆有 Tooltip。 |
| 補丁檢查與套用 | 內建 `apply_patch` 遭 Windows 沙箱 ACL 故障阻擋；改用 `git apply --check --unidiff-zero` 先驗證再套用精準差異，沒有整檔覆寫。 |
| Unity 批次編譯 | 最終 `UnityExitCode=0`；只有 Survivalist 匯入 Editor 工具既有的 5 個過時 API 警告，無 C# error。 |
| 全球場景 Editor 驗證 | `GLOBAL 2D TO 3D TRAINING FLOW VALIDATION PASSED`。 |
| Unity Play Mode 煙霧測試 | `GLOBAL FLOW PLAY MODE SMOKE TEST PASSED`：2D Canvas 建立、Mission 未提前開始、Drone 控制暫停、固定南臺校園保持停用。Batch 沒有 HMD，因此 OpenXR 的 `XR_ERROR_FORM_FACTOR_UNAVAILABLE` 為測試環境限制；Cesium ion AppDomain reload 取消訊息出現在進出 Play Mode，未使測試失敗。 |
| Quest Build Settings 驗證 | `QUEST BUILD CONFIGURATION VALIDATION PASSED`。 |
| Quest Development APK | 實際 Android Player 建置成功；`Builds/Android/MR2FLY-Development.apk`，303,053,203 bytes，建置時間 2026-08-04 00:26（Asia/Taipei）。 |

### 已知限制與回歸監看

- 還沒有可安全分享的 Google 2D／Geocoding 測試金鑰，所以本次無法自動驗證真實 2D 圖磚與地名 API 回應；不得由代理程式替使用者建立或保存秘密。
- Quest 目前能以搖桿瀏覽全球、調整範圍與確認，但沒有內建虛擬文字鍵盤；若要在純頭戴模式輸入中文地名，需由使用者確認後另接 Meta Virtual Keyboard 或語音搜尋。
- 選區大小限制的是敵人與任務配置範圍，不是 Google 3D 圖磚的硬裁切；Cesium 仍依 Camera 視錐與畫面誤差串流周邊內容。
- Google 寫實 3D Tiles 是合併的視覺／碰撞網格，不提供「這棵樹」「這台車」的獨立 GameObject 或語意資料；可看到的樹木與車輛不代表能逐一移動、破壞或放置 AI。需要互動的小物件仍應使用本地 Unity Prefab。
- `createPhysicsMeshes` 對 Quest 的 CPU、RAM 與碰撞成本高於純視覺模式；目前以 250–1000 公尺選區、SSE 32、256 MB 快取作測試基線，仍須在 Quest 3 實機量測幀率、記憶體、圖磚出現時間與碰撞穩定性。
- 3D 敵人放置只能命中已載入且法線向上的 Google 碰撞面；玩家若點到樹冠、車頂或屋頂，系統無法從 Google 網格語意判斷它不是地面，介面已提示選擇平坦處。
- 直接把測試金鑰序列化到 APK 只允許封閉測試；正式散布前必須改為安全代理或先驗證 Android 套件／簽章限制確實被 Map Tiles 及 Geocoding 端點拒絕錯誤識別。
- Batch Play Mode 無實體 HMD，不能取代 Quest 3 實機的雙眼顯示、頭部追蹤、控制器操作、網路串流與舒適性驗收。

### 目前狀態

- 狀態：`IMPLEMENTED — 等待 Google 測試金鑰與 Quest 3 實機驗收`。
- 已完成使用者確認的「2D 選區 → 寫實 3D → 放置敵人 → 原有無人機打擊任務」最小垂直切片。
- 沒有開始多敵人、虛擬鍵盤、語音搜尋、可互動車輛／樹木或正式後端代理；這些都需要使用者另行確認後才進入下一檢查點。

## GitHub 雙機同步上傳前檢查點（2026-08-09）

### 本次目標與成功標準

- 將既有 `D:\UNITY\MR2FLY` Unity 專案安全連接到私人 Repository `shenshen-666/MR2FLY`。
- Git 根目錄必須直接包含 `Assets`、`Packages`、`ProjectSettings`，不得保留誤建的巢狀 Repository。
- 不上傳 `Library`、建置輸出、驗證截圖、本機備份、Codex 本機狀態或任何實際存取權杖。
- 大型二進位紋理使用 Git LFS，完成後須驗證 Git 索引、LFS 指標、遠端 Commit 與三個 Unity 核心資料夾。

### 已完成處理

- 找出 GitHub Desktop 將 Repository 誤建於 `D:\UNITY\MR2FLY\MR2FLY`，因此遠端最初只有 `.gitattributes` 與 `.gitignore`。
- 將誤建 Repository 完整移出專案並保留於 `D:\UNITY\MR2FLY-misplaced-repo-backup-20260809-025051`，再把 Git 歷史重新定位到正確 Unity 根目錄。
- 驗證分支為 `main`、遠端為 `https://github.com/shenshen-666/MR2FLY.git`、原始 Commit 為 `3f27f04 Initial commit`。
- `.gitignore` 新增 `.utmp`、`.scratch`、`Backups`、`.agents`、`.codex` 與 `TempAssembly.dll`，保留原本的 Unity 產物排除規則。
- Git LFS 3.7.1 已在本 Repository 啟用；`.tga` 與 `.png` 交由 LFS 管理，避免約 637 MiB 的大型紋理直接膨脹一般 Git 歷史。
- 安全掃描找到 `Assets/CesiumSettings/Resources/CesiumIonServers/ion.cesium.com.asset` 含本機 Cesium ion 權杖，且 `CesiumPreview.unity` 透過 GUID 參考此資產。因此保留資產與 `.meta` 的 GUID，但準備提交的版本清空 `defaultIonAccessTokenId` 與 `defaultIonAccessToken`；原始值只保存於 Repository 外的本機備份。
- Google `AIza...` 金鑰仍未出現在準備上傳內容；既有 Google Maps Inspector 欄位與環境變數安全決策不變。

### 工具與驗證紀錄

| 工具／方式 | 關鍵結果 |
| --- | --- |
| GitHub CLI 2.97.0 | 已安裝並驗證登入帳號 `shenshen-666`，HTTPS 與私人 Repository 權限正常。 |
| `git status`、`git remote`、`git rev-parse` | Git 根目錄、`main` 分支、遠端 URL 與初始歷史均已確認。 |
| PowerShell 路徑防護與同磁碟備份 | 所有來源／目標皆解析成明確絕對路徑後才移動；未刪除 Unity 資產，誤建倉庫可還原。 |
| `rg` 僅回報檔名的權杖掃描 | 找到 Cesium ion 權杖資產；安全版本再次掃描為 0 個權杖格式命中。 |
| `git check-ignore`、`git check-attr` | 本機產物全部被忽略；大型 TGA 的 `filter/diff/merge` 均為 LFS，`text` 已取消。 |

### 最終決策與限制

- 本次只修正版本控制與同步，不改動場景、控制器、Quest 頭部追蹤、玩法或 Inspector 數值。
- 不整個忽略 Cesium server 資產，因為場景有 GUID 參考；採用「提交空權杖資產、本機復原權杖」以兼顧場景引用與機密安全。
- 新筆電 Clone 後必須自行在 Cesium 面板登入／選擇受限權杖；不得把權杖 Commit 回 GitHub。
- GitHub Free 目前包含 10 GiB Git LFS 儲存與每月 10 GiB 頻寬；本次初始大型紋理低於額度，但每次修改 LFS 檔案都會新增完整物件，後續仍須監看使用量。
- 此檢查點只記錄上傳前準備；實際 Commit、Push 與遠端資料夾驗證結果待下一個同步完成檢查點補記。

## GitHub 雙機同步完成檢查點（2026-08-09）

### 上傳結果

- 完整 Unity 專案 Commit：`21bf3ae40fa631df8c6efbd1177e604d36f1e80f`（`同步完整 MR2FLY Unity 專案`），共 1,693 個檔案。
- Git LFS 成功上傳 135 個唯一物件、662 MB；遠端 `main` 已由 `3f27f04` 前進到 `21bf3ae`。
- GitHub 遠端根目錄已確認包含 `Assets`、`Packages`、`ProjectSettings`、專案文件與版本控制設定。

### 獨立 Clone 驗證

- 在獨立工作資料夾使用 `--depth 1` Clone 私人 Repository；HEAD 與遠端 `main` 完全一致，三個 Unity 核心資料夾均存在。
- Clone 內辨識 173 個 LFS 路徑；實際下載 `Assets/Survivalist/Texture/Top/T_Military_Caps1_nmap.png`（8,589,486 bytes），其 SHA-256 與原專案完全一致。
- Clone 中 Cesium JWT、Google API key 與 GitHub token 命中皆為 0，驗證工作樹保持乾淨。

### 本機狀態與可還原性

- 原電腦的 Cesium ion 權杖已復原到工作檔，並以 Git `skip-worktree` 保持僅限本機；提交與遠端版本仍為空權杖。
- 誤建 Repository 與原權杖備份保存在 `D:\UNITY\MR2FLY-misplaced-repo-backup-20260809-025051`，確認新筆電 Clone 與 Unity 開啟正常前不刪除。
- 本次沒有修改任何場景行為、控制器、Quest 頭部追蹤、Gameplay 或 Inspector 數值。

### 新筆電第一次使用

- 使用 GitHub Desktop Clone `shenshen-666/MR2FLY`；Git LFS 會由 GitHub Desktop 一起處理，不要下載 ZIP 取代 Clone。
- Unity Hub 安裝並使用 `6000.0.60f1`，再選擇 Clone 根目錄；第一次開啟會重新產生未同步的 `Library`。
- 在新筆電的 Cesium 面板自行登入並選擇受限權杖；不得把權杖貼入對話、文件或 Commit。
- 設定權杖後，在新筆電 Repository 執行 `git update-index --skip-worktree Assets/CesiumSettings/Resources/CesiumIonServers/ion.cesium.com.asset`，避免 GitHub Desktop 顯示或誤提交本機權杖。
- 以上動作只完成同步基線，不代表 Quest 3 實機驗收或先前待確認功能已完成；後續仍維持既有暫停／使用者確認規則。

## 2026-08-10 全球地圖選區 UI 與中心範圍載入修正

### 狀態

IMPLEMENTED — Unity 編譯、PlayMode 冒煙測試與 Quest/Android APK 建置皆通過；待 Windows 中文輸入法、連線圖磚與 Quest 3 實機畫面驗收。

### 使用者回報與成功標準

- 左側必須顯示可操作的 2D 世界地圖，地圖視窗長寬比固定為 1:1。
- 綠色選區中心必須與十字準星精確重合。
- 地名、緯度、經度與範圍必須有清楚提示並可自行輸入。
- 地名欄位必須支援中文輸入，搜尋後能更新地圖中心。
- 右側資料面板不得再有文字重疊。
- 進入 3D 後，Cesium 必須以使用者選定的中心重新定位，且只顯示／請求選區附近的圖磚；不得改動無人機功能。

### 根因

- 場景中的 Google Maps API 金鑰為空，環境變數也未設定；舊程式因此直接停用 2D 圖磚與地名搜尋。
- 舊版地名欄只是文字顯示搭配鍵盤事件，並非可聚焦的 InputField，所以沒有正常的中文 IME 輸入流程與可理解的搜尋操作。
- 中心座標與範圍原本只有顯示文字，沒有可編輯欄位。
- 右側說明使用數個硬編碼的大型文字區塊，垂直空間不足而互相重疊。
- Cesium 雖會把 Georeference 原點移至所選座標，卻沒有選區裁切；Scene/Game Camera 仍能要求世界其他位置的圖磚，因而出現大範圍地球表面與不完整區塊。
- 舊 2D 圖磚刷新會在拖曳期間反覆建立相同下載請求。

### 實作結果

- `MR2FLYMapSelectionPanel`：建立真正可聚焦的地名、緯度、經度與範圍 InputField，以及「搜尋定位」、「套用座標與範圍」、「載入選區 3D」按鈕。
- 為執行期 UI 建立 EventSystem、InputSystemUIInputModule 與 GraphicRaycaster；輸入欄聚焦期間啟用 IME，保留 Unicode 中文字串。
- 左側地圖視窗固定為 900 x 900；綠色選區與中心準星的 pivot、anchoredPosition 均明確設為中央與零位移。
- 重排右側資料面板，加入欄位提示、輸入驗證與可讀的狀態訊息。
- Google Map Tiles／Geocoding 仍為有金鑰時的優先來源；無金鑰或工作階段失敗時，測試版以 OpenStreetMap 圖磚與 Nominatim 地名搜尋備援。
- OSM 圖磚只請求畫面可見範圍、避免重複請求，並保存至少七天的本機快取；Nominatim 僅在玩家明確按下搜尋時呼叫且限制至少一秒一次。
- `MR2FLYGlobalScenarioFlowController`：載入 3D 前以選定座標設定 CesiumGeoreference，建立精確的正方形 CesiumCartographicPolygon 與 CesiumPolygonRasterOverlay；裁掉選區外內容並排除完全位於選區外的圖磚。
- 概覽攝影機距離會依選區大小限制，避免小選區時攝影機落在裁切範圍外。
- 未修改任何無人機飛行、瞄準、攻擊或 Quest 頭部追蹤邏輯。

### 工具與驗證紀錄

- 以 `rg`、PowerShell 與 Unity 場景 YAML 檢查腳本、序列化欄位、API 金鑰狀態、UI 階層與 Cesium 套件 API。
- 查閱 OpenStreetMap 官方 Tile Usage Policy 與 Nominatim Usage Policy，限制備援服務為低流量原型用途。
- Unity 批次編譯：`Temp/Codex-MapUI-Compile-5.log`，ExitCode 0，`Exiting batchmode successfully now!`；沒有本次修改造成的編譯錯誤。
- PlayMode 冒煙測試：`Temp/Codex-MapUI-PlayMode-2.log`，ExitCode 0；驗證 1:1 地圖、中心對齊、中文 Unicode、座標／範圍套用、按鈕流程、500 x 500 公尺裁切多邊形與 Cesium 排除選區外圖磚。
- 測試訊息：`GLOBAL 2D TO 3D TRAINING FLOW VALIDATION PASSED`、`GLOBAL FLOW PLAY MODE SMOKE TEST PASSED`。
- Quest/Android Development APK：`Builds/Android/MR2FLY-Development.apk`，Build Successful，309,622,953 bytes，SHA256 `BFA1AC82C4D3103C703549DFECFAEF1A26F84479017BAF7C4C45C901951679DA`。

### 最終決策與原因

- 將「1:1」套用於左側 2D 地圖視窗，而非強迫整個遊戲畫面為正方形，避免破壞 Quest 雙眼輸出與右側操作面板。
- 以 Cesium Polygon Raster Overlay 裁切選區，因為單獨移動 Georeference 只能改變座標原點，不能限制相機驅動的圖磚串流範圍。
- 保留 Google 為正式來源，但加入無金鑰測試備援，讓目前專案可立即驗證操作流程；沒有在專案中寫入或保存任何 API 金鑰。
- 只修改全球場景選擇、UI 與 Cesium 載入邊界，遵守使用者「無人機功能不用動」的範圍。

### 已知限制與風險

- 本輪沒有在可視化 Unity Editor 中人工操作 Windows 中文輸入法，也沒有把新 APK 安裝至 Quest 3；目前中文輸入以程式化 Unicode 測試驗證。
- OSM／Nominatim 公共服務沒有正式產品 SLA，只適合低流量測試，正式版本應改用已申請額度的 Google 服務或付費圖資供應商。
- Android 建置仍有既存 Meta Haptics `libhaptics_sdk.so` 未符合 16 KB 對齊的警告，與本次地圖修改無關，但 Android 15+ 發行前仍應處理。
- 專案既存 Survivalist StarterAssets obsolete warnings 仍存在，本次沒有順手修改無關套件。

### 使用者已確認的下一步

- 沒有新增功能計畫；下一步僅等待使用者安裝本次 Development APK，實機驗收中文搜尋、中心／範圍輸入、2D 圖磚、選區對齊與 3D 選區載入結果。
## 2026-08-26 南部無 Google 寫實 3D 建築調查

### 狀態

DIAGNOSED — 南部選區座標已正確傳入 Cesium，沒有對應的圖磚載入錯誤；現象高度符合 Google Photorealistic 3D Tiles 僅有全球地形、但 3D 建築／樹木表面資料僅涵蓋部分區域的供應端限制。本輪未修改場景或程式，等待使用者確認是否加入 Cesium OSM Buildings 全球簡化建築備援。

### 使用者回報與期望

- 台北選區能看到 Google 寫實 3D 建築。
- 南部選區只有平坦航照／地形，沒有立體建築。
- 使用者原先預期所有可選地點都應有立體模型。

### 調查證據

- Unity Editor 記錄顯示南部選區 `23.022973, 120.225194` 已套用，之後台北選區 `25.037520, 121.563680` 也以相同流程套用；可排除緯經度未切換或南北值顛倒。
- `MR2FLYGlobalScenarioFlowController.LoadSelectedScene()` 會先呼叫 `SetOriginLongitudeLatitudeHeight()`，再建立玩家選區裁切並重建相同的 Google tileset。
- `CesiumPreview.unity` 的啟用中 3D 來源仍是 Cesium ion 資產 `2275207`（Google Photorealistic 3D Tiles），`maximumScreenSpaceError` 為 32，未切成其他地形來源。
- 最近 Editor.log 沒有與上述兩次選區對應的 HTTP、tileset 或 Cesium 載入失敗訊息。
- Google 官方 2026-08-25 更新的覆蓋說明明確指出：3D terrain 全球可用，但建築與樹木等 3D surface data 只在標示的部分區域提供，覆蓋會每日更新。
- Google 台灣官方 2019 上線公告最初只列台北、新北、桃園與台中四個 3D 城市；不能據此斷言今日所有邊界，但與南部實測只有地形的現象一致。

### 假設結論

| 假設 | 結論 | 依據 |
| --- | --- | --- |
| 南部座標沒有傳入 Cesium | 排除 | Editor.log 記錄正確南部中心，程式執行路徑明確。 |
| 選錯 tileset 或網路請求失敗 | 大幅弱化 | 南北使用同一 ion 資產，南部仍有地形且無對應載入錯誤。 |
| 裁切或 LOD 把建築消失 | 大幅弱化 | 同一 600 公尺裁切／LOD 在台北可顯示建築；南部呈現的是正常但平坦的供應端表面。 |
| Google 該南部區域缺少攝影測量 3D surface | 高度支持 | 官方覆蓋限制、南北 A/B 實測與 Unity 記錄共同吻合。 |

### 建議修正與取捨

- Google 缺少的攝影測量模型不能由 Cesium 或本專案設定補出。
- 若需求優先順序是「全球盡量都有立體建築」，建議加入 Cesium OSM Buildings（ion 資產 96188）與 Cesium World Terrain 作為獨立簡化模式／備援。Cesium 官方說明其覆蓋全球、超過 3.5 億棟且每季更新，但實際完整度仍取決於 OpenStreetMap 當地資料。
- OSM Buildings 是依建築輪廓與高度擠出的簡化模型，沒有 Google 攝影測量材質，也不會自動提供可分離的真實樹木、車輛等小物件。
- 為避免來源混淆與雙重幾何，建議每次選區只啟用一種基底：有 Google 寫實覆蓋時用 Google；沒有時關閉 Google，改用 World Terrain + OSM Buildings，並顯示正確來源標示。
- Google 沒有公開供遊戲執行期直接查詢單點 3D surface 覆蓋的穩定 API；若要求全自動切換，需要另設可靠偵測規則及誤判處理。最穩定的第一版是讓玩家在「Google 寫實（部分地區）」與「全球簡化建築」間選擇，或在載入後提供一鍵切換。

### 工具與紀錄

- 使用 Unity 缺陷調查流程檢查 `CONTEXT.md`、場景 YAML、地圖選區／全球流程腳本、Cesium 1.24.0 設定與 Editor.log。
- 使用 Google 官方 Photorealistic 3D Maps Coverage、Map Tiles API 文件及 Google 台灣官方公告核對供應端限制。
- 使用 Cesium 官方 OSM Buildings、Global 3D Content 與 Unity Quickstart 文件核對全球簡化建築備援可行性。
- 嘗試開啟 Google 官方互動式覆蓋地圖時遭本機 Windows 沙箱 ACL 阻擋；改以官方頁面原始碼與公開文件核對，沒有保存或輸出頁面中的任何 API 金鑰。

### 使用者已確認的下一步

- 尚未確認切換策略；本輪不加入新資料源、不變更場景，也不修改無人機功能。等待使用者選擇是否實作「Google 寫實優先，缺少時使用 OSM 全球簡化建築」或手動雙模式。

## CesiumPreview 軍用 FPV 靈活度調校檢查點（2026-09-04）

### 本次目標與成功標準

- 以目前實際整合場景 `CesiumPreview` 為準，不再把 `QuestDev` 當成本輪遊玩場景。
- 確認無人機、任務、全球選區流程、FPSView、四個槳葉與 PC／Quest 輸入路徑仍存在。
- 一般飛行調整為 80 km/h，攻擊飛行調整為 140 km/h，並保留輕型 FPV 的快速加速與轉向。
- 驗證 `Left Shift` 按住進入攻擊、放開退出；Quest 對應仍為右手食指扳機，不能平滑或強迫旋轉頭部 Camera。
- Unity 執行驗證與 C# 編譯都必須 0 errors，所有本輪新增 Inspector 說明均為中文 Tooltip。

### 實作與場景結果

- `_Drone [Quad]` Prefab 與 `MR2FLYDroneController` 的一般速度已同步為 `22.2222 m/s（80 km/h）`、垂直速度 `10 m/s`、一般加速度 `50 m/s²`、模型最大視覺傾斜 `18°`。
- `CesiumPreview`、`MR2FLYMissionController` 與場景重建工具的攻擊參數已同步為：速度 `38.8889 m/s（140 km/h）`、加速度 `35 m/s²`、方向反應 `2.4`、最大導引角 `45°`、PC 準心靈敏度 `0.01`、回正速度 `1.8`。
- 一般飛行速度更新由比例式 `Lerp` 改為有明確物理單位的 `Vector3.MoveTowards`；`acceleration = 50` 現在表示每秒最多改變 50 m/s，快速反應同時避免單幀瞬間反向。
- `CesiumPreview` 的 `MR2FLY Global Scenario` 直接參考 Drone 與 Mission；Mission 的 `beginRoundOnStart` 維持關閉，玩家完成全球選區與敵人放置後才由流程控制器開始回合。
- FPSView 下的 `OVRCameraRig/TrackingSpace/CenterEyeAnchor`、四個槳葉參考、PC `WASD/Space/Ctrl`、Shift 與 Quest 搖桿／按鍵讀取路徑均保留；沒有變更 Quest 頭部追蹤的 1:1 規則。

### 速度基準與最終決策原因

- [DJI FPV 官方規格](https://www.dji.com/support/product/dji-fpv)列出手動模式最高水平速度 39 m/s（約 140.4 km/h）與 0–100 km/h 約 2 秒，證明 140 km/h 可作為高性能 FPV 的攻擊上限參考。
- [烏克蘭國防部官方測試](https://mod.gov.ua/news/stijki-do-vorozhogo-reb-ukrayinski-droni-na-optovolokni-hizhak-reboff)記錄光纖 FPV 測試速度最高 143 km/h，支持 140 km/h 作為軍用突擊速度量級。
- 一般飛行沒有直接設為 140–160 km/h，因為本遊戲需要在建築與光圈間精確操作，而且 Quest／PC 都有暈眩硬性限制；採用 80 km/h 讓巡航明顯靈活，140 km/h 只在玩家持續按住攻擊鍵時啟用。
- 這是可玩的軍用 FPV 模擬基線，不宣稱重現特定真實機型的電機、重量、風阻、電池壓降或飛控 PID。

### 工具調用與驗證結果

| 工具／方式 | 結果 |
| --- | --- |
| `rg`、PowerShell 唯讀掃描 | 確認 Editor 當時開啟場景為 `CesiumPreview`、Build Settings 索引 0 也是 `CesiumPreview`；核對 Global Scenario、Drone、Mission、FPSView、槳葉、序列化參數與中文 Tooltip。 |
| 官方網路資料查詢 | 使用 DJI 與烏克蘭國防部的一手規格／測試資料決定 80／140 km/h 分層，不採用來源或條件不明的單一極速數字。 |
| `apply_patch` | 精準同步 Runtime、Prefab、`CesiumPreview`、場景重建工具與中文文件；沒有修改 `QuestDev` 的場景覆寫。 |
| Unity 6000.0.60f1 Batch 驗證 | PASS：`CesiumPreview` 一般速度 80.0 km/h、垂直 10.0 m/s、攻擊速度 140.0 km/h、0.3 秒轉向 42.4°、Shift 按住／放開、四槳葉與 FPSView 均通過。暫時測試腳本與 `.meta` 已自動刪除。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:q` | PASS：0 errors、7 warnings；只有既有 2 組 Unity／Meta 組件版本衝突與 5 個 Survivalist Editor API 過時警告。 |

### 已知限制與使用者已確認的下一步

- 尚未在 Quest 3 實機驗證 140 km/h 下的扳機放開、頭部導引、90 FPS、網路圖磚負載與暈眩程度；批次測試 PASS 不等於實機舒適性 PASS。
- 驗證日誌仍看見既有 Cesium 大三角形物理網格警告，且一次 Google/Cesium 3D Tiles 請求遇到 HTTP 429 限流；這些可能影響圖磚碰撞與載入穩定性，但本輪沒有擴張範圍去改地圖架構。
- 既有 Meta Haptics 日誌仍可能出現取樣率為 0 的訊息；本輪飛行控制沒有呼叫或修改 Haptics。
- 此處記錄的 `MR2FLY_Result` 缺失已於同日後續的「結算場景重建檢查點」解決；保留本句作為問題發現歷史，不再是目前阻塞。
- 使用者尚未確認新的後續功能。本檢查點完成後只等待使用者在 `CesiumPreview` 實際操作並回報 80／140 km/h 的手感與舒適性，不自行開始下一項改動。

## 爆炸後結算場景重建檢查點（2026-09-04）

### 本次目標與結果

- 使用者確認要重建爆炸後的獨立全黑結算畫面，結算內容維持先前設計，不新增或刪減計分項目。
- 已重建 `Assets/MR2FLY/Scenes/MR2FLY_Result.unity` 與 `.meta`；場景 170 行內容逐行等同 Git 歷史版本，並保留原 GUID `2f1b19f4b2bb4b749b23396e85693a53`。
- Scene List 維持第一項 `CesiumPreview`、第二項 `MR2FLY_Result`，兩項都啟用；`MR2FLYResultScreen` 按 `R`／Quest 右手食指扳機時載入索引 0，因此會重新開始目前的 `CesiumPreview` 流程。
- 結算內容維持：完成時間、依序通過光圈數與路線得分、是否擊殺與 50 分、被發現次數與扣分、最終總分，以及重新開始提示。
- `CesiumPreview` 的爆炸後流程仍先保留特效 1.1 秒，再用 0.65 秒淡入全黑並載入 `MR2FLY_Result`。
- 修正 `MR2FLYMissionSceneSetup.RebuildResultScene()`：未來使用選單重建時，Scene List 第一項會保持 `CesiumPreview`，不再退回舊 `QuestDev`。
- 本次沒有新增可在 Inspector 編輯的欄位，因此沒有新增 Tooltip；既有欄位的中文 Tooltip 不變。

### 工具調用、驗證與決策

| 工具／方式 | 結果／決策原因 |
| --- | --- |
| `git log`、`git rev-list --objects`、`git show` | 找回原結算 Scene、原 `.meta` 與 GUID；優先精確復原而不是重新設計，符合「與之前一樣」。 |
| `rg`、PowerShell 唯讀檢查 | 確認 `MR2FLYRoundResult.Set` 的七項資料、淡黑 Coroutine、`SceneManager.LoadScene`、重新開始輸入與 Build Settings 引用均仍存在。 |
| `apply_patch` | 只重建 Scene／`.meta` 並修正重建工具的整合場景常數；沒有修改計分、爆炸、HUD、無人機或 Quest 頭部追蹤 Runtime 邏輯。 |
| Unity 6000.0.60f1 一次性 Batch 驗證 | PASS：`CesiumPreview -> MR2FLY_Result`、原 GUID、全黑 Camera／Canvas、7/7 中文結算文字、100 分測試資料，以及 `1.10 + 0.65` 秒淡黑設定全部通過；暫時測試腳本與 `.meta` 已自動刪除。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:q` | PASS：0 errors、7 warnings；只有既有 2 組 Unity／Meta 組件版本衝突與 5 個 Survivalist Editor API 過時警告。 |

### 目前限制與使用者已確認的下一步

- 自動驗證已實際建立結算 UI 並核對資料，但本輪沒有重新在 Quest 3 實機撞擊敵人，也沒有量測結算畫面的 VR 舒適性；不把 Batch PASS 當成實機 PASS。
- 使用者沒有確認新的功能計畫。下一步只等待在 `CesiumPreview` 手動完成一次「攻擊碰撞 → 爆炸 → 淡黑 → 結算 → R／Quest 扳機重新開始」並回報畫面結果。

## T 鍵自動起飛與 Cesium 貼地出生檢查點（2026-09-09）

### 本次目標與成功標準

- `CesiumPreview` 任務開始後，無人機先停放於 3D 地面，不能因圖磚碰撞尚未載入而偶爾浮空。
- 玩家按下 `T` 時，同步啟動槳葉／飛行音效並自動垂直升高 1.5 公尺；到位停穩後才開放一般飛行與突擊操作。
- Quest 左手主要按鍵與一般手把南側按鍵沿用同一啟動路徑；`G` 在起飛途中仍可中止並進入既有降落流程。
- 新增的 Inspector 數值必須有中文 Tooltip，且不修改既有飛行速度、頭部追蹤、任務計分或爆炸流程。

### 根因與實作結果

- 全球流程原本把 `droneStartHeight` 設為 12 公尺；地表射線失敗時還會退回敵人的 Y 座標。兩者混合了「腳架離根節點的停放偏移」與「玩家啟動後的起飛高度」，因此可能直接浮在地面上方或落在不可靠高度。
- `ConfirmEnemyPlacement()` 現在必須先命中已載入且坡度可停放的 Google 3D 地表；未命中時留在配置階段並提示稍候重試，不再猜測出生高度。
- 停放偏移改為 1.25 公尺，沿用此無人機既有根節點到腳架底部的距離；按鍵後的相對升高另由 `takeoffHeight = 1.5` 管理，兩個概念分離。
- `MR2FLYDroneController` 加入單一自動起飛狀態：以 `takeoffSpeed = 2 m/s` 垂直升高，最後一個物理步精確落在目標 Y 並清除速度。起飛期間保持機身水平、槳葉與飛行聲運作，但拒絕突擊；抵達後回到原本控制流程。
- `takeoffHeight` 與 `takeoffSpeed` 已同步寫入 `_Drone [Quad]` Prefab，兩項都有中文 Tooltip；`CesiumPreview` 的 `droneStartHeight` 場景值已同步為 1.25。

### 工具調用與驗證結果

| 工具／方式 | 結果 |
| --- | --- |
| `rg`、PowerShell、`git diff` | 確認 `T`／Quest／手把啟動輸入共用 `StartFlight()`，追出 12 公尺與射線失敗備援的浮空根因，並核對場景、Prefab 與 Runtime 序列化值。工作樹原有的敵人配置、鏡頭引導及 XR 設定修改均保留。 |
| `apply_patch` | 只修改起飛狀態、停放高度檢查、Prefab 預設值與此檢查點；沒有重構旁支系統。 |
| Unity 6000.0.60f1 可視化 Play Mode 驗證 | PASS：`TAKEOFF AND GROUND SPAWN VALIDATION PASSED`。確認設定為 1.5 公尺／2 m/s／1.25 公尺、實際升高 1.5 公尺並停穩、起飛前拒絕突擊、起飛後恢復突擊。臨時 Editor 驗證腳本與 `.meta` 已移除。 |
| `Editor.log` 唯讀核對 | 找到上述 PASS 訊息。驗證器最初兩次只暴露測試環境問題：Domain Reload 後回呼需恢復、測試物件需模擬 Prefab 的 AudioSource，以及 Cesium 初始化期間應以遊戲時間而非牆鐘計時；修正驗證器後正式功能通過，這些臨時碼未留在專案。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:q` | PASS：0 errors、7 warnings；只有既有 2 組 Unity／Meta 組件版本衝突與 5 個 Survivalist Editor API 過時警告。 |

### 最終決策原因、限制與下一步

- 選擇「地表命中後停放 1.25 公尺，再由按鍵相對升高 1.5 公尺」，因為這能同時保證腳架貼地與每次起飛高度一致，不會讓場景絕對 Y 或敵人高度滲入飛行控制。
- 地表未載入時阻止開始，比猜一個高度後讓無人機浮空或埋地更可靠；代價是網路圖磚尚未完成時，玩家需要稍候後再按一次開始。
- Play Mode 驗證直接呼叫與 `T`／Quest／手把共用的啟動方法，尚未替代 Quest 3 實機按鍵與舒適性驗收。既有 Cesium 大三角形網格與圖磚請求警告不屬於本次修正。
- 使用者尚未確認下一項功能；下一步只等待在 `CesiumPreview` 手動驗收「出生腳架貼地 → 按 T 槳葉啟動 → 自動升高 1.5 公尺 → 正常操控／按 G 降落」，不自行開始其他改動。

## 隱蔽航線、10 公尺半徑與自由得分檢查點（2026-09-10）

### 本次目標與成功標準

- 目前整合場景維持 `CesiumPreview`，每回合仍產生固定 10 個光圈。
- 航線需要朝敵人前進，同時盡量利用目前已載入且具有 Collider 的建築遮蔽，降低進入敵人初始視野的機會；較隱蔽的候選相近時優先較短路線。
- 使用者所說的「半徑 10 公尺」按字面實作，因此每個光圈半徑為 10 公尺、直徑為 20 公尺。
- 光圈取消順序限制；每個光圈第一次通過立即加 10 分，同一光圈不能重複計分，並播放得分音效。
- 新增的 Inspector 可調欄位必須有中文 Tooltip，且不修改無人機飛行、攻擊、敵人計分或 Quest 頭部追蹤規則。

### 實作結果與最終決策原因

- 航線產生器會比較 16 條隨機三次貝茲候選路線，檢查光圈體積與相鄰飛行線段是否碰撞建築，並依總路程、偏離量、敵人初始視野角度與敵人到光圈間的遮蔽射線計分，選出當次候選中成本最低的路線。
- 候選路線從前半段就開始側向繞行，末段優先接近敵人背面；這比接近敵人後才急轉更容易避開大型建築。若 16 條候選都無法形成完整無碰撞路線，才使用較高且接近直線的安全備援。
- 光圈欄位由舊 `checkpointDiameter` 遷移為 `checkpointRadius`，保留 `FormerlySerializedAs` 以免舊場景資料遺失；`CesiumPreview` 已明確序列化為 10。光圈中心最低高度會自動提升至至少「半徑 + 1 公尺」，避免放大後切入地面。
- 得分改由光圈本身保存一次性的完成狀態，不再比較光圈索引。完成後該圈變成低透明灰色並關閉 Trigger；結算文字同步由「依序通過光圈」改為「通過光圈」。
- Mission 可選填自訂得分 `AudioClip` 與音量，兩者都有中文 Tooltip；未指定素材時即時建立 0.18 秒、22.05 kHz 的雙音短提示，透過 2D `AudioSource` 播放，確保 PC 與 Quest 不因玩家位置而聽不到。
- 初始化 `AudioSource` 採 Unity 明確的 `== null` 檢查，而非 `??`；原因是 Unity 被銷毀物件的假 null 不遵循一般 C# 合併運算子的判定方式。

### 工具調用與驗證結果

| 工具／方式 | 結果 |
| --- | --- |
| `rg`、PowerShell、`git diff` | 核對任務控制器、光圈、結算文字與 `CesiumPreview` 序列化值；原有敵人配置、無人機、XR 與其他工作樹修改均保留。 |
| `apply_patch` | 精準修改三個 Gameplay Runtime 腳本、`CesiumPreview` 的光圈半徑與本檢查點；臨時驗證程式在完成後已刪除。 |
| Unity 6000.0.60f1 可視化 Play Mode | PASS：`STEALTH ROUTE AND CHECKPOINT VALIDATION PASSED`。固定測試以 36 x 30 x 36 公尺建築阻擋直線，從 16 條候選選出成本 519.2、敵人可見取樣 1 的繞行路線；10 個光圈均為 20 公尺直徑、未切入地面且未碰撞建築。 |
| Play Mode 計分與音效測試 | PASS：先穿第 8 圈立即得分，再穿第 1 圈仍得分；重穿第 8 圈不重複得分。2D AudioSource 進入播放狀態，內建提示音長度為 0.18 秒。 |
| Unity 重新匯入／編譯 | PASS：刪除臨時驗證腳本與 `.meta` 後重新編譯完成，Editor 回到正常的 `CesiumPreview`，沒有停在 Safe Mode 或編譯進度。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:q` | PASS：0 errors、19 warnings；只有既有 Unity／Meta 組件版本衝突、地圖 JSON 欄位未由 C# 直接指派及 Survivalist Editor API 過時警告。 |

### 驗證過程中發現並修正的問題

- 初版將敵人物件視為末段線段障礙，會讓所有朝敵人收束的候選失敗；線段檢查現在只忽略任務本身的無人機、敵人與光圈，仍保留建築碰撞。
- 初版用一般 C# `??` 取得 AudioSource，在 Unity 假 null 情況會觸發 `MissingComponentException`；改成明確 `== null` 後通過 Play Mode。
- 初版側向偏移開始得太晚，無法繞過測試建築；把第一控制點也套用完整側向偏移後，確定能在前半程提前繞行。

### 已知限制與使用者已確認的下一步

- 「最佳航線」表示本回合 16 條候選中依上述成本最低者，不是全地圖導航網格上的數學全域最短路徑；敵人開始移動或轉身後也不會動態重算光圈。
- 遮蔽與碰撞判斷只依航線產生當下已載入且具 Collider 的 Cesium／場景幾何；遠方圖磚尚未載入時，無法預先把該幾何當成掩體。
- 本輪已在 Unity Editor Play Mode 驗證流程與音效狀態，但尚未在 Quest 3 實機驗收音量、空間負載與舒適性；不把 Editor PASS 視為頭戴裝置實機 PASS。
- 本輪只更新目前使用的 `CesiumPreview`，沒有修改舊 `QuestDev` 場景覆寫。下一步等待使用者在 `CesiumPreview` 實際飛行確認光圈大小、路線隱蔽程度與提示音手感；未經確認不擴增動態重規或其他玩法。
