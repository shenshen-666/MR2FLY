## 最新完成｜2026-11-08～09 地圖外圍遠景、地表重塗、自製自然素材、飛行範圍與防空飛彈（未 commit）

- 外圍遠景：
  - 主地形四周接 8 塊同材質的鄰接 Terrain；邊塊與主地形同解析度 2049／1024，接縫一對一。邊界外 150m 後漸起山丘與山脈。
  - 南北河谷（11-09 重做）：主地形峽谷修整、外圍河谷、河流出口共用一條中心線。河流順著原本的流向出界再慢慢轉彎，水面坡降延續，接縫沒有斷層。
  - 修正河流在接縫「消失」：原因是 `CopySerialized` 覆寫網格後 GPU 仍用舊頂點。
- 遠方霧氣：線性霧 220～960m，天空盒地面色＝霧色。
- 地表：主地形與外圍同一套 Poly Haven CC0 草原森林組塗層（道路、河岸泥、焦土原位保留）。使用者同意後，邊界 150m 內的峽谷高度修成約 38 度的 V 形河谷。
- 自製自然素材（Blender，9 種×5）：岩石、岩壁、原木、樹樁、樹枝、灌木、草、花、蘑菇。
  - 岩石用三向投影著色器。
  - 三個遊戲場景的舊 UNS／Kenney 素材已全部替換，舊腳本路徑也改指向新素材。
  - 已刪 64 個舊素材，含使用者同意一起刪的兩個 UNS 示範場景；只留 4 個仍被地形使用的貼圖／材質。
- 飛行範圍（`MR2FLYFlightBoundary`）：
  - 離邊界 90m 內：ElevenLabs 英文老練軍官語音加中英字幕，12 秒返回倒數（無紅框、面板、箭頭）；回到 140m 以上即解除。
  - 倒數歸零或越界 150m：發射 Blender 製作的防空飛彈。命中後播攔截回放，結算「任務失敗　違反軍令」。
  - 飛彈途中飛回邊界內 20m：飛彈中止，從側面掠過、在玩家後方空中自毀，指揮所以 ElevenLabs 語音嚴厲告誡；之後再越界不警告、直接發射。
- 無人機受擊音效改成 4 種隨機變化。飛彈爆炸改用 Freesound #438516（craigsmith，CC0）剪出的 3.8 秒單次撞擊。
- 河道黑線：其實是背光的近垂直壕溝壁。
  - 先抬高河面：平均 0.9m、最多 3.36m，不超過較低岸頂、往下游不升高、兩端與踏石附近不動。
  - 使用者再同意把岸壁削成約 32 度緩坡（`MR2FLYRiverBankSoften`）：只降低，人造物周圍與邊界 150m 內不動；之後重塗地表並重烘導航與遮擋剔除。
  - 橋頭、渡口的保護區內仍留一小段陡壁。
- 平地疏伐（使用者要求，兩輪）：
  - 22 度以內的雲杉移除約 68%，灌木約 70%（地形層與場景物件），草與花不動。
  - 樹冠、外圍密度、外圍種樹只算雲杉，修正樹木層混入灌木、草後的錯誤。
  - 地表塗層新增孤立斑點融合，去掉單格造成的菱形碎石塊。
- 移除主地形細節層的舊 `UNS_Grass` 貼圖草（淺米色扇形，在編輯器裡選不到）；`UNS_Flower` 細節層保留。
- 防空飛彈擊落無人機時，回放命中瞬間的爆炸聲改為 2D 全音量；中止自毀改為半 3D、100m 內不衰減。
- 無線電語音改用真實對講機音效：開頭按鍵喀聲、講話時的靜電底噪、結尾放開按鍵聲（Freesound #810922 CC BY 4.0、#760245 CC0）。
  - #810922 發行時須標示作者，見 `Gameplay/Audio/Boundary/RadioFX/CREDITS.txt`。
- 字幕分段依序顯示、不標說話者；擊落回放只留側面慢動作。
- OVRCameraRig 重複錯誤：
  - 原因：回放複製玩家無人機當替身，連 VR 鏡頭一起複製；元件停用時 Awake 仍會執行。
  - 修正：替身先刪掉整組 OVRCameraRig 與攝影機再啟用。實測攔截回放後此錯誤 0 次。
- **擊殺回放最終版（使用者決定改回現場鏡頭，第三人稱追尾版的無人機顯得太小）**：
  - 用撞擊點旁、避開遮擋的現場鏡頭（`ChooseSceneCam`），只播撞擊前 1.4 秒慢動作，不切視角；爆炸後從同一位置接著慢慢繞。
  - `replaySeconds`、`chaseDistance` 移除。
  - Play 實測：無人機從遠處衝向鏡頭旁，看得清楚；OVRCameraRig 錯誤 0。
  - **使用者實玩仍看到第一人稱**：Console 顯示「Destroying GameObjects immediately is not permitted during physics trigger/contact」＋ OVRCameraRig 錯誤。
    - 原因：實際撞擊由 `MR2FLYDroneController.OnCollisionEnter`（打擊模式）觸發，回放在碰撞回呼裡同步開始，建替身時不能 `DestroyImmediate`，VR 鏡頭刪不掉、回放中斷，畫面停在第一人稱。
    - 修正：`PlayRoutine` 開頭先等一幀再建替身。
    - 測試腳本無法用手動移動的無人機觸發真正的碰撞，只驗證了直接呼叫路徑正常；使用者實際俯衝確認回放已正常（現場鏡頭）。
  - 以下第三人稱版紀錄已作廢，留作歷程。
- （已作廢）擊殺回放（俯衝打擊）：使用者要求第三人稱、不切視角。
  - 全程由第三人稱鏡頭追在無人機後上方 7m（`chaseDistance`），從撞擊前 4 秒（`replaySeconds`）開始，最後 1.4 秒慢動作，鏡頭不切換。
  - 爆炸後從鏡頭當下位置接著慢慢繞現場（每秒 0.2 弧度）。
  - 原本切到現場鏡頭的 `ChooseSceneCam`、`ClearSight` 已不用而移除。
  - Play 實測（模擬 3 秒俯衝撞向 NPC）：全程不切鏡；替身一直在畫面正中央；鏡頭跟隨距離約 10.7m（平滑時間 0.25→0.08，原本落後到 16m）；爆炸後接著繞場；OVRCameraRig 錯誤 0。紀錄與截圖在 `strike-replay.txt`、`strike-replay-*.png`。
- 作戰區改成與部署畫面的戰場地圖同大：飛出地圖邊界才警告（原本邊界內 90m 就警告，南入口常誤觸），回到邊界內 30m 解除。
- 飛彈引擎聲：3D 音源的不衰減距離 40→70m（遠處約 +5dB）。已改 `MR2FLYFlightBoundarySetup` 並重跑 `Apply Flight Boundary`，Prefab 已套用（MinDistance 70）。
- 補給營篝火（`SupplyCamp/Campfire Pit`）改為持續燃燒：三個粒子改為循環＋預熱，移除自動銷毀元件。只改場景實例，共用 WFX Prefab 不動。
- 已重新烘焙導航（活動點全部可達、NPC 60/60）與遮擋剔除。
- 待辦：
  - Quest 效能未測。
- 詳細紀錄：`Docs/Environment_Audit/2026-11-08/地圖外圍遠景與飛行範圍.md`。證據在 `Logs/FlightBoundary-2026-11-08/`。

## 2026-11-06（六）南營樣板套用到北哨站、東觀測區、南入口（未 commit）

- 使用者要求把南營樣板套到其他三營，依地形與功能調整，並避免物件之間、物件與地形之間穿模。只用既有 Prefab 和自製營地擺件，不改地形。南入口照先前決定不放營房或寢帳。動態草已關閉，所以不做小徑。
- 三營共 152 件：
  - 北哨站 52 件（山頂據點：後排寢區、地圖桌、彈藥點、南緣兩座機槍陣地、北高台觀測點與伐木點）。
  - 東觀測區 39 件（西緣觀測陣地；反斜面平地放休息區與補給點）。
  - 南入口 61 件（閘外錯位路障檢查站、推離路面的殘車、轉運集結場、維修點、東西向閘門線木牆）。
- 防穿模做法：零件逐一做 OBB 分離軸檢查，包含無碰撞模型與草叢；地形取朝下面 5×5 點，不懸空且埋入有上限，大型物件可順坡微傾 4～8 度；避讓道路、車道、NPC 活動點與樹幹。四營峭壁上的樹樁改成高台或林緣伐木點。
- 南營 11/04 樣板順帶修正：18 處問題（懸空、埋入過深、與草叢重疊），以重貼地、順坡貼地、停用 3 叢草叢處理。四個樣板稽核結果都是 0 問題。
- 導航重新烘焙，存到 `WarLayout/CampTemplatesNavigation/`：
  - 60/60 NPC、車路 672/672 完整，活動點 110/110。
  - 本輪物件造成的 4 處阻擋都已修正：移除東營沙包牆和疊箱、移動閘外機槍陣地、移除一堆板材、拿掉低矮物件的碰撞。
  - 補給營 `Patrol 02`／`Patrol 06` 先前回報不可達是檢查方法誤判：取樣只用 AllAreas，吸到車輛導航網格。改用 NPC 實際使用的人物代理篩選（agentTypeID 0）後可達，場景不需修改。
- NPC 分布平均化（使用者追加）：
  - 三營 NPC 原本全擠在中心 9m 內。
  - 活動點：新增 16 個，另把 8 個「營地內」通用點移到新擺設旁，共 126 個，全部可達。新點包括陣地、寢帳、反斜面、北高台、閘外檢查站、轉運場。
  - 60 名 NPC 起始位置依職務分散到對應活動點旁。北哨站、東觀測區、南入口的散布半徑從約 4.4m 提高到 23～39m。
  - 重跑 `Apply Activity Points` 選單會清掉這些點。
  - 詳見紀錄文件的「NPC 分布平均化」一節；尚未 Play 實跑。
- Play Mode 的 `State could not be found`／`Invalid Layer Index '-1'` 警告：
  - 持槍士兵控制器沒有 Talk、Listen，聊天時直接播放而觸發警告。
  - 已改成 `MR2FLYNpcDutyAgent.Play` 遇到缺少的狀態時改播 Idle。
  - Play Mode 強制測試加上實跑約 75 秒，Animator 警告為 0。
- 中途 Unity 關閉，場景曾以二進位格式存檔。比對後只少了人物導航資料，已重新烘焙並以文字格式存回。
- 詳細紀錄：`Docs/Environment_Audit/2026-11-06/三營套用南營樣板.md`；證據：`Logs/CampTemplates-2026-11-06/`。未 Play 實跑、未建置 Windows、未測 Quest、未 commit。

## 進行中｜2026-11-25 NPC 對話字幕與「說到做到」（未 commit）

- 決策：用本機情境台詞庫，不接 AI 模型（使用者選擇）。
- 新元件 `MR2FLYNpcSpeech`（第一次有人說話時自動建立）：
  - 無人機飛行中、距離說話者 40m 內，才在畫面下方顯示「職務＋姓氏：台詞」，最多 3 句、每句 3.2 秒。參數都有 Tooltip。
  - 台詞來源：
    - 聊天：18 個話題，兩人輪流，同一聊天點維持同一話題。
    - 示警、無線電通報（含方位、距離、營地）、支援回覆、取槍、開火、請求裝甲、逃跑、躲藏、閃避。
    - 瞭望員：發現敵機、通報、例行回報。
- 說到做到：話題裡句尾帶「|活動」的台詞（例如「我再去搬一箱|Haul」），說話者說完就結束聊天。接下來 90 秒內該活動分數 ×4，開始做之後清除意圖（`MR2FLYNpcDutyAgent.Intend`）。
- 已驗證（Play）：
  - 示警字幕正常，例如「哨兵 曾：上面有東西！注意東北邊！」。
  - 聊天字幕輪流正常，瞭望員例行回報正常。
  - 字幕顯示位置與樣式正確（`.scratch/npc-utility-ai/speech_c.png`）。
- 「說到做到」與 18 個話題、50 個姓氏：已在 Play 測試，見下方「續」。

### 續｜話語與行為環環相扣
- 話題依真實狀態挑選：帶行動的話題，以「說那句話的人」對該活動的 `Desire`（本營地同類活動點最高效用）加權。累了聊休息、有貨聊搬貨、哨位空聊補位；做不到的權重 0.05。
- 說了就做：
  - 承諾句說出時，若說話者做不到（職務不負責或沒箱子），改說自己現在最想做、做得到的事（取自 StartLines），並以那件事為意圖。
  - 意圖期間該活動只要可行，就直接選它（最近的點），不受體力或社交需求影響。
- 邊做邊說（`Narrate`，同一人 15 秒冷卻）：
  - 開始活動 30% 機率交代一句；剛在聊天說過要去做的不重複。
  - 拿起箱子、放下箱子、坐下休息，各有 40–50% 機率說一句。
- 示警不再重複：同一事件第一次大喊完整示警，之後只有 30% 機率補一句「它還在{方位}盤旋」之類的追蹤句。
- 瞭望員例行回報：喊叫範圍內有地面人員在警戒時，改說「收到地面示警，正在搜索目標」，不會在士兵開火時還回報「沒有異狀」。
- Play 驗證：
  - 多數意圖在 10–20 秒內實際開始對應活動，例如補位→站哨、休息→休息、搬貨→搬貨。
  - 休息點滿或箱子被搬完時，會延後到可行時才去做。
  - 重複示警已變化；Console 無例外。
  - 「邊做邊說」的字幕本次未直接觀察到（無人機附近的人都進入警戒），之後需要在不驚動 NPC 的距離再確認。

## 最新完成｜2026-11-10（續）任務目標改用 Quantum 寫實角色、按鈕音效裁剪（未 commit）

- 素材：Fab「Quantum Modular Character Free Sample」。使用者第二次下載的「其它文檔」zip 才有角色 FBX（`fbx_all_assets_extracted/FBX/*.fbx`）；但這次下載把第一次的 PBR 貼圖資料夾覆蓋掉了。FBX 已複製到 `NPC/SourceAssets/QuantumTarget~/fbx/`（Unity 不匯入），貼圖仍待使用者重新下載。
- Blender（`QuantumTarget~/build_target.py` → `NPC/Quantum/QuantumTarget.fbx`，另存 `quantum_target.blend`）：
  - 刪除看不到的牙齒；背心 55k → 9k、腰包 → 5k、長褲 → 8k、槍套 → 3.5k、身體 → 15k；共 163k → 66.5k 三角面，高 1.83m。
  - 骨架 0.01 縮放烘進網格。
  - 踩到的坑：
    - 網格「Head」與骨骼「head」在 FBX 中同名，骨骼會消失，因此網格改名 `HeadMesh`。
    - 匯入時不能勾 ignore_leaf_bones，否則末端的 head 骨骼會被刪掉。
- Unity：Humanoid Avatar 有效（自動對應 Head=head、Neck=neck_01）。共用 CampNpc 控制器，走路動作與朝向實測正常（腳尖 +Z、左手在 −X，與 Survivalist 一致）。
  - 誤判紀錄：一度以為身體朝後並轉了 180°；其實是蒙皮網格 bounds 不隨動畫更新造成量測錯誤，已改回。
- `MR2FLYQuantumTargetSetup`：
  - 選單 Build：建材質、四種外貌、替換 Target0~3 的 Visual、更新名稱與特徵。只改外貌 Prefab，不動場景。
  - 選單 Capture Portraits（Play Mode）：拍部署畫面照片。Edit Mode 取樣 Humanoid 動作對這副骨架不可靠（會背對鏡頭），所以改在 Play Mode 實際播放待機動作後拍照。
  - 有貼圖時自動套用 BaseColor／Unity_Normal／MetallicSmoothness；換色以亮度保留布料細節。沒有貼圖時用接近原色的純色。
- 四種目標：
  - 0 鴨舌帽背心兵：帽＋背心＋槍套＋藍色牛仔褲。
  - 1 無帽背心兵：背心＋綠襯衫＋卡其褲。
  - 2 鴨舌帽便衣：帽＋藍襯衫＋腿掛槍套，無背心。
  - 3 無帽便衣：深灰襯衫＋黑褲。
  - 舊的 Survivalist 目標可從 git 還原。注意：`MR2FLYBattlefieldSetup.BuildAppearances` 仍是舊 Survivalist 流程，重跑整個戰場建置會覆蓋回去。
- 貼圖（已完成）：使用者重新下載後取 BaseColor／Unity_Normal／MetallicSmoothness 共 41 張（不含牙齒、步槍）。
  - 原圖都是 4096（501MB），先在專案外用 Blender `resize.py` 縮到 2048，眼睛、睫毛、臂章縮到 1024，共 143MB，才放進 `NPC/Quantum/Textures`。
  - 金屬貼圖關閉 sRGB；手槍貼圖關鍵字改為 `Pistol_`。
  - 頭部貼圖有平頭短髮，無帽者不再像光頭。
  - 這套貼圖的長褲是米色（沒有藍色），目標 01 以換色做成深藍牛仔褲。換色時保留貼圖上方 28%（鞋子、皮帶、金屬扣），避免鞋子跟著變色。
- 滑鼠移入音效：改用 Freesound #677861 "UI Button Click"（el_boss，CC0）。
  - 原始 WAV 需要登入，因此取公開的 HQ 預覽 MP3，原檔保存在 `NPC/SourceAssets/UI~/`。
  - 用 Blender aud 解碼 `make_hover.py`：去掉 MP3 前置靜音、峰值調到 0.4，輸出 `Resources/MR2FLY/UI/Sounds/UIHover.wav`（27.8ms）。
  - 使用者確認只換目標卡片：新增 `Cue.CardHover`，`MR2FLYUIFeedback` 多一個移入音效欄位（`hoverCue`，有 Tooltip）。
  - 只有四張目標外貌卡片用新音效，其他 2 個按鈕維持原本合成的移入音（Play 實測：卡片 4、其他 2）。
- 按鈕音效：`ButtonPush.wav` 原長 0.6 秒，按下聲在 0.24 秒、放開聲在 0.35 秒，所以按「開始」後才聽到、而且延續到動畫中。已裁成 0.236–0.300 秒（只留按下聲，含淡入淡出）。原檔備份在 `NPC/SourceAssets/UI~/ButtonPush_Original.wav`。

## 最新完成｜2026-11-10 士兵持槍動作：Humanoid 走路／蹲下、瞄準抬頭、槍口曳光（未 commit）

- 使用者回饋：士兵動作僵硬、射擊天上無人機不抬頭、子彈不是從槍口射出。
- 現況：持槍哨兵（LowPolySoldiers_demo，Bip001 骨架）本來就是有效 Humanoid，但只有 3 個戰鬥動畫，走路是放慢的跑步、瞄準與蹲下都是待機。UAL 沒有步槍動畫（只有手槍）。
- 決策：走路與蹲下改用 UAL 的 Humanoid 全身動畫；新增「RifleUpper」上半身圖層（只含雙臂與手指，遮罩 `RifleUpperMask.mask`）播放持槍待機，讓腿部走路、雙手仍持槍。選單 `MR2FLY/NPC/Upgrade Armed Soldier Animation (Humanoid Layers)` 只改控制器、不動場景；`BuildVisual` 也改用同一套設定。
- 新元件 `MR2FLYNpcRifleAim`（DutyAgent 啟動時掛到人形 Animator，瞭望員除外）：
  - 開火或支援時看得到無人機：Humanoid 注視 IK，脊椎 0.8、頭 1，上半身連槍一起仰起瞄向無人機。
  - 警戒時：只轉頭盯著無人機看到或聽到的位置。
  - 依當下動作切換上半身圖層權重：持槍動作、倒地、閃避、起身時關閉。
  - 參數都有中文 Tooltip。
- 槍口：原本固定在「身體前方 0.4m、高 1.3m」。改為：
  - 模型內建步槍：啟動時找完全蒙皮在右手、離手最遠的頂點當槍口。
  - 手持步槍道具：取道具最前端。
  - 實戰開火與靶場練習的曳光都從槍口沿槍管射出。坦克機槍未改。
- 驗證（Play，側面攝影機輸出 `.scratch/npc-utility-ai/aimcam_*.png`、`walk_*.png`）：
  - 無人機在 19–25m、高 12m 時，士兵上半身與槍口明顯仰向天空，紅色標記正好在槍管前端（距右手 0.73m）。
  - 巡邏士兵走路時腿部正常邁步、雙手持槍，上半身圖層權重 1。
  - Console 無本次相關例外。`RuntimeActionBindings.json already exists` 是既有的輸入綁定檔問題，與本次無關。
- 任務目標換 Quantum 模型：Fab 下載的 FBX 格式只有 `sm_rifle.fbx`（步槍）與貼圖，沒有角色模型。待使用者改下載 Unreal Engine 格式，再由我用已安裝的 UE 5.8 匯出 FBX。

## 最新完成｜2026-11-08（續二）無人機逼近恐懼：拉開距離、依無人機位置躲藏、士兵掩護下反擊（未 commit）

- 使用者回饋：無人機飛到臉上 NPC 也不怕，持槍者照樣站著射擊。
- `MR2FLYNpcAwareness` 新增 `Proximity`（0～1）：看得到或聽得到無人機時，依距離在 `dangerDistance` 18m 到 `panicDistance` 7m 間計算；正朝自己俯衝時視為更近，膽小者危險距離更大。
- 決策：逼近時回去工作、查看、取槍、停下講無線電的分數都降低；非武裝者「就近躲到看不到的地方」分數 ×(1+1.2×逼近)，躲不住才撤離。士兵開火分數 ×(1−0.8×逼近)，掩護分數隨逼近升高，無人機近身時先脫離找掩護。
- 執行：已警戒的人躲起來後靠螺旋槳聲持續更新無人機大概位置（越近越準），躲藏點每 0.6 秒依無人機目前位置重新確認，被看到就換。士兵開火前若無人機逼近或站在空曠處，先跑到「遠離無人機 4–14m、看得到它、旁邊有掩體」的射擊位置（`TryFindFiringPosition`／`NearCover`）。前往支援時，在無人機 40m 內不再往它底下跑，改找保持距離的射擊位置。標籤新增「拉開距離」「轉移射擊位置」。
- 驗證（Play）：無人機停在一名士兵前方約 5m、高度 3.5m 共 14 秒。附近 5 名士兵在 10–12m 時轉為掩護，退到約 20–23m 後才開火；非武裝者躲到看不到的位置。Console 無例外。

## 最新完成｜2026-11-08（續）物理布偶、俯衝打擊第三人稱回放（未 commit）

- 布偶：新元件 `MR2FLYNpcRagdoll`（首次需要時才建 11 個剛體＋CharacterJoint，骨盆取 Spine.parent）。`MR2FLYNpcDutyAgent.Kill(blast, power, radius)` 被炸死改用布偶；爆炸外圈 `KnockDown` 震倒後依面朝上方向播 `GetUp` 爬起（由倒地姿勢混合）。布偶期間 DutyAgent／Awareness 暫停（`Suspended`）。任務參數：`blastPower` 8、`knockdownRange` 1.8。
- 回放：新元件 `MR2FLYStrikeReplay`（任務自動掛上）。飛行時以 30Hz 記錄最近 8 秒的無人機、所有人員（位置、動畫狀態、手持步槍／箱子）與坦克。撞擊後先凍結全場、用簡報攝影機回放：追尾鏡頭（避開遮擋物）→ 落地前 1.4 秒 0.3 倍慢動作現場鏡頭 → 爆炸實際發生（布偶／震倒為即時物理）→ 繞爆點 5 秒餘波 → 顯示結算。空白鍵／Esc 跳過。
- 依使用者回饋：現場慢動作鏡頭改為在撞擊點周圍 24 方位×3 距離×3 高度挑選「看得到撞擊點與最後一段俯衝路徑」且接近側面的位置（`ChooseSceneCam`／`ClearSight`），不再被帳篷擋住；左上角標籤改為「● REPLAY」。
- 依使用者回饋：NPC 死亡時移除頭上警示字（`MR2FLYNpcAwareness.HideAlert`，由 `Kill` 呼叫）；回放期間由回放攝影機掛 AudioListener（無人機關閉後原本沒有聽者，爆炸無聲）。
- 依使用者回饋「回放看不到飛撲／滑鏟」：原本無人機要貼身 3m 才觸發閃避，俯衝速度下只剩 0.1–0.2 秒就被爆炸打斷。新增 `dodgeWarningSeconds`（預設 0.8 秒）以無人機速度預判是否會衝到身邊而提前閃避。實測 2 人閃避、記錄中閃避動作從撞擊前 1.38 秒開始，落在慢動作段內。
- 修正：簡報攝影機元件原本關閉導致畫面停格；回放凍結後 `ContinuePatrol` 空參考；擷取卡頓使回放提早結束（每幀時鐘上限 1/20 秒）。
- 驗證（Play）：對南營最密集處俯衝，回放完整播放後顯示結算（誤傷 6 人），Console 無例外；截圖 `.scratch/npc-utility-ai/rq_*.png`。下一步：分級驚嚇反應、起停步／轉身過渡動畫。

## 最新完成｜2026-11-08 NPC 個性權重：指定目標設為膽小（未 commit）

- 使用者確認依建議順序強化 NPC（物理布偶反應 → 分級驚嚇 → 起停步過渡），本輪先做「個性權重」並只套在任務目標上。
- 新元件 `MR2FLYNpcPersonality`（`NpcPersonalityTraits`：膽量、警覺、驚嚇記憶、逃跑距離）；中性值與沒有元件時行為完全相同，其他 NPC 不受影響。`MR2FLYNpcAwareness` 依個性調整：躲藏 ×(1+0.8恐懼)、逃跑 ×(1+0.6恐懼)、查看／取槍隨膽量降低、回到作息的意願降低；聽覺距離與目擊確認速度 ×警覺；記憶時間 ×驚嚇記憶；安全距離 ×逃跑距離；逃跑速度略快。膽小者只聽到聲音也直接當成危險（不會靠近查看）。
- 任務目標：`MR2FLYBattlefieldMission.targetPersonality`（預設 `Timid`：膽量 0.1、警覺 1.4、驚嚇記憶 2、逃跑距離 1.6），生成時加到目標身上，Inspector 可調。
- 驗證（Play）：無人機只在目標背後（聽覺範圍、看不到）時，目標直接以 5.4m/s 逃離到 84m 外；一般工人同類刺激則躲避後去取槍應戰。Console 無錯誤。
- 本次 Unity Editor 原本未開啟，已以 6000.0.60f1 開啟專案。

## 最新完成｜2026-11-06（五）河流寫實化、營房重建無縫（未 commit）

- **河水**：重寫 `MR2FLY_RiverWater.shader`（名稱不變，材質沿用）：兩層程序法線沿河道 UV（換算公尺：橫 17m、縱 63m）順流捲動；Opaque 貼圖折射＋Beer–Lambert 吸收（淺處見底、深處綠褐）；天空／反射探針反射＋Schlick Fresnel（場景無反射探針時以 SH 天空色補，避免發黑）；GGX 太陽高光與主光陰影；岸邊與石頭周圍雜訊泡沫；岸緣依水深淡出。舊版正弦條紋已移除。
- **兩岸濕泥帶**：`MR2FLY_WetBank.shader`＋由河面邊緣產生的貼地帶狀網格（水下 1.5m 到岸上 1.8m，只畫水位上 0.8m 內），不修改地形資料。工具 `MR2FLY > Environment > Apply Realistic River`（`MR2FLYRiverRealismSetup`），貼圖與網格在 `Environment/NaturalBattlefield/Water/`。
- 限制：河道本身是地形挖出的平滑陡壁渠道，看起來仍像人工水道；地形受保護規則，本輪未改地形。
- **營房重建**（使用者指出仍有縫）：山牆改為與屋頂下緣完全一致的五邊形牆芯、兩片屋頂板精準貼齊牆頂與山牆斜邊並出挑、屋脊蓋板封接縫、山牆封簷板；外觀加水平搭接板、山牆直板壓條、轉角板、木樁地板、有框窗與窗台、門框與台階、穿屋頂煙囪。三棟場景碰撞已更新。

## 最新完成｜2026-11-06（四）NPC 與場景實體交互、關閉動態草（未 commit）

- **槍架實體步槍**：`WeaponRackFrame.fbx`（槍架框＋10 個 `RackSlot_i` 空物件）每槍位放一把 `Rifle`；`MR2FLYWeaponRack` 取槍時那一把從架上消失、歸還時放回最近空位；架上沒槍時不能取（訓練改空手、遇襲跑到架前發現沒槍改躲避）。
- **實體木箱堆**：Blender 新模型 `SupplyCrate`（木板、角條、金屬護角、繩把手），取貨／卸貨點各一堆（金字塔 6 格，`MR2FLYSupplyStack`）。取貨動作結束時堆上少一箱、手上出現同款木箱；卸貨動作結束時手上的箱子移到卸貨堆。取貨堆每 45 秒補一箱（物資車），卸貨堆每 60 秒消耗一箱；堆空或卸貨堆滿時不會派人搬。搬運中受驚或倒下，箱子掉在腳邊留在地上。木箱堆擺放會避開柱子、帳篷（碰撞＋網格外框檢查，14 堆 0 重疊）。
- 原本搬運用的方塊改為同款木箱模型（48 人）。
- 驗證（Play 2 分鐘）：取貨 19 箱、卸貨 17 箱，各堆數量隨之變化；四座槍架被取走 2~4 把後歸還；搬運者手上木箱與缺槍槍架截圖；Console 無錯誤。
- **效能**：依使用者要求關閉 `Dynamic Grass [GPU Procedural + Wind + Interaction]`（GameObject 停用、未刪除）；地形本身 2 種 detail 仍開啟。

## 最新完成｜2026-11-06（三）模型精緻化、貼合 Survivalist、增員與哨塔瞭望員（未 commit）

- 使用者回饋：鋼盔／帽子尺寸不符頭部、有縫隙與少見設計、綠色反光太重、材質要貼合 Survivalist、南入口不擺營房、擺件不可在路中間；之後要求各營增員並在哨塔放拿望遠鏡的瞭望員。
- **Blender MCP 已接上**（啟動 `D:\blender.exe` 後連線；外掛版本過舊，`look` 等功能可用，更新指令 `uvx mcp-for-blender install-addon` 未執行）。
- **貼合建模**：從 Unity 烘焙 Survivalist 頭／軀幹網格匯出 OBJ 當參考（`.scratch/npc-props-ref/`）。頭部實測寬 0.18、深 0.225、頭頂 1.767m；M1 鋼盔以頭部網格推離 ≥10mm 建殼（舊版帽緣比頭寬 4cm 以上）；毛帽貼頭 ≥4mm 含反摺；眼鏡依眼睛／耳朵位置；圍巾雙圈纏頸＋結＋垂尾；無線電背包肩帶跨肩到胸前；腰帶水壺貼褲頭。長彈袋背心不配腰帶、無背心時背負物內移 3.3cm。原始檔 `MR2FLYProps~/mr2fly_props_v2.blend`（見 README 第二版）。
- **手持道具與擺件重做**：側面輪廓步槍／斧頭／工兵鏟／扳手／話筒、X 壓筋油桶、M1932 餐盒、M3 望遠鏡、A 字槍架（取代有屋頂的舊槍架）、物資推車；長桌、發電機、油桶、天線台（拉線連續）、公告欄、曬衣繩、野戰爐皆各部件相接。面數：頭飾約 3.9k、其餘多在 2k 內。
- **材質**：顏色取自 Survivalist 布料貼圖平均色，粗糙度對齊其 0.93~1.0；低光滑材質關閉高光與環境反射；程序產生可平鋪布紋／漆面細紋法線貼圖。
- **擺放**：避開地形繪製道路與坦克調度路線（折線＋路寬），第一輪再避開泥土／泥濘地表；31 件擺件、槍架、訓練場皆不在路上。南入口不放營房（使用者決定）。
- **人口**：每營 +3（補給、後勤、巡邏）共 60 人；哨塔瞭望員 6 名（兩座觀測塔各 2、兩座門樓各 1），`MR2FLYTowerLookout`：望遠鏡掛頭骨、雙手 IK 扶持（依人形 T 姿勢手部座標算旋轉：掌心朝內貼鏡筒、手指由上包覆、IK 目標為手腕、手肘提示向下外；修正第一版手腕扭轉穿模）。瞭望員有作息（使用者要求不要一直舉著望遠鏡）：掃視 10~20 秒（舉鏡、150m）→ 休息 6~14 秒（望遠鏡以背帶垂掛胸前、倚欄杆或肉眼張望，肉眼 60m）→ 約三成機率改為無線電定時回報（話筒貼耳）。發現無人機：先喊叫示警附近人員，放下望遠鏡用無線電通報 300m 內持槍人員，再舉鏡追蹤；被爆炸波及計入誤殺。一鍵重建：`MR2FLY > NPC > Rebuild Camp Population (Extras, Outfits, Points, Lookouts)`。
- 驗證（Play）：近照確認鋼盔／毛帽／眼鏡／圍巾貼合不穿模、材質霧面；瞭望員持望遠鏡照片；北哨站瞭望員 70m 發現無人機示警 4 次、營地 15 人進入警戒、11 名持槍者應戰；Console 無錯誤。未建置 Windows、未測 Quest、未 commit。

## 最新完成｜2026-11-06（續）人物多樣性、手持道具、武器架取槍、軍營擺件（未 commit）

- **Blender 自製模型**（原始檔 `NPC/SourceAssets/MR2FLYProps~/`，Blender 5.2 無頭模式執行 Python 重建，見 README）：手持道具 9 種＋物資推車、武器架；服裝配件 8 種（橄欖／沙色鋼盔、毛帽、眼鏡、圍巾、睡袋卷、無線電背包、水壺組）；軍營擺件 8 種（長桌長凳、野戰爐、發電機、油桶堆、無線電天線台、公告欄、曬衣繩、木造營房）。輸出在 `Generated/Props/{Models,Camp}`，材質插槽以同名 URP 材質重新對應。Blender MCP 外掛未連線，改用 `D:\blender.exe -b`。
- **服裝多樣性**（`MR2FLY > NPC > Apply Outfit Variety and Props`，`MR2FLYNpcVarietySetup`）：36 名非守衛換上頭飾／背負物／背心／衣褲靴／手套／3 種膚色組合。決策：一般人不戴野戰帽、沒戴帽者不背大背包（四個指定目標的辨識特徵）；藍色牛仔褲 Skin1 不用。
- **手持道具**：`MR2FLYNpcPropSet`（共用對照表）＋`MR2FLYNpcHandProps`（以手指骨推算握把座標；步槍每幀由右手指向左手）。吃東西＝飯盒＋湯匙、劈柴＝斧頭、挖＝工兵鏟、倒油＝油桶、修理＝扳手、操作／整理＝文件夾、無線電＝話筒、推＝物資推車。
- **武器架**（每營 1 座，新活動 `NpcActivity.Armory`）：巡邏員與一半補給兵做射擊訓練前先去拿槍、練完歸還；威脅時新反應 `NpcReaction.ArmUp`（巡邏員最積極、後勤休息人員不拿），拿槍後以士兵身分偵查／開火，威脅解除後歸還。持槍動作用 RifleIdle/Run/Aim/Shoot（取自持槍士兵動畫）。
- **坐下**：長桌座位（`MR2FLYActivitySpot.SetSeats`），走到凳旁滑入坐下（導航代理留在凳旁），Sit／SitTalk 動作；離開或遇襲時站起。
- 修正：躲 4 秒仍暴露（無人機低空在頭頂）視為掩蔽無效，改撤離或取槍。
- 驗證（Play）：服裝與道具接觸表、長桌 6~9 人坐著用餐聊天、射擊訓練持槍、遇襲 6 人取槍＋3 守衛共 9 人開火、無人機離開後全部歸還步槍；Console 無錯誤。未建置 Windows、未測 Quest、未 commit。

## 最新完成｜2026-11-06 NPC 活動點＋Utility AI、浮空修正、受擊回饋（未 commit）

- **活動點取代職務點**：新元件 `MR2FLYActivitySpot`（站哨／巡邏／搬運／工作／訓練／聊天／休息，含容量、預約、可用動作）。工具 `MR2FLY > NPC > Apply Activity Points (Utility AI)`（`MR2FLYActivityPointSetup`）清除 381 個舊「xxx Duty N」點（只有 Military Logistics 的 169 個仍被引用，其餘是孤兒），在真實道具旁建立 82 個點，集中於 `MR2FLY Activity Points/Camp N/<活動>`。加人不用加點。原場景備份 `.scratch/npc-utility-ai/BattlefieldMission_pre_apply.unity`。
- **平時 Utility AI**（`MR2FLYNpcDutyAgent`）：職業×活動偏好×體力／社交需求×距離×空位評分；搬運＝取貨→搬箱→卸貨；聊天點多人自然湊對（Talk／Listen／點頭／搖頭）；每 150 秒有 50 秒營地操練（持槍＝射擊線＋靶，其他＝跑圈／蹲起）。站著的人避讓優先 5 且關閉自身避讓，走動者繞過，實測工作中位移 0.00m。新增 12 種 CC0 UAL 動作（修理、操作、推、開箱、整理、挖、倒油、劈柴、吃、倚靠、點頭、搖頭），依道具名指派。
- **威脅 Utility AI**（`MR2FLYNpcAwareness`）：消息來源可信度（目視＞無線電＞喊叫＞槍聲＞聽覺）隨時間衰減；暴露判斷；非戰鬥人員躲避視線／撤離→安全後無線電（每事件最多 2 次，已有士兵處理則不呼叫）；目擊者喊同伴（避免連鎖已修）；士兵偵查／開火；交戰 10 秒未擊落請求坦克。坦克 `BeginIntercept` 投影地面找 30m 待命點並以機槍射擊。
- **無人機可被擊落**：耐久 100、每發 10~18、距離與速度降低命中；歸零＝任務失敗「無人機遭敵方火力擊落」。`MR2FLYDroneDamageFeedback`：邊緣紅閃、來源方向箭頭、鏡頭震動、程序生成撞擊聲；<35% 紅色脈動＋「機體嚴重受損」＋警報嗶聲。
- **浮空根因與修正**：(1) 動畫根 Y 未烘焙（跪姿懸空約 0.5m）→ 18 段 Bake Into Pose；(2) 導航網格與地形高度差（坡上浮 0.4~0.6m）→ `MR2FLYNpcGrounding` 逐幀射線貼地＋45m 內腳部 IK（控制器開 IK Pass），baseOffset 改 0。
- 驗證：編譯 0 錯誤；Play 實測活動分布、新姿勢近照貼地、喊叫／無線電／士兵開火／擊落結算、坦克攔截、受擊 HUD 截圖。舊驗證選單（CampExpansion／Battlefield Validation）未重跑，部分檢查依賴舊固定路點與雙人聊天搭檔，可能需更新。未建置 Windows、未測 Quest、未 commit。
- 素材評估：使用者提供的 Low Poly War Starter Pack（tt-3D，免費，606KB）標示 URP 不相容、低多邊形、可能 AI 生成，與本專案 URP＋寫實方向不合，未下載。

## 最新完成｜2026-11-05 無人機模型替換為 RECON、移除紅藍燈、新飛行聲、移除舊 DronePack

- 使用者要求以 Blender 製作的 RECON 偵察無人機替換現有無人機並沿用全部功能。直接改 `_Drone [Quad].prefab`（四場景共用、場景未覆寫網格／碰撞／rotors），新模型 `UsedAssets/ReconDrone/Models/ReconDrone.fbx`（Prefab 已移至 `UsedAssets/ReconDrone/Prefabs/`，GUID 不變） 以巢狀方式掛在視覺 `Root` 下、縮放1.75對齊舊機尺寸與接地高度；Rigidbody、Controller、音源、FPSView／OVRCameraRig、Tilt、Layer6 DroneBody 全保留。
- `rotors` 改指向 `Propeller_1_FL/2_FR/3_RR/4_RL` 骨頭（需在 Root 骨頭下才是 Y 朝上）；碰撞器改為新凸包 `ReconDrone_Collider`（0.61×0.30×0.54m，排除天線）；FPSView 移到機鼻相機(0,0.010,0.282)。舊 Quad 可見網格與 `Light (blue-red)`／`Light (red-blue)` 紅藍燈依使用者要求刪除。
- 爆炸音量曾調為0.35，使用者試玩後聽不到，已完全恢復原值（C# 1、四場景 1／CesiumPreview 0.7，Git 內容與開工前相同）。DroneController 飛行聲最大音量 0.7→0.5（C# 初始值同步），並新增 `minFlightPitch` 0.85／`maxFlightPitch` 1.3（中文Tooltip），飛行聲音高隨槳葉轉速，懸停約1.0。
- 驗證：編譯無錯；BattlefieldMission 真實按鍵 Play 探針29項PASS（起降、移動傾斜、四槳轉軸、新飛行聲與音量0.18／音高、接地鎖定、俯衝撞地結算、爆炸恢復1.0）。報告 `Logs/ReconDroneSwap-2026-11-05.txt`；Result場景、Packages、他人未提交的 BattlefieldUI／DroneOptics SHA未變。收尾 Edit Mode、dirty=false。
- 飛行聲依使用者選擇換成 LudwigMueller 錄音室近錄四軸（Freesound CC0，公開HQ預覽）：取30–52秒做21.0秒無縫循環 `UsedAssets/ReconDrone/Audio/Quadcopter_StudioClose_Loop.wav`（RMS -17 dBFS），Prefab 與 DroneSimulatorSceneSetup 路徑同步。
- 依使用者要求移除舊無人機素材：仍在使用的 Prefab、`PhysicalMaterial [Drone]`、`Drone [impact].mp3` 以 AssetDatabase.MoveAsset 移入 `UsedAssets/ReconDrone/`（GUID 不變，兩支 Editor 工具路徑同步），其餘19個無外部引用的檔案連同 `UsedAssets/DronePack`（約432MB）以 AssetDatabase 刪除；Git 歷史仍保有原檔。
- 詳細決策與來源：`Docs/Deliveries/2026-11-05/無人機模型替換.md`；模型重建腳本 `UsedAssets/ReconDrone/Source~/`。未建置Windows、未驗Quest效能（新模型約5萬頂點蒙皮）、未commit。沒有新增已確認的下一步。

## 最新完成｜2026-11-04 南營繼續完成（第二輪）

- 新增草地踩踏小徑功能：`MR2FLYDynamicGrassRenderer.footTrails`（最多24段，中文Tooltip）及compute `_Trails`，只讓草變稀疏，不改地形或貼圖。南營用21段（14段小徑＋7個工作區踏平帶）。
- 東半部加倉儲大帳、卡車旁裝卸堆；補1頂小帳、東側2段木牆、東北沙包陣地。第二輪27件、拒9件，樣板總計105件／約6.3萬三角形。
- 導航841 PASS；Play 30秒5張實景，8車位移17.93–181.16m。只有Scene與兩支草地檔變更，其餘保護雜湊相同；Edit Mode、dirty=false。
- 紀錄：Docs/Environment_Audit/2026-11-04/南營加密樣板.md 第二輪段落；證據在Logs/SouthCampTemplate-2026-11-04/round2/。未建置、未驗Quest、未commit。下一步（三營套用；小徑上限需視情況再提高）待確認。
## 最新完成｜2026-11-04 南營加密樣板

- 同日驗收整體約61／100、軍營最弱；使用者選先做南營樣板。只用既有Prefab，無新外部素材。
- 新群組 South Camp Densification Template 共78件：補5頂帳、指揮所、彈藥堆、油料點、維修區與殘車、炊事、朝北沙包機槍陣地／斷續圍界／路障、射界樹樁與打散沙包。2件衝突略過；7件從原土路移到草地。
- 導航841路段PASS；Play 30秒實景4張，8車位移7.45–165.90m。只有Scene變更，Terrain／HUD／草地／Packages雜湊相同；Edit Mode、dirty=false。新導航存在WarLayout/SouthCampTemplateNavigation。
- 限制：草地清除上限16已用滿，踩踏小徑未做；高草會遮住小件；沒有偽裝網素材。未建置Windows、未驗證Quest、未commit。
- 詳細紀錄：Docs/Environment_Audit/2026-11-04/南營加密樣板.md；證據在Logs/SouthCampTemplate-2026-11-04/。下一步（套用其他三營、放寬草地上限）等使用者看過樣板後確認。
## 最新修正｜2026-11-04 營內物資重排（取代四處外圍陳列）

- 使用者否決過度整齊、泥土圓盤、營外物資，授權重排。四處外圍新增群組與地面貼片已撤除；32件物資改依營內帳棚／掩體／停車位／門哨分組。中央及北側廢墟保留。
- 新增地面底片0；原草土地表保留，腳下小範圍草地排除。3處疊箱依真實支撐面，間隙約4mm。
- 48人／8車841路段通過；30.019秒四營實景，8車XZ位移9.81–169.92m。Scene已保存、Edit Mode、dirty=false、臨時相機清除。
- 詳細決策、工具、座標與限制：Docs/Environment_Audit/2026-11-04/營內物資重排.md；證據Logs/CampRelayout-2026-11-04/。
- 無新外部素材／Runtime腳本；未建置Windows或驗證Quest。沒有新增已確認的下一步。
## 最新完成｜2026-11-04 六區環境布局

- 使用者授權擴充其他區域、善用已知素材；新增外部素材須先預覽審核。本輪無新增外部素材。
- 四營地增加補給／防禦／維修／轉運工作區，中央與北側接近路線增加廢墟。6區、380個Renderer、41,376三角形；使用已修正透明混合的地面材質。
- 北橋近岸選點經目視修正，最終改置北側接近路線陸地(94.38,222.66)，距北橋約172m；沙包調為0.95m高，箱體貼地。
- 48人／8車841路段通過；30秒逐幀6張實景，8車實際XZ位移15.78–179.02m。地形／HUD／套件保護雜湊全同。
- Scene已保存、Edit Mode、dirty=false；新導航獨立WarLayout/Navigation。未建置Windows、Quest硬體驗證、commit或push。
- 完整工具、決策、限制與座標：Docs/Environment_Audit/2026-11-04/六區環境布局交付.md；證據Logs/EnvironmentLayout-2026-11-04/。
- 已完成本輪六區補強；不宣稱整張地圖皆為最終美術。尚無新外部素材或新增具體區域的確認。
## 最新修正｜2026-11-04 瓦礫矩形亮框

- 使用者指出背景色差；已於使用者Scene鏡位重現，確認為透明材質保留高光造成。兩份地面材質關閉高光／環境反射並重設Alpha混合，同鏡位亮框消失。
- 詳細工具、決策與前後圖：Docs/Environment_Audit/2026-11-03/地面透明色差修正.md。未改地形／幾何；沒有新增已確認計畫。

## 最新狀態｜2026-11-04 南橋重戰損樣板已保存

- 已按使用者確認採自製碎裂幾何＋三組Poly Haven CC0材質。146物件、5252三角形；3處局部草地排除附中文Tooltip。
- 841導航路段通過；8車實際位移通過；Terrain/HUD/套件設定保護雜湊一致。Scene已保存、Edit Mode、dirty=false。
- 詳細決策、工具、限制、圖片與下一步：Docs/Environment_Audit/2026-11-03/南橋戰損交付.md。
- 局部樣板完成，不等於全地圖寫實化；未做Quest/Windows建置與完整往返回歸。使用者尚未確認新擴張計畫。

# MR2FLY 結構化專案狀態

## 最新方向｜2026-11-03 更寫實、粗獷、重戰損素材

- 使用者要求比Kenney更真實、粗獷、戰損更重；Kenney不再作本次升級主材。保留先預覽再使用條件。
- 第二輪候選：Free poly的Scan Pile Of Rubble（平台頁Free／CC0、700,050面／8K，需降面與LOD）；Poly Haven的Rubble、Rebar Reinforced Concrete、Rusty Metal04（官方CC0，三者是材質不是完整場景模型）。用途與來源見 `Docs/Environment_Audit/2026-11-03/免費素材候選.md` 第二輪段落。
- 建議軍事設施旁局部瓦礫／破混凝土，外圍延續土、斷木與金屬戰損；需融合既有美術，避免直接拼貼寫實掃描物。尚未下載／匯入或修改場景，等使用者看過確認採用組合。

## 最新決策｜2026-11-03 環境完善與素材先看後用

- 使用者同意沿戰爭環境驗收提案完善，要求免費開放素材先預覽再使用。目前等待素材選擇，尚未套用環境。
- 核對現有SourceAssets：Kenney Survival2.0／Car3.1／Nature2.1皆附CC0授權；推薦挑箱桶、睡袋、工具、斷木及debris部件，沿用既有軍事主體。作者官方預覽與用途見 `Docs/Environment_Audit/2026-11-03/免費素材候選.md`。
- Quaternius包頁與現行授權標示不同，未核對下載包版本前不列首選。工具為web.run及PowerShell／rg；未新增素材、未改場景或腳本。

## 最新驗收｜2026-11-03 戰爭環境視覺審視

- 使用者要求檢視地圖、評估戰爭相似度並提出還原思路；本輪只驗收與提案。主場景BattlefieldMission，主觀加權視覺可信度 **55／100（約五至六成）**；非照片相似度、歷史精度、功能或效能通過率。
- 實際讀取場景與既有實景；補拍本輪Play Mode五視角（總覽、中央戰區、補給營、東營、河岸）並逐張檢視。主要不足：戰損節點孤立、營地使用痕跡弱、大片地表重複、材質／煙霧銜接不足。保留既有五路、草地、山勢、短橋、坦克尺寸與HUD的既有決策。
- 取景器在.scratch、run_script記憶體執行，只建立並移除臨時相機。部署階段Camera.main=null，臨時同步取景未完整呈現玩家鏡頭GPU細草，**不以此扣草量分數或宣稱草已移除**；另參照11/03 HUD與10/29完成版圖片。沒有完成飛行／戰鬥驗證、未聆聽音效。
- 工具：PowerShell／rg／git／SHA256、view_image、官方unity-cli beta.13、computer-use／sky實際視窗、eval／run_script／editor_stop。初期Pipeline未連線，正常Play domain reload後自行恢復；未升級CLI／Pipeline或改套件。六保護檔前後SHA全同；收尾BattlefieldMission、Edit Mode、dirty=false、無臨時相機。
- 詳細評分、工具與決策紀錄：`Docs/Environment_Audit/2026-11-03/戰爭環境驗收.md`。新圖片`Logs/WarEnvironmentAudit-2026-11-03/`，保護證據`Logs/WarEnvironmentAudit-2026-11-03-protected-{before,after}.json`。
- **已確認範圍已完成；下一步未確認。** 建議先做既有橋頭80～120m局部樣板，串起受損掩體／焦痕碎片／殘骸／後方補給，再決定擴至營地使用痕跡與煙霧材質整合。這是提案，未執行場景添加、資產購買、AI修改、Windows重建、Quest驗收、commit或push。

## 最新調整｜2026-11-03 準星放大、透明羅盤與邊緣模糊

- 依追加要求：準星1.4倍；羅盤移除灰底，Y461→490上移29參考像素。方位及原瞄準位移維持。
- 俯衝加速時以實際速度控制周邊輕微放射模糊，中心與HUD保持清楚，放開Shift淡出、結算關閉。新增Resources中的PeripheralSpeedBlur Shader，URP opaque texture僅於效果啟用時要求，停止後恢復原攝影機設定；Android／XR沿用舒適限制不啟用新模糊。未改Packages／渲染資產或保存攝影機設定。
- 新增2項Tooltip欄位，UI共6項中文Tooltip；第一輪發現UIShader缺MainTex已修正。最終30項真正輸入／逐幀檢查PASS，修正後Console新增錯誤0，普通／俯衝實際PNG已目視。5個場景／核心保護檔SHA全同，Editor回Edit Mode、dirty=false。
- 證據 `Logs/HUD-Revision2-2026-11-03.txt`、`HUD-Revision2-Normal-2026-11-03.png`／Strike，副本與探針 `.scratch/hud-compass/2026-11-03/revision-2/`；完整中文紀錄在 `Docs/UI_Design/2026-11-03/HUD羅盤與俯衝準星.md`。Windows exe仍未重建，未commit或push；本輪追加要求完成，無其他已確認新增計畫。

## 最新完成｜2026-11-03 HUD 羅盤與俯衝準星

- 依本輪附圖標註完成：飛行畫面上方加入方向刻度羅盤，讀取實際飛行攝影機水平朝向；N/E/S/W 與斜向、5度刻度、黃色中心角度，359／0連續，垂直俯視保留最近方向。
- 中央準星改為白色中央點／菱形括號／左右刻度；真正俯衝時轉紅，隨 Rigidbody 真實速度收緊及加快外側短線，放開Shift平滑恢復。原 `aim*180` 操作位移保留；未改飛行、任務規則、鏡頭FOV或環境。
- 僅改 `MR2FLYBattlefieldUI.cs`、`MR2FLYTacticalGraphic.cs`，新增4項可調值都有中文Tooltip。CLI沿用beta.13；Unity編譯無錯，Editor以真正T／Shift輸入、持續遊戲幀完成22項PASS。Console error=0；普通／俯衝Game View PNG均已目視檢查。實測速度5.43→17.70m/s、收束.356→.624，只是功能取樣。
- 開工Scene已有未提交差異，已另存磁碟／記憶體副本；Scene、DroneController、Mission、manifest、packages-lock共5保護檔SHA全同。收尾BattlefieldMission、Edit Mode、dirty=false。原環境與場景變更完整保留。
- 紀錄 `Docs/UI_Design/2026-11-03/HUD羅盤與俯衝準星.md`；驗證 `Logs/HUD-Compass-2026-11-03.txt`，圖片 `HUD-Normal-2026-11-03.png`／`HUD-Strike-2026-11-03.png`；副本與探針 `.scratch/hud-compass/2026-11-03/`。
- **本輪未重建Windows exe**，現有 `Builds/MR2FLY/MR2FLY.exe` 為前次版本；未做Quest硬體驗收、commit或push。已完成本輪附圖要求，沒有新增未確認的後續功能計畫。

## 最新檢查點｜2026-10-29 Windows 建置、實跑與舊版本清理

- 使用者確認目前環境可接受，授權建置、移除先前版本備份／舊Build並推送GitHub；另明確選擇「只推完整Unity專案，Windows成品留本機」，並允許短暫顯示遊戲視窗驗證。沒有授權公開成品、建立Release或更改遠端可見性。
- 官方Unity CLI技能沿用固定beta.13，使用運行中的Editor原生`build`／`build_status`。`build_7d2fc5fe163f`結果Succeeded：StandaloneWindows64、Development＋DetailedBuildReport、34.523秒、1,321,708,025 bytes、0錯誤／4警告。輸出`Builds/MR2FLY/MR2FLY.exe`；須保留整個MR2FLY輸出資料夾。既有Editor建置選單只統一輸出路徑與報告名稱，沒有改Runtime、場景或遊戲規則。
- 最終可見視窗Player實跑PASS，測試後自行關閉：部署48固定NPC、任務49人、8車、兩短橋、目標活動／命中、誤殺計分及重新部署。部署／飛行／結算三張實際PNG均逐張目視通過。1920×1080、i5-12500H／RTX4060Laptop、30.008秒2670幀，平均88.97FPS、P95 11.13ms，實際車體最高22.004km/h。這是Editor與其他應用並行的靜態出生視角短測，不是完整車隊往返、戰鬥尖峰、正式Release效能或Quest硬體驗收。
- 首輪隱藏視窗雖功能PASS，三張PNG全黑，未計為視覺通過；取得使用者顯示授權後重跑才得到上述最終畫面證據。原始兩輪報告皆留在`.scratch/release/2026-10-29/`，沒有用第二輪覆蓋失敗證據。
- 4項建置警告為Player未配置Pipeline Runtime（開發工具不隨遊戲啟用）、保留Cesium點雲Shader的Vertex初始化、NMSCompute兩處有號／無號比較。保留既有未連接XR的日誌訊息，不為本次Windows交付改XR或套件。
- 清理已完成：3個舊成品`Builds/Windows`、`NPCBattlefield`、`UIBattlefield`，兩組scratch基線、`Logs/Backups`、`Assets/MR2FLY/Scenes/Backups`及明確的BattlefieldMission場景快照，共41個目標、1989檔、7,048,108,046 bytes（約7.05GB，非磁碟可用空間量測）。Assets備份先核對6個正式Scene／BuildProfile依賴為0，再經AssetDatabase刪除；其餘經PowerShell確認絕對範圍及無reparsepoint後使用LiteralPath刪除。
- **先前各段所述的舊Build與Scene備份路徑已依本次使用者要求刪除，不能再當作可用回復點。** 正式QuestDev／CesiumPreview／BattlefieldMission／NPCPrototype、來源素材、重建工具實際需要的Terrain輸入、文字紀錄與驗證報告、Git歷史及這次新成品均保留。
- 收尾Editor仍在BattlefieldMission、Edit Mode、dirty=false、compiling=false；58個保護檔在建置後核對全同。活動Scene SHA為`900DFCD84B99D21220E8CC1924607373995AA9012CFE8C9645179EAA629B50B0`，活動Terrain SHA為`0CE5DD6295940176B63C3494908D93A38B78DE2A5D9E0E1E496B6A3C4761267E`。原三項手動編輯保留；沒有新增Inspector欄位。
- GitHub已推送至原`https://github.com/shenshen-666/MR2FLY.git`的main；遊戲內容提交`a1a7e037be5f383f69d68c690e4c7a24829bb2e8`已經ls-remote核對與本機相同、ahead/behind=0/0。106個LFS素材約314MB完成；LFS物件／指標fsck均OK，待推範圍普通Git blob超100MiB為0，常見金鑰／JWT掃描未命中。Builds／Logs／Library／.scratch等沒有提交，未force push或更改遠端權限。完整紀錄見`Docs/Deliveries/2026-10-29/建置與發佈紀錄.md`；這份完成補記以後續純文件提交保存，最終tip與遠端再次核對。

```yaml
本輪授權: Windows建置、舊成品與版本備份清理、完整專案推送GitHub
目前場景: BattlefieldMission，已保存，Edit Mode
CLI固定版本: 1.0.0-beta.13
Windows成品: Builds/MR2FLY/MR2FLY.exe
成品類型: Windows x64 Development測試版
建置: Succeeded，0錯誤，4警告
可見Player驗證: PASS，三張實際畫面已檢視，測試程序已自行退出
舊成品與指定備份清理: 完成，約7.05GB
GitHub交付範圍: Unity專案來源，不含Build
遊戲內容提交: a1a7e037be5f383f69d68c690e4c7a24829bb2e8，已推送並核對遠端一致
下一步_已確認: 無新增功能計畫；本輪建置、清理、推送範圍已完成
```

## 最新完成｜2026-10-29 原路網、草地保留、中央戰損與坡面戰壕修正

- 目前完成場景為 `Assets/MR2FLY/Scenes/BattlefieldMission.unity`；本輪沒有重建QuestDev／CesiumPreview，也沒有改UI腳本、Resources、無人機、NPC行為或Quest設定。Unity CLI依使用者要求固定 **1.0.0-beta.13**，Editor／URP／Pipeline／套件不升級。
- 操作交接：UI聊天已明確釋放PID7192／port7800後才開始實作。先以SaveScene(saveAsCopy)保存當時記憶體；before_apply／before_resume副本SHA均為`C286509BB208332459AC9B5933A2EF94D2227DA913DF8FC5C4278376E96B7DE5`，與交接快照一致。原三項手動編輯已保存並最終精確核對：Supply Truck localY14.58、Supply Truck Wheels inactive、Stacked Small Crate localY118.475；不是本輪新增設計。
- 最新明確決策優先於早期方案：使用者要求保留草色地塊、移除場景plant_flatTall、換更有層次的中央戰火／硝煙；之後否決道路被混色壓低辨識度，並確認只恢復原主路／西包抄／東高地／渡口／河岸五線，不恢復後加粗車隊泥帶。另授權局部修不合理坡面戰壕與非戰爭尖突；這取代早期「高度完全不改」限制，但不准全圖抹平或填掉彈坑。
- 活動Terrain改為本輪獨立 `Environment/BattlefieldNaturalization/MilitaryLogistics_CorrectedTerrain.asset`，1400×1400m。原MilitaryTerrain、共享V2、完整保草版NaturalTerrain及前一局部戰損版皆保留；兩個導航Surface只烘焙到本輪Navigation資料夾。原48固定NPC、12持槍守衛、17功能車（8調度＋9停放）、四雙車隊、四對聊天及南北36×8.7m通行面不改。
- 診斷與修正：同一採樣口徑原路網1948個非水下中心，泥土權重不足.65的採樣1338→0，修正後最低約.769；活動坡面戰壕擺件103→0，停用保留、低地166件仍啟用。局部回填格點3105（最大2.1m）及尖突平滑71格（限幅.6m）；實際資產讀回4198401格中3215格高度差>.001m、最大2.099m。兩種格點數門檻不同，不混稱。8個彈坑及1.45倍半徑保護圈逐點高度差 **0**，河道／橋頭與整體山勢保護。
- 草地與布景：原草層貼圖／顏色保留；868944個原草權重≥20%的像素中，776021個六層完全相同（89.31%），其餘集中於確認的原道路、中央荒涼過渡與坡面修復。原6000棵Terrain樹逐筆完全一致，追加1200棵；林下360、河岸144、路肩180、四營地周邊48物件。指定`KenneyNature_plant_flatTall`場景170實例已移除、來源Prefab保留。
- 中央戰損：12處燃燒／悶燒、12主次煙柱＋3低處漂煙、24火粒子系統（12組2×2火焰動畫）、52焦黑實體碎片與3台靜態燒毀車體；原17功能車不減少。舊BattlefieldVFX的Smoke／Fire及另一Battlefield Damage Expansion的24個無碰撞煙火根停用保留，Dust與其他布景不刪。河水沿用原動態Shader，只調本輪獨立材質色彩／泡沫反差與流速。
- 新煙霧取自MirzaBeig/GPU-Fog-Particles，固定提交`324e6ce9444b997293644d3b049f891365999743`，Unlicense；僅引入URP Shader與授權。3處冗餘深度紋理uniform移除後編譯及實際使用無錯誤；沒有外部執行腳本／Packages／ProjectSettings匯入。火焰沿用既有WarFX Natural／Natural Broad及動畫，植被沿用現有Innerverse／Kenney，原素材不改。煙霧是粒子近似體積，不是真流體或AI遮蔽／傷害功能。
- 最終回歸：48人／8車841路段PathComplete；8車完整往返、兩橋各2車完整跨越且單車預約，逐幀實際最高22.01538km/h，扣除正常35度坡面位移後額外高度差最大.015m。停讓PASS（擋車3秒位移.290m、移開5秒恢復22.080m）；雙人交談12項PASS（互相指定、距離／面向、Talk／Listen與骨架、恢復職務、冷卻重聊、威脅／死亡中斷）。
- 真實動態與畫面：最終探針幀19125→19200，同一46顆煙粒子最大位移7.768m、可見火焰循環時間變化、GPU草緩衝區有效。首個探針選到視野外PauseAndCatchup火點而失敗，原報告保留；改面向被測火點及循環時間判斷後PASS，沒改特效迎合驗證。另修本輪scratch驗證器退出Play後才重載Scene的時機；未改Runtime。
- 保護與Console：最終完整性核對、三個原手動欄位、來源Prefab、7200樹、無臨時相機、TimeScale1、Scene dirty=false均PASS。58保護檔SHA全同；最後Console錯誤增量0、即時錯誤0，未清除歷史紀錄。保留既有MetaXR未連Link、第三方過時API及Mission未指定AgentType查路警告，不越界改Mission／XR；截圖API改寫輸出到Assets/Logs所留孤立meta已清理，其警告保留為工具歷史。
- 證據與工具：官方unity-cli／AI Navigation技能、diagnose的同口徑失敗→通過採樣、PowerShell／rg／SHA、Unity原生Scene／Terrain／NavMesh API、run_script／eval／recompile_status／console／原生Game View。報告`Logs/EnvironmentNaturalization-*.txt`，最終圖`Final-Road`／Warzone／TrenchSlope／四營地／RiverWater／BurntWreck；完整紀錄 `.scratch/environment-naturalization/2026-10-29/`，素材與重建／回復說明在生成資料夾`README.zh-TW.md`。新工具只在Editor，沒有新增Runtime Inspector欄位；未來新增可編輯欄位仍須中文Tooltip。
- 本輪Scene已保存，Editor回Edit Mode；原UI及NPC Windows成品保留，**這次沒有重建exe或做獨立Player效能／Quest硬體驗收**。低面數風格仍保留，不宣稱與主參考051207藝術圖1:1／GIS或已達寫實品質。未Commit／推送；本輪範圍完成，沒有新增未確認的後續工作。

```yaml
環境工作狀態: 本輪已完成並保存，等待使用者試玩回饋
目前場景: BattlefieldMission
活動Terrain: BattlefieldNaturalization/MilitaryLogistics_CorrectedTerrain.asset
CLI固定版本: 1.0.0-beta.13
原五路網: 已恢復，非水下1948中心採樣PASS
坡面活動戰壕: 0，不合理擺件停用保留
戰爭彈坑: 8區及保護外圈高度差0
原草綠區六層完全保留比例: 89.31%
Terrain樹: 原6000全同，新增1200
人車: 48固定NPC，17功能車，8車往返及南北橋PASS
停讓與聊天: PASS
保護檔SHA: 58項全同
場景保存: true，dirty=false
測試模式收尾: Edit Mode，TimeScale1，無臨時QA物件
本輪未做: Windows重建、Player效能基準、Quest驗收、無人機或UI改動、commit或push
下一步_已確認: 無新增計畫；等使用者試玩意見
```

## 最新完成｜2026-10-29 UI 套用、HUD 與地名動畫

- 使用者已正式授權將原概念稿套用，包含部署、飛行HUD、成功／未完成結算，地名出場及滑鼠移入輕跳，選區圈代表實際部署範圍；之後要求更貼近原稿比例、標誌與裝飾，並指定使用重新繪製的森林／道路／河流地圖質感。
- 已實作：`MR2FLYBattlefieldUI.cs`、新增 `MR2FLYTacticalGraphic.cs` 與 `MR2FLYMapLocationLabel.cs`；Mission僅新增三個唯讀UI資料屬性；Resources/MR2FLY/UI有藝術地圖與原稿靜態品牌／裝飾／按鈕來源。可調欄位均有中文Tooltip。沒有改無人機、NPC、人車與地形規則。
- 驗證：`Logs/UI-Integration-PlayMode.txt` 最終120項UI／文字高度PASS；含真正逐幀動畫、暫停仍跳動、固定命中框、地名點擊傳遞、實際選區直徑、4卡片、正式開始、49人交接、照片／特徵、HUD計時、準星、成功／未完成及分數；正式重新部署按鈕亦驗證回48人。
- Windows：獨立輸出 `Builds/UIBattlefield/MR2FLY_UI.exe`，原NPCBattlefield保留；最終Succeeded、0錯誤／4警告、1,319,967,385 bytes。2026-10-29 06:10最終版1920×1080實跑PASS：49人／8車30秒、誤殺計分／重新部署、車體最高22.00km/h；2677幀、約89.23FPS／P95 11.14ms。Editor同時存在，短測不作版本效能比較、Quest或戰鬥尖峰驗收。
- 畫面：已依使用者原稿修正寬地圖、右卡比例、原稿標誌與主按鈕、地名無底框及結算狀態圖示；結算改不透明底，消除前張HUD透出。**更正先前缺字判讀**：同回呼舊圖、前次圖及延後.6秒的新圖SHA-256完全相同（493E185D…），目視覆核文字完整，沒有證據證實字型缺字故障或延後截圖修復了它；延後僅保留為開發驗證取穩定畫面的安排。
- 原生截圖與報告：`Logs/UI-PCPlayer-Deployment.png`／Flight／Result、`UI-PCPlayer-Probe.txt`／json，最終三圖均已目視檢查。詳細紀錄 `Docs/UI_Design/2026-10-29/執行紀錄.md`、使用交接文件及 `.scratch/ui-integration/2026-10-29/`。
- 原場景有三個未保存差異：Supply Truck局部Y14.58、Supply Truck Wheels停用、Stacked Small Crate局部Y118.475，開工snapshot保存。BuildPipeline會詢問／保存場景；曾在建置後還原磁碟基線，並用GlobalObjectId精確恢復三個記憶體差異，全文快照比對相同。僅MarkSceneDirty不足，之後Import可能重載，應使用scratch中的 `MR2FLYRestoreUnsavedScene.cs` 實際全文驗證。41保護檔在已完成的還原核對時全同。
- 對話框已解除：使用者回覆誤按Save，最後建置完成後又按Ignore保留Editor內容。`MR2FLYRestoreUnsavedScene.cs`全文核對PASS：記憶體等於開工未保存快照、磁碟等於原磁碟版、dirty=true；41保護檔SHA全同，證據 `unsaved-restoration-proof.json`／`protection-final.json`。未執行遭拒的Don't Save，沒有殺Editor。
- 另一工作：使用者明確授權傳訊指派「規劃地圖場景生成」聊天 `019f5132-6d93-7ae2-b0cc-0a17e63ca222` 補環境並修粗大道路；最終主要參考為 `C:/Users/user/OneDrive/圖片/Screenshots/螢幕擷取畫面 2026-10-29 051207.png`。UI收尾已透過send_message_to_thread明確釋放Editor，wait_threads確認對方已active。交接時BattlefieldMission、Edit Mode、compiling=false、dirty=true；已要求其先另存副本、保留原三個未保存差異、不碰UI腳本／Resources。環境尚在另一聊天執行，不能把指派／交接當成環境已完成。
- 本輪UI範圍已完成，沒有新增未確認的UI功能。已授權的後續工作為另一聊天的環境補強與粗路修正；Quest尚未驗收，未Commit／推送。

## 最新完成｜2026-10-29 人車多樣化、聊天與短橋修正

- 使用者範圍：增加NPC／坦克種類與人口，替換方塊樹，依營地任務調度車隊，增加跨河通道；追加NPC雙人聊天。原無人機核心與Quest仍延後。
- 使用者已確認：保留現有約兩倍坦克尺寸、優先有份量。Stuart量測約4.46m寬／9.59m長，不按實車1:1縮小。
- 使用者最新否決：200×32m灰色方橋與為此新增的粗泥土路過度突兀。該版路寬／整坡決策已撤回，不能拿舊橋圖片當交付。
- 已保存場景：48名固定NPC（四營地各12、四職務各3），12持槍守衛；一般人員服裝／帽型／背包等完整組合超過20種。17款WW2車型各一台，8台分四支雙車隊、9台停放；保留實際來源貼圖的18份URP車身／履帶材質。
- 短橋決策：採用EmaceArt免費Roadside Tales橋模組，南北各36m長、9.5m總寬／8.7m通行面，補連續木板、縱樑與落河床支柱。預約單車通行；不是原大灰板橋。原作者允許免費個人／商業遊戲使用，非CC0。來源SHA與清單保存scratch。
- 地形保護：MilitaryTerrain是獨立副本；GetHeights與GetAlphamaps全點比對原資料完全相同，原6000棵Terrain針葉樹恢復；Unity場景API恢復168個被寬路移除的植被。原方塊樹改為既有UNS針葉樹，不額外為道路清林。
- 路網：主營地↔北部山腳集結點↔東營地↔南入口↔主營地；北部在自然平地交接，東部繞緩坡，不挖寬路。22km/h行軍／12橋面／8營地、24秒交接；這些是遊戲值。大車導航半徑3.6／高7／坡30／台階.8，按放大車體半寬設定，原Humanoid與舊車型設定保留。
- 南橋斷點已定位：原11顆Ford Stone的NotWalkable碰撞穿進橋面，移至橋旁後PathComplete；不是以加厚隱形河壩或拓寬地形解決。對照過程未保存的厚橋下碰撞已撤回。
- 聊天已PASS12項（18:18:48）：四對互相面向、Talk／Listen與手臂骨架更新、10秒結束恢復職務、18秒冷卻重聊、威脅／死亡中斷；新增LOS防止隔牆聊天，無新增語音。
- 車隊測試：前輪八車完成往返及兩橋跨越，但導航重新投影／避讓會把實際車體推移過快，失敗報告保留。現已以逐幀車體位移限速與停讓固定位置，最終43項人車／跨橋檢查PASS；八車各至少兩次營地交接，南北兩橋各兩車完整跨越且無雙車同時入橋，實際最高22.024km/h。NavMeshAgent.velocity內部回報仍會尖峰，不把它當成畫面實際速度已穩定的證據。
- 工具與驗證：PowerShell／rg／SHA基線、Unity CLI eval／run_script／job／recompile_status，模型剖面與實景PNG檢視；每次來源修改明確Refresh＋RequestScriptCompilation，避免載入舊DLL。62個NPC Runtime可編輯欄位均有中文Tooltip，12保護檔與開工基線相同。
- 清理：WW2來源FBX／貼圖89檔SHA相同；18來源材質經Unity格式回存／既有URP轉換不作位元相同宣稱。已清除本輪重複解包270,255,046 bytes，官方快取與已匯入來源保留。未用橋模型及解包／重複包已清理，合計274,858,525 bytes（約262MiB）。
- 73項任務回歸與13項3m急閃均PASS。坡面連續性檢查改以水平位移×tan35度扣除正常爬坡，額外高度差最大.010m；先前單用1m／frame不適合五倍模擬，失敗報告保留，沒有改地形來迎合測試。橋資產已比對所有保存場景相依性，清除44個未用模型／Prefab等1,446,093 bytes；模型與色板2/2來源SHA相同。人車停讓亦PASS：擋車3秒位移.0155m，離開後5秒恢復行駛9.71m。最終Windows重建Succeeded／0錯誤／1警告／1,305,867,665 bytes，已實跑PASS（49人、8車、四組聊天、目標活動／誤殺計分／重新部署），車體最高22.003km/h。12個保護檔最終SHA全同。沒有Commit或推送。

- 最終交付：Assets/MR2FLY/Scenes/BattlefieldMission.unity已保存；Builds/NPCBattlefield/MR2FLY_NPC.exe已更新並實跑，需保留整個輸出資料夾。2026-10-29收尾時未偵測到Editor程序，未重新開啟；測試Player已正常退出。
- 最終PC紀錄：Logs/NPC-Military-PCPlayer-Final.txt／json；1280×720、i5-12500H／RTX4060Laptop、30秒49人／8車背景模擬，平均80.35FPS／P95 14.68ms。此次Editor沒有程序；Probe JSON的通用note仍寫Editor同時運行，以實際程序盤點為準。不作同環境效能比較、戰鬥尖峰或Quest驗收。
- 建置收尾：首輪Succeeded但Meta XR複製舊RuntimeActionBindings.json報已存在；已備份並移除單一舊輸出檔後重建，0錯誤／1警告。未修改XR套件、輸入設定或無人機。首輪Windows及最終Windows皆PASS，但不是宣稱相同建置連跑兩輪。
- 保護核對例外：原共享Terrain二進位SHA與16:15紀錄不同（目前65BBDA09…，檔案17:26寫入），沒有原二進位副本，無法定位內部差異；未擅自覆寫，不列為完整位元未改。18:11高度與道路貼圖逐點比對新場景副本和目前原Terrain完全相同。詳見Logs/NPC-Military-OriginalTerrain-Protection.txt。其他12項SHA全同。
- 已完成使用者這輪授權範圍；未新增下一階段承諾。可接續依使用者試玩意見調整橋風格與配置，無人機核心／受損與Quest仍延後。
## 最新補充｜2026-10-28 UI 視覺提案與 Holopix 提示詞

- 使用者要求：參考兩張黑灰黃情報介面／軍事準星圖片，製作符合本專案的 UI 提示詞與圖片，交給 Holopix 製作。本輪範圍是設計素材，不是 Unity 實裝。
- 已交付：`Docs/UI_Design/2026-10-28/` 內有部署、飛行 HUD、結算三張概念 PNG（各 1672×941），以及無字透明元件參考板（2023×777 RGBA）、`Holopix提示詞與製作指南.md`、`執行紀錄.md`。
- 提案決策：霧黑／暖白／戰術黃、少量紅色扣分、原色人物縮圖；保留外貌與大概區域部署、照片與兩項特徵辨認、現有準星及結算。飛行中央留白，不加入血量、彈藥、電池、雷達、透視與自動鎖定。
- 工具與驗證：PowerShell／rg／Git／view_image 核對現況；內建 image_gen 生成四張並修整一次元件板；web 查核 Holopix 官方首頁，app 頁未能讀取，未登入或消耗 Holopix 點數。System.Drawing 唯讀確認 PNG 尺寸及元件板 Alpha；41 個 Runtime／場景／Packages／ProjectSettings 保護檔 SHA-256 相同，證據 `.scratch/ui-art-direction/2026-10-28/verification.json`。
- 界線：AI 圖內地形、角色、比例尺、部署圈及示例文字不是正式遊戲資料；後續須以現有地圖／Portrait 與 Unity 文字取代。元件板未切片，不是完成的 Sprite Atlas；1920×1080 是製作基準，非本輪生成尺寸。未修改 Unity 場景／腳本，未驗證新 UI Runtime 或 Quest。
- 下一步確認：本輪提示詞與圖片製作已完成；使用者尚未確認最終配色／版面或實裝，不將整合、新功能或 Quest 改版列為已授權下一階段。原玩法與建置檢查點如下，仍然有效。

## 目前檢查點

- 檢查點：`32 人／8 坦克／大型煙火與 3m 急閃已交付；42 項擴充、13 項急閃、72 項任務、人車停讓及同版 Windows 兩輪 PASS`
- 日期：2026-10-28（Asia/Taipei）
- 使用者確認：先以 PC 完成自主戰場 NPC 與搜尋擊殺玩法，玩家選外貌及區域後隨機部署目標；誤殺扣分，反擊受損留到下一階段；2026-10-28 改用較寫實免費角色，取代先前嚴格 CC0／低面數人物限制；不調整無人機。
- 用途：這是上下文壓縮後的專案現況來源。後續開始工作前先讀本檔，再讀相關專門文件。
- 版本狀態：`D:\UNITY\MR2FLY` 已是 Git Repository；本檢查點保存目前執行結果與決策，但本次沒有建立 Commit。

## 本輪最終交付狀態（2026-10-28 14:12）

| 項目 | 保存狀態與驗證 |
| --- | --- |
| 場景與入口 | BattlefieldMission 已保存，Editor 停在 Edit Mode、dirty=false；Windows 位於 Builds/NPCBattlefield/MR2FLY_NPC.exe，需保留整個資料夾 |
| 人口 | 四營地各八人，32 固定 NPC＋1 部署目標，八名持槍守衛；全員導航啟用、動畫控制器引用有效 |
| 感知與反應 | 45m／90 度目視、14m 聽覺、.6 秒目擊確認；頭身均遮蔽的掩體、抵達蹲伏、近距呼叫最多兩名守衛 |
| 急閃 | 俯衝進入身體中心 3m，守衛翻滾／其他人滑步；.65 秒、約 2.2m、冷卻 3 秒，受導航與碰撞限制；普通飛行不觸發，沒有無敵 |
| 載具與煙火 | 四台停放 Sherman＋四台巡邏 Stuart；獨立寬車體導航與人員停讓；新增十二處大型煙火，共 66 組粒子系統 |
| Editor 證據 | NPC-Camp-Expansion-Final-PlayMode 42 PASS、NPC-Emergency-Dodge-Final-PlayMode 13 PASS、NPC-Camp-Expansion-Mission-PlayMode 72 PASS、NPC-Vehicle-Yield PASS |
| Windows 證據 | NPC-Camp-Expansion-PCPlayer-Final 與 Repeat 均 PASS；同一 exe 兩輪各 30 秒，33 人及四車實際導航，車輛每輪各行駛約 60–62m；三張可見畫面已檢視 |
| 建置與粗略效能 | Succeeded、0 錯誤／4 警告、1,030,014,189 bytes；1280×720、i5-12500H／RTX 4060 Laptop，兩輪平均 88.57／88.97 FPS、P95 11.22／11.15ms |
| 保護與清理 | 十個保護檔 SHA 與開工基線一致；保留原 Humanoid 導航參數；53／53 中文 Tooltip；僅清除本輪解包複本 31,326,109 bytes；未 Commit／推送 |

- 界線：急閃使用現有 Roll／Slide_Start，沒有新增獨立飛撲動畫。3m 的反應時間極短，原 15m 爆炸仍可能擊中閃避中的 NPC；煙火目前只影響畫面，不遮擋 AI 視線。未驗收 Quest、長時間或戰鬥尖峰效能。
- 已保留問題紀錄：第一輪 Windows 坦克巡邏斷言曾失敗；只加入逐車量測並重新建置後，同版連續兩輪通過，沒有改巡邏邏輯，首次原因尚未重現或確定。不得把重跑通過說成已找到並修復該次原因。
- 使用者已確認的方向仍是四類職務與戰場反應；坐下起身、交談交接、更細戰術、無人機受損及 Quest 尚未納入本輪完成，沒有新增未經使用者確認的下一階段承諾。

## 營地人口、感知與 WW2 載具：過程與決策紀錄（歷史）

- 使用者要求增加人口、稍縮短發現距離、以視覺／聽覺察覺無人機、尋找視線外掩體、呼叫士兵反擊，並使用已下載 WW2 Armed Forces Demo，在營地均衡擺放或巡邏；原無人機仍不調整。
- 本輪基準：四營地各 8 人，共 32 名固定 NPC＋1 任務目標；目視 80→45m、視角 110→90 度、聽覺 24→14m，目視累積 .6 秒才確認。這些是試玩用可逆數值，不是使用者已確認的最終難度。
- 導航盤點（Unity CLI 實際連線）：目前 BattlefieldMission 有 24 NavMeshAgent、1 個有效 1400×400×1400 PhysicsColliders NavMeshSurface，agentTypeID=0、2328 個 Modifier、0 Obstacle／Link。AI Navigation 2.0.9 已安裝，不升級套件。CLI beta.13 現可連上 PID 35688／port7800，直接用 Unity API，不再放臨時檔案指令橋。
- 場景有未保存編輯，先用 Unity SaveScene(saveAsCopy) 保存 `.scratch/npc-camp-expansion/BattlefieldMission_before_live.unity`；本輪採原場景增量套用，不從舊 Prototype 覆蓋。腳本、磁碟場景及保護檔基線保存於同一 scratch 目錄。
- WW2 來源：使用者快取包 `JonahH/3D ModelsVehiclesLand/WW2 Armed Forces Demo.unitypackage`，284,676,534 bytes；官方包頁 184465，免費／Standard Unity Asset Store EULA，版本與 SHA 見 `ww2-source.json`。包有 18 種坦克、獨立車輪／履帶／砲塔；本輪只匯入 Stuart／Sherman 與履帶的 17 個 FBX／材質／貼圖，約 31MB，未匯入第三方展示腳本、場景、整包其他載具。
- 調度決策：每營地一台停放 Sherman 與一台巡邏 Stuart，共 8 台；停放車有碰撞與人形導航排除，可成為掩體。巡邏車用獨立 2.6m 半徑、3.4m 高、22 度坡度導航，不把寬坦克硬塞進人形路網；沒有新增坦克射擊／血量／玩家操控。
- 行為實作：目擊後延遲求援、每次最多最近兩名 42m 內守衛，接獲訊息只前往最後已知位置，不繞過遮擋直接開火；非武裝目擊者會播 UAL 電話／求援姿態。躲避候選須通過頭／身體遮擋與完整路徑檢查；沒有掩體時向遠離威脅的方向撤離。感知與新增載具 Inspector 欄位附中文 Tooltip。
- 工具紀錄：rg／Git／SHA 快照、官方 Asset Store 查核、tar 只取所需來源、Unity CLI status／命令 schema／eval／run_script 盤點及場景快照、apply_patch 程式。正在 recompile；尚未宣稱 32 人、求援、躲避與坦克巡邏已實測通過。
- 場景套用已成功，`Logs/NPC-Camp-Expansion-Setup.txt`：32 人、八名持槍哨兵、四台停放 Sherman、四台巡邏 Stuart；西岸有跨營地路線，東營地保持本岸巡邏。北營地固定方形車路初次不連通，改選附近實際連通的寬車道路點後成功，不降低導航半徑來硬過障礙。
- 新導航型別需將全域設定物件標記 Dirty 並 AssetDatabase.SaveAssets 才會寫回 NavMeshAreas.asset；只更新記憶體或 SaveToSerializedFileAndForget 不足。已確認持久檔包含新型別；原 Humanoid 半徑／坡度未改。原設定備份於 baseline/NavMeshAreas.asset。
- 使用者追加要求更多、更大的戰場煙霧與火花。新增 `MR2FLYBattlefieldDamageSetup`，複用已轉 URP 的 WarFX 實例，營地外圍增加十二處大型煙柱／餘火／火花，設定循環、逐系統上限與自動剔除，不修改原地形、光照、後製或無人機。
- 新驗證將實測 60m 不警戒、30m 確認後反擊、背後 10m 聲音只調查、牆壁遮擋、掩體頭身遮蔽與實際到達、附近守衛求援與失去威脅恢復職務，以及坦克車輪／導航與大型煙火畫面。目前尚未完成這輪 Play Mode／PC 驗收。
- 已編譯成功並產生新畫面：`NPC-Expansion-TankPatrol.png`、`NPC-Expansion-CampAndSmoke.png`。初輪實際模擬確認 33 人合法導航、至少 29 人移動、四車各行駛約 58–63m、車輪轉動、60m 不警戒與確認時間生效；畫面已檢視，更多煙火可見。全場粒子由 18→66 組，新增十二處大煙火。
- 測試重複 ResetForRound 時，原控制器的 lastTakeoff 需要一個真實放開按鍵幀；已只修測試為放開兩幀再按 T，沒有改無人機。另一輪遇到原單次隨機部署挑中小導航島，BeginMission 改為在所選區域最多重選八次、每次均需兩個連通路點；合法區域與出生距離限制保留，正在重驗。
- `.scratch/npc-camp-expansion/tooltips-check.json`：49 個 Runtime SerializeField、49 個中文 Tooltip。十個既有保護檔目前無差異；新增載具型別僅改 NavMeshAreas.asset，原 Humanoid 設定保留。
- 核心擴充行為已完整 PASS，封存 `Logs/NPC-Camp-Expansion-Core-PASS.txt`：32＋1 人、四車實際巡邏、貼地、遠近目視確認、視線遮擋、背後聽覺只調查、近距求援、不透視射擊、掩體實際遮蔽與威脅消失恢復職務。掩體檢查改在目標狀態達成時判定，避免等到 12 秒記憶已到期才檢查舊狀態。
- 圖片與量測發現 AddComponent<NavMeshAgent> 自動依模型設了 baseOffset=1.7246m，造成坦克漂浮；生成器明設 0，Runtime 依 Terrain 修正偏移，四車離地已量測為 0.00m。沒有降低車輛烘焙半徑或讓坦克穿障。
- 使用者追問「有躲避的動作嗎」：已說明一般 NPC 為跑向掩體→蹲伏，另有抬手求援；守衛為趕往支援／瞄準／反擊，翻滾／飛撲尚未接入。正在追加「抵達後實際 Crouch 狀態」與近距圖片驗證，隨後仍須原任務 72 項回歸與新版 Windows 測試，不因這個追問取消原擴充目標。
- 追加蹲伏檢查已完成：`Logs/NPC-Camp-Expansion-Final-PlayMode.txt` 共 **42 項 PASS**，包含實際到達掩體目的地（距離 0）、Crouch 動畫與 `NPC-Expansion-CrouchCloseup.png`；圖片已檢視為單膝蹲低姿態。
- 使用者再指定：翻滾／飛撲類瞬間急閃，在無人機俯衝靠近約 3m 時發生。已接入逐物理幀／畫面幀近距判定及移動線段檢查，普通飛行不觸發；守衛用 UAL1 Roll，一般人員用 UAL2 Slide_Start，兩者加速至 .65 秒，最多沿合法無障礙路線移動 2.2m、冷卻 3 秒。現有來源沒有另稱真正飛撲的新動畫，不以滑步冒充飛撲。
- 急閃不改無人機、不瞬移、不加無敵，仍按 15m 原爆炸判定；3m 在原俯衝速度下反應時間極短，動作不保證避過爆炸。Runtime Inspector 新增四欄均有中文 Tooltip，預計共 53 欄。正在 `MR2FLYEmergencyDodgeValidation` 驗證，尚未把新急閃列為已通過。
- 原任務回歸遇到目擊確認延遲後，固定 2.5 秒檢查恰在首次開火當幀，Shoot 進度為 0；已讓測試最多多等至 4.5 秒以觀察實際動畫，不取消射擊進度要求。接續仍須完整三輪回歸與新版 Windows 程式驗證。
- 後續 Console 證據修正上述初步判斷：主要原因是人物生成工具 DeleteAsset／重建控制器更換 GUID，部分守衛的 runtimeAnimatorController 變成 null；延長測試窗口並不是修復。這也使急閃設了計時後在讀取動畫清單時 NullReference，計數未完成。
- 已修生成工具：重用既有 AnimatorController、按名稱更新狀態，Combat 動畫以 CopySerialized 保留 GUID；Prefab 保存後同步匯入，場景守衛明確接回控制器並記錄 Prefab override。32 人控制器引用已逐一讀取全部為 true；新測試追加引用檢查，正在重驗急閃與原任務射擊。
- 急閃最終 **13 項 PASS**，`Logs/NPC-Emergency-Dodge-Final-PlayMode.txt`，含普通飛行 2.8m 不觸發、俯衝 4.5m 不觸發、進入 3m 觸發翻滾／滑步、合法連續位移、冷卻不連發、閃避中照原爆炸受傷；Roll／Slide 圖片已目視檢查。求援不再打斷正在進行的急閃。
- 原任務三輪 **72 項 PASS**，`Logs/NPC-Camp-Expansion-Mission-PlayMode.txt`，實際 Shoot 正規化進度 1.316；真實 T／Shift 碰撞、單獨誤殺、目標加旁人、重新部署均通過。Pipeline 背景幀要保持在同一 Editor session 跨重載推進；若命令仍執行要保留 exec sessionId 並等完成，不丟棄中間工作狀態。
- 人車停讓額外實測 PASS：`Logs/NPC-Vehicle-Yield.txt`，在正行駛且路點未到的車前 5m 放置測試人員，車速降至 0／isStopped=true；移開後繼續行駛 85m。中間曾誤在未進入 Play Mode 的第 4 幀觀察，已排除並重新用正式 editor_play 及幀數驗證；最後捨棄臨時未保存變動，重新載入已保存場景，確認 32 人導航全啟用、控制器全有效、四車巡邏、Scene dirty=false。
- `tooltips-check.json` 已更新 **53／53 中文 Tooltip**。本輪 PC 建置前已備份並清除輸出目錄舊 RuntimeActionBindings.json，避免前版 Meta XR 因 CopyTo 不覆寫而報錯，沒有修改 XR 套件或輸入設定。
- 首輪 Windows 建置成功（0 錯誤、4 警告、1,030,014,073 bytes），但獨立程式的四車巡邏斷言失敗；32／33 人、控制器與部署已通過。失敗證據保存 `player-patrol-first-failure`，沒有把它列為完成。重新進入保存場景的 Editor 模擬，四車各移動約 45–56m 且均掛接導航；正在為 Player 增加逐車啟用／導航／位移量測以找出差異。
- 建置後 Pipeline 仍監聽 7800，但 CLI 登錄檔消失；使用 cua_repl 在既有 Project Settings > Pipeline > Editor 按 Restart 後恢復，未升級或修改 Pipeline 套件設定。
- 加入逐車診斷後重新建置（0 錯誤／4 警告、47.97 秒），Windows 14:10:25 全流程 PASS：33 人、八哨兵控制器引用、四車各 61.6–62.2m、導航、目標行走、誤殺及重新部署；三張可見畫面已目視檢查。這次只增加驗證資訊，沒有改巡邏邏輯，因此首次失敗原因仍未知，正在同一 exe 再跑一輪確認。
- 新 Windows 粗略基線為 1280×720、33 人／四台動態車及大型煙火、30 秒背景模擬：平均 88.57 FPS、P95 11.22ms、Unity 配置約 534.33MiB；不是戰鬥尖峰、Quest 或長時間效能驗收。
- WW2 解包複本已核對後清除 31,326,109 bytes；14 個模型／貼圖與來源一致，三個材質為必要 URP 轉換，來源17檔均與原包清單相符。保留使用者的官方壓縮包及實際使用的 Assets。
- 建置自動回存的兩個 URP 設定先備份至 build-generated-settings 再限定還原，十個保護檔 SHA-256 全部與本輪最初基線一致（protected-final.csv）；NavMeshAreas.asset 的車輛型別為本輪必要變更，原 Humanoid 參數未改。
- 同一 exe 第二輪於 14:12:04 PASS，四車各 60.2–62.3m，33 人導航、目標活動、結算與重新部署再次通過；首次巡邏失敗未重現，原因未定。最終 Inspector／場景檢查確認 BattlefieldMission、32 人引用全有效、四車、dirty=false／playing=false；交付時保護檔再核對仍為 10／10 相同。

## 追加 Low Poly Soldiers Demo（2026-10-28，已完成）

- 使用者提供官方網址並要求評估添加到專案：`https://assetstore.unity.com/packages/3d/characters/low-poly-soldiers-demo-73611`。這是追加軍人種類，既有 Survivalist 版本保留，不把上一個已完成里程碑撤回。
- 官方頁／展開後說明已核對：Polygon Blacksmith，免費、Standard Unity Asset Store EULA、2.5MB、v1.1（2026-08-26）；Demo 實際僅一個士兵模型、一把附掛武器、一張 50% 解析度迷彩貼圖及 combat idle／combat run／shoot 三段動畫，不是完整士兵包。
- 官方目前以 Unity 6000.5.0f1／URP 標示相容；本專案仍為 6000.0.60f1／URP 17.0.4。待取得原始包後檢查 FBX 骨架、Humanoid 轉換與材質，優先沿用現有 URP，不自行升級 Editor／套件，不先宣稱已相容。
- 使用者回覆已自行關閉 Windows 網路權限提示；已從 Editor 的 My Assets 找到既有資產（取得日期 2023-10-05）並下載。沒有處理帳密、接受新 EULA 或更動 Windows 網路權限。
- 實際取得的 Package Manager 與包內 AssetOrigin 版本為 **1.0**，公開頁顯示 1.1；以實際下載版本為整合證據，不把頁面版本當作包內版本。官方快取 2,578,482 bytes，SHA-256 `8D914D9A541E8B8B7017CA1B10085FE3F4AABFDEBD0D5FA67682B99B0A20CEDA`。
- 已檢查包內無額外程式碼，只匯入 4 個 FBX、2 張貼圖、2 個材質與來源 GUID；略過展示場景、展示地板及原展示 Prefab。來源保存在 `Assets/LowPolySoldiers_demo`。
- Unity API 匯入證據 `Logs/NPC-Soldier-Import.txt`：士兵模型及三段動畫均為有效 Humanoid；待機 3.333 秒、跑步 1.667 秒、射擊 0.5 秒；兩個材質已是 URP/Lit。沒有升級 Editor／套件。
- 實作決策：六名普通 Guard 使用持槍 Demo 模型，其餘職務與四個辨識目標保留 Survivalist。Demo 無持槍步行，先放慢原生跑步動作保持雙手持槍；工作／死亡沿用 UAL，需完成實測。生成工具在建立四個目標後才替換 Guard，避免四個目標意外變成相同 Demo 士兵。
- 工具紀錄：官方頁核對、cua_repl 操作 My Assets 下載、PowerShell／tar 內容及雜湊盤點、Unity API Humanoid 匯入、apply_patch 新增局部生成工具。當前仍需動作畫面、任務回歸及 PC 建置驗證。
- 關鍵步驟：`Logs/NPC-Soldier-Apply.txt` 確認六名哨兵完成替換；`Logs/NPC-Soldier-PlayMode.txt` 的 25 項導航／有效骨架／貼圖／五種狀態與無 Root Motion 位移檢查通過，五張姿態 PNG 已產生，待機／跑步／死亡已目視檢視。拍攝階段起初受其他 NPC 避讓推動，已只在測試中停用拍攝對象的 NavMeshAgent，正式角色導航未更動。
- 生成工具初次使用了此版本未提供的 AnimationClipSettings 根鎖定欄位，已移除並重新編譯；正式人物沿用 `applyRootMotion=false`。這不是 Editor 相容性升級，最終須以新編譯／Play Mode 結果為準。
- 十個保護檔案在新士兵套用後 SHA-256 仍一致：`.scratch/npc-additional-soldier/protected-before-build.csv`。沒有更改無人機控制器、舊任務、原 QuestDev／CesiumPreview、Packages 或 TimeManager。
- 任務回歸新增「實際射擊動畫進度」後重現原有反擊邏輯問題：ShotsFired 已增加，但每次射擊下一幀就 CrossFade 回 Aim，Shoot 播放進度為 0。失敗證據 `.scratch/npc-additional-soldier/mission-shoot-repro.txt`；只調整 NPC Awareness：目前／轉換中的 Shoot 播完前不切回 Aim，射速與警戒判斷不變，正在回歸確認。
- 修正後完整三輪任務回歸 **72 項 PASS**，`Logs/NPC-Soldier-Mission-PlayMode.txt`。實際反擊中的 Shoot 正規化進度達 1.529，遮擋後停止射擊、恢復職務、目標加附帶傷亡、僅誤殺、真實 T／Shift 俯衝及 Editor 重新部署均通過。接續 Windows 建置與獨立程式驗證，尚未把上一版 exe 當成本輪結果。
- 八個匯入素材內容與官方包逐一 SHA-256 相符（`imported-payloads.csv`），只改 ModelImporter 的 Humanoid 設定；已清除本輪解包暫存複本，保留官方壓縮快取與清單，避免重複占空間。
- Windows 最終：`Logs/NPC-Soldier-PCPlayer-Final.txt`／JSON，2026-10-28 04:49:32 PASS。實際可見視窗的部署、搜尋、成功結算三張 PNG 已目視檢查；六名有效新骨架哨兵、25 人 30 秒模擬、導航、目標活動、逐人誤殺計分及重新部署均通過。
- 本輪 PC 粗略基線：1280×720、i5-12500H／RTX 4060 Laptop、開發版、靜態出生點與背景職務 30 秒，平均 89.7 FPS、P95 11.13ms、Unity 配置約 546.7MiB。這不是戰鬥尖峰、Quest 或長時間性能驗收。首次隱藏視窗測試雖功能 PASS，但三張擷取為黑圖，已排除並保存至 scratch；最終採可見視窗的新圖，未以黑圖通過目視驗收。
- Windows 建置 `Succeeded`，988,420,637 bytes，3 分 30 秒，1 個錯誤紀錄／6 個警告。這次的錯誤是 **Meta XR OnPostprocessBuild 複製既有 RuntimeActionBindings.json 的 IOException**，不同於上一版 Cesium 取消請求；沒有最終 C# 編譯錯誤，獨立程式流程 PASS。不為追加人物修改既有 XR 套件或輸入設定。
- 建置自動回存的兩個 URP 快取設定已先備份再還原，十個保護檔 SHA-256 全部與基線相同，見 `.scratch/npc-additional-soldier/protected-final.csv`。臨時入口移出 Assets 保存為 `.scratch/npc-additional-soldier/MR2FLYSoldierImportBridge.cs.txt`；正式生成／驗證選單保留，沒有 Commit／推送。
- 本輪決策已落實：普通哨兵使用附槍迷彩士兵，任務目標保留四種 Survivalist 外貌，原無人機／舊場景／Packages 保持原狀；略過展示資產，另清除本輪解包暫存 6,578,821 bytes。使用者確認的後續仍為依四種職務表逐項補齊坐下起身、交談交接與戰場反應，不把新增素材等同完整 GTA 行為系統。

## 寫實人物替換（2026-10-28，已完成本輪交付）

- 本輪完成：常駐 24 人與四個目標外貌改用免費 Survivalist 蒙皮軍人；照片、配件與軍綠／沙色長褲已更新；未使用卡通人物及舊材質完成無引用檢查後刪除，連同重複下載檔共 35.17 MiB。
- 驗證：人物動作 32 項、完整任務 65 項 Play Mode 檢查及 Windows 獨立程式最終 PASS。PC 三張截圖已檢視，部署版面無裁切，飛行簡報及成功／誤殺扣分結算可見；重新部署回到 24 人初始畫面。
- 可試玩入口：`Assets/MR2FLY/Scenes/BattlefieldMission.unity`；選單 `MR2FLY > NPC > Open Battlefield Mission`；Windows `Builds/NPCBattlefield/MR2FLY_NPC.exe`，需保留整個輸出資料夾。Unity 已回到 BattlefieldMission Edit Mode，原 Build Settings 仍保持 QuestDev／MR2FLY_Result。
- 最終 PC 證據：`Logs/NPC-Realistic-PCPlayer-Final.txt`／JSON，於 03:31:23 完成；1280×720、25 人、30 秒，平均約 86.3 FPS、P95 12.84ms。這是 i5-12500H／RTX 4060 Laptop、靜態出生點及背景職務模擬，不能宣稱戰鬥尖峰、Quest 或長時間效能已驗收。
- 建置成功，約 986MB；報告的 1 個錯誤訊息是 Cesium 在 AppDomain 重載時取消 ion profile 請求，另有 4 個警告，沒有最新 C# 編譯錯誤；離線 PC 流程已驗證。保留此限制，不為換人物擴大修正既有套件。
- Windows 測試版曾觸發網路權限提示；沒有代替使用者操作 Windows 安全性／允許網路連線。使用者已於追加士兵素材續作時回覆自行關閉提示；原測試流程及截圖已在不接受此權限下完成。
- 臨時指令入口已移出 Assets，原始碼與 meta 保存在 `.scratch/npc-stage1/MR2FLYNpcStageBridge_20261028.cs.txt`；正式建置、開場景與驗證選單保留。39 個新增 Runtime 可編輯欄位均有中文 Tooltip。
- 最終保護檔核對：八個既有無人機／任務／場景／套件／TimeManager 檔與兩個還原後的顯示設定共十個 SHA-256 全部一致，見 `.scratch/npc-stage1/protected-final.csv`。Survivalist 原素材、原 Build Settings 無新差異；保留使用者原有環境／場景／TimeManager 未提交變更，沒有建立 Commit 或推送。
- 工具紀錄：官方 Marketplace／Unity EULA 查核、Unity API 重建角色／動畫／場景及相依性清理、PowerShell／Git 雜湊比對、computer-use 刷新與實際視窗觀察、Windows 開發版自動流程及三張 PNG 目視檢查；沒有操作網路權限提示。
- 使用者確認的後續方向：沿用提供的四類職務表逐項補齊動作及互動；目前已接入站哨／巡邏／補給／等待及警戒反應，坐下起身、交談交接與更細掩體戰術仍待後續表現。無人機核心、受損及 Quest 仍維持延後，不把這些列為本輪完成項。

### 本輪過程與決策紀錄

- 使用者檢視人物後認為過於卡通，明確改用較寫實免費角色；職務與反應仍依提供的哨兵、巡邏兵、補給兵、休息／聯絡人員表。授權刪除已不用的人物素材以節省空間。
- 決策：沿用專案已匯入並轉換 URP 的 Slayver Survivalist 模組軍人。2026-10-28 官方 Marketplace 頁仍標 FREE／Standard Unity Asset Store EULA；不重新下載相同 204.4MB 套件，不把標準授權稱作 CC0。CC0 UAL 動畫仍保留並做 Humanoid 重定向。
- 本輪替換只修改 NPC 新場景／生成工具與外貌資料，不修改原 Survivalist 來源、原 QuestDev 或無人機控制器。原型方塊帽、方塊背包及方塊背心會改成角色原有的蒙皮軍裝配件。
- 寫實軍人已成功接入 24 名常駐 NPC 及四個目標 Prefab，原有 Humanoid 骨架有效。完整任務 65 項 Play Mode 檢查通過（含新增 Editor 重新部署案例）；最終軍綠／沙色長褲材質與照片已重建，正在相依性清理及人物動作重驗。
- 最新四外貌為深帽黑背包、棕帽沙色褲、無帽大背包、綠帽輕裝；不再使用卡通人物的幾何軍帽、方塊背包／背心。照片已實際檢視，來源材質保留 PBR 貼圖。
- 使用者貼出的職務表保留為發展基準。目前驗證的是站哨、巡邏、補給、等待與局部警戒／撤離／反擊；完整坐下起身、交談交接、更細掩體戰術仍待後續表現，不把表列所有動作誤稱全部完成。
- 已對所有保留 Assets 檔案做 Unity 相依性檢查，確認本輪 Kenney 人物與 12 個舊生成材質已無引用後刪除；另清除三個已匯入素材的重複下載 ZIP。共刪除來源檔案 36,877,670 bytes（35.17 MiB），未把 Unity Library 延後快取回收算入。報告：`Logs/NPC-Realistic-Cleanup.txt`，PASS。
- 清理保留 Survivalist 人物、UAL1／UAL2 原始 FBX、License／README、目前生成動畫與環境中仍使用的 Kenney 素材。沒有對整個 Assets 執行廣泛瘦身或刪除仍有引用的檔案。
- 清理後人物動作檢查 32 項再次通過，確認 12 人實際移動與腿部骨架持續更新，守衛／補給／休息工作循環完成。另存 `Logs/NPC-Realistic-Animation-PlayMode.txt`、`NPC-Realistic-Mission-PlayMode.txt` 及 Guard／Logistics 圖片，與舊卡通版本證據區分。
- 本機一般檔案讀取曾看到舊時間戳；改以直接讀取 Unity 本機輸出核對，確認動作報告時間為 2026-10-28 03:18:56，沒有重複把舊 PASS 當新結果。
- 首次測試建置於 2026-10-27 21:27:29 自動回存兩個 URP 內部變體快取檔，沒有改動使用者顯示選項；已先備份後還原本輪自動變更。嘗試在建置工具內直接還原時，GlobalSettings 仍被 Unity 映射而出現 IO 1224；已移除這段收尾，改在建置結束後以受控檔案還原，避免成功建置被收尾例外遮蔽。
- 寫實人物 Windows Player 首輪流程驗證 PASS：24 人部署、25 人模擬 30 秒、導航、目標活動、目標與誤殺結算、重新部署。原相對路徑截圖未落在指定 Logs，已改用絕對路徑並將截圖存在列為驗證條件；首輪不當作最終畫面證據。開發版驗證程式的新增檢查曾多一個括號，已修正後重新建置；只影響測試入口，不改人物／任務玩法。
- 先前首次 Windows 建置已成功，0 錯誤、6 警告、約 959MB、耗時 13 分 05 秒；它是卡通人物版本，不能當成寫實人物交付或新版本驗證。需重新建置並實際執行後才提供。
- 續作時確認沒有 Unity 程序，再啟動單一 Editor PID 31908，紀錄 `Logs/NPC-Realistic-Editor.log`。一般受限程序啟動未持續，改用允許的本機 Editor 啟動方式成功；沒有同時開第二個 Editor。

## NPC 實作進度（2026-10-27，歷史紀錄）

- 使用者授權依規劃順序繼續，已接續製作部署 UI、外貌資料、全場景導航、局部警戒與全名冊爆炸結算；這些程式正在 Unity 驗證，不把寫好程式等同已可玩。
- 完整任務的第二輪 64 項 Play Mode 檢查已通過：真實地圖點擊、選區隨機部署、唯一目標名冊、24＋1 人導航及移動、直接切回無人機、T 起飛、士兵目視反擊、牆壁遮擋停止射擊、補給兵撤離、失去線索恢復職務，以及目標／誤殺各種結算。另以原有 Shift 輸入實際俯衝撞地觸發 StrikeImpact，確認不是只呼叫結算函式的測試。
- 測試首次錯把兩秒內必須移動當作要求，但 NPC 原本有 0–3 秒錯開工作時間；已修正測試等待五秒，沒有為了通過測試移除角色錯開時間。驗證腳本 Key 常數曾遮蔽 InputSystem.Key，已更名並重新編譯。
- UI 截圖發現窄／寬視窗裁切，已改成整體容納的 CanvasScaler Expand 並讓背景填滿；Windows Player 將再檢查可見文字是否均在畫面內。第一份 Editor 部署截圖的裁切不能作為最終 UI 驗收。
- `MR2FLY > NPC > Build Windows Battlefield Playtest` 使用明確場景清單建置，輸出到 `Builds/NPCBattlefield`，不改原 Build Settings。開發建置中只有明確加上 `-npc-smoke` 才啟用 PC 驗證入口；一般啟動仍由玩家自行部署。
- 原 Drone Controller、舊 Mission／Enemy Runtime、QuestDev、CesiumPreview、Packages 與 TimeManager 八個保護檔案，2026-10-27 21:29 再次與執行前 SHA-256 比對全部一致。
- 新任務預計保存為獨立 `BattlefieldMission.unity`，不覆蓋原 QuestDev。新模式不啟用舊 Mission，因此不產生光圈或展示目標的開場鏡頭；仍沿用無人機及原俯衝設定。
- 外貌以 ScriptableObject＋Prefab＋實際拍攝照片保存，初版四種帽型／顏色及背包組合。角色為 CC0 Kenney 人物＋CC0 UAL 動作，帽包仍是幾何原型；未宣稱寫實軍人美術。
- 計分暫定目標 +100、每名附帶傷亡 −30，可在 Inspector 調整，這是可逆的初版數值而非使用者已確認的最終平衡。指定目標死亡即成功，僅非目標死亡不算成功。
- 河道第一版標記不可行走，避免尚未驗證的渡口／斷橋成為 AI 跨岸捷徑；渡河行為仍待後續切片。固定人口先由營地 12 人延伸北／東／南哨站各四人，尚待全場景驗證及效能量測。

## NPC 第一階段執行紀錄（2026-10-27）

- 使用者已正式確認：捨棄展示敵人的開場鏡頭及指向敵人的光圈；目標須有兩項可辨識特徵；指定目標擊殺成功即完成主要目標，附帶誤殺扣分，僅誤殺而目標存活不算成功；授權後續依規劃順序實作。無人機控制器及受損系統不在本階段調整。
- 第一階段建立獨立 `Assets/MR2FLY/Scenes/QuestDev_NPCPrototype.unity`，複用現有自然戰場。原 QuestDev、Build Settings 與無人機控制器維持原狀；驗證場景暫停舊任務及無人機物件，改用獨立 NPC 觀察相機。
- 素材已匯入 `Assets/MR2FLY/NPC/SourceAssets`，Kenney 模型／原生參考動作與 UAL1／UAL2 均成功建立有效 Humanoid Avatar；授權檔與來源註記保留。
- 已建立 200×220m 營地導航範圍、12 名 NPC、四類職務與無 Root Motion 動畫控制器。職務循環獨立於舊 Mission.RoundIsActive，使用可到達的 NavMesh 路徑。
- 首輪 40 秒 Play Mode 的 32 項檢查通過，包含全員移動、實際腿部骨架姿態變化、唯一身份、有效導航，以及守衛／補給／休息人員完成到點工作。長距離巡邏已移動但此輪未走完整圈，不宣稱完整巡邏循環皆已驗收。
- 目視檢查發現 FBX 骨架繼承人物身高正規化約 45.43 倍，初次配件被放大；已改為世界公尺尺寸掛接，並拆成每人的職務站位。修正後第二輪 32 項通過且四職務截圖已檢視；後續再把低矮道具標成不可步行並成功重建，正在重跑導航細節驗證。
- 工具：維持 Unity CLI beta.13，啟動前確認無其他 Unity，啟動單一 Editor PID 32912。Pipeline 雖回報服務在 port 7800，探索檔案未出現，CLI 無法連線；未更新工具／套件，改用本輪臨時 Editor 固定指令入口及 computer-use 刷新，場景／資產仍由 Unity API 產生，不手改 YAML。
- 首次工具把 Unity 的預覽動畫也納入尾碼匹配造成多筆結果，修正為精確動畫名稱後已成功建立；沒有為此修改來源動畫或第三方套件。
- 執行證據：`Logs/NPC-Stage1-Import.txt`、`NPC-Stage1-Build.txt`、`NPC-Stage1-PlayMode.txt` 及 Guard／Patrol／Logistics／Rest 圖片。臨時 `MR2FLYNpcStageBridge.cs` 待驗證完成移出 Assets；保留正式重建及驗證選單。

## 先前規劃快照（2026-10-27，以下保留當時尚未實作的紀錄）

- 本輪是玩法重新規劃與素材調查，尚未改動 NPC Runtime、場景或無人機。完整設計：`Docs/NPC_WORLD_REPLAN.md`；素材與授權證據：`Docs/NPC_ASSET_CANDIDATES.md`。
- 已核對較新檢查點與實際 Build Settings：主場景是 `QuestDev`，已有 1400×1400m 自然戰場 V2；新需求缺的是部署用平面地圖及自主 NPC 名冊，不是從零缺少地形。以實際場景俯視圖建立部署地圖，避免沿用舊 Google 選區流程。
- 使用者四項回答已記錄：PC 優先、玩家選外貌及區域後在區域內隨機部署、誤殺扣分且無人機受損之後再做、嚴格開放授權且接受低面數。新人物不採 Mixamo／Asset Store 免費素材來冒充開放授權；既有 Survivalist 保留原授權。
- 現有 Mission 只保存一名敵人且爆炸只判定這名敵人；現有士兵只有待機／巡邏／逃跑。規劃將普通 NPC 名冊與本局目標身份分開；每人依職務、局部感知、最後已知位置與少量性格參數選擇反應。
- AI Navigation 2.0.9 已安裝。依 Unity `initialize-ai-navigation` 技能盤點保存的 QuestDev：NavMeshSurface、Agent、Obstacle、Link、Modifier 均未發現，m_NavMeshData 為空；下一個實作切片先處理可走區、斷橋／壕溝／渡口與一個角色的導航。
- 舊開場直接展示敵人及通往目標的光圈與新搜尋玩法有衝突；文件建議新任務改成照片／特徵／大概區域簡報。這是建議，尚未刪除或更動舊流程。單次俯衝後是否立即結算、目標離區距離與計分數值亦列為待定。
- 建議製作順序：素材＋導航切片 → 平面部署／目標名冊 → 職務與事件反應 → 接回辨識擊殺／誤殺結算 → 擴展哨站人口及 Windows Player 效能驗證。首切片約 12 名普通 NPC＋1 目標，之後約 24–32 名僅為規劃數值，不代表使用者已確認人數或效能已通過。
- 素材盤點結果：Kenney Animated Characters Survivors 已下載並核對 CC0；實際只有人形模型及待機／跑步／跳躍等少量動作。Quaternius UAL1、UAL2 免費 Standard 亦已下載，包內授權均明確 CC0，各自 FBX 實際為 43 個 AnimationStack（含 T-pose），可供走跑、蹲伏、坐下、交談、修理、搬運、受擊、死亡與手槍動作的重定向測試。未宣稱具備完整雙手步槍戰鬥動畫。
- 模組士兵外觀包仍為候選：部分 Quaternius 素材頁的 CC0 與現行網站 QAL 文字不同，未取得明確包內授權的模型不匯入。已下載且 License 明確的動畫包與候選人物包分開記錄，不能互相推論授權。
- 工具與證據：`rg`／PowerShell／Git 盤點、官方網站搜尋／開啟、`Invoke-WebRequest` 官方免費包下載、ZIP License／README／清單核對、唯讀 FBX 節點解析、`apply_patch` 保存中文規劃。素材、SHA-256、License 與動作清單保存在 `.scratch/npc-world-planning/`；沒有執行第三方程式、沒有匯入 Assets。
- 驗證界線：8 個無人機／任務／敵人 Runtime、QuestDev／CesiumPreview、Packages 與 TimeManager 保護檔案前後 SHA-256 一致。保留既有環境與場景未提交變更。本輪不啟動 Editor、不執行編譯／Play Mode、不宣稱新 AI 已可玩。CLI 維持先前明確指定的 beta.13，未更新工具。
- 文件檢查：本輪文件範圍的 `git diff --check` 通過；全工作樹檢查另見既有 QuestDev 場景尾端空白，未為文件規劃清理或重寫該場景。最終比對紀錄保存於 `.scratch/npc-world-planning/verification.txt`。
- 已確認下一步的範圍：完成這份 NPC 與部署玩法規劃及開放素材調查；建議下一個實作交付是素材／導航切片。尚未將人數、光圈處理或重新派遣等未定規則當成使用者同意，不自動擴大至無人機耐久、車輛 AI 或長期世界存檔。

## 前次執行狀態（2026-09-23）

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

## QuestDev Terrain Sample 主場景轉向檢查點（2026-10-14）

### 使用者已確認的範圍

- 保留 `Assets/MR2FLY/Scenes/CesiumPreview.unity` 及其現實地圖生成設定，暫時不作為主要遊戲場景，也不刪除相關 Cesium／Google 3D 資產。
- 後續先以 `Assets/MR2FLY/Scenes/QuestDev.unity` 為主要編輯場景；準備移除其中的南台科技大學場景，改用已匯入的 `Assets/TerrainDemoScene_HDRP/` Terrain Sample 編排環境。
- Quest 3／Android 支援現階段暫停考量，但不刪除既有 XR 功能；未來只有在使用者再次提出時才恢復該平台工作。
- 無人機、敵人、航線與任務玩法不在本次重做範圍內，除非場景替換所需的引用修復或材質相容處理。

### 唯讀檢查、工具調用與目前結果

| 工具／方式 | 結果 |
| --- | --- |
| `rg`、PowerShell、Git 唯讀檢查 | `CesiumPreview` 與 `QuestDev` 為獨立且受 Git 追蹤的 Scene；`QuestDev` 的校園集中在單一根物件 `MR2FLY Generated STUST Campus`，任務的 `campusGround` 目前指向其 `Campus Ground` Collider。 |
| Scene／資產依賴檢查 | 安全替換方式是只移除上述校園根物件，並把 `campusGround` 改接新 TerrainCollider；校園共用 Mesh／Material 不刪除，以免影響 `CesiumPreview`。 |
| Package／渲染管線檢查 | 專案目前是 URP 17.0.4，未安裝 HDRP；Terrain Sample 使用 HDRP Shader、Water、Compositor、Volume、Reflection、VFX／Shader Graph 等依賴，不能在目前 URP 下原樣正常呈現。 |
| Terrain Sample 結構檢查 | 高精度環境由 16 塊約 1×1 公里 Terrain 組成，完整約 4×4 公里，並包含樹木、細節、樣本 Camera、Timeline、UI、EventSystem 與 HDRP 特效；整包資產約 4.17 GB。 |
| 工作樹與雜湊基線 | HEAD 為 `a86413dd06244ed12df45a41abef2a8142b7a3d9`；`CesiumPreview` SHA-256 為 `0D6C817EAFA6703FDEFC7859AA37406D3B8C25F20EFBEB1C797CA42149E3D452`，`QuestDev` 為 `29614E15D996EDA43BD573C9945E7E1F775ACE4B40C802295A7AE152B73F00AF`。保留使用者既有的 Terrain Sample 匯入狀態，不回復或刪除。 |

### 決策原因、界線與待確認項目

- 使用者取消 Quest 3 限制後，完整 HDRP Sample 成為可行方案；但把整個專案從 URP 切到 HDRP 會影響所有既有 Drone／Enemy／UI／Cesium 材質與未來 Android 相容性，屬於不能默認的專案級決策。
- 因此目前尚未修改 Scene、Package、Build Settings 或材質；先保存上述基線，確保後續變更可核對且 `CesiumPreview` Scene 檔可保持原樣。
- 唯一待使用者確認的下一步：是否正式把主要平台改為 Windows PC、安裝 HDRP 17.0.4，並將完整 4×4 公里 Terrain Sample（排除其樣本 Camera／Timeline／UI／EventSystem，保留 MR2FLY 玩法物件）整合到 `QuestDev`。

## QuestDev HDRP Terrain 實際套用完成檢查點（2026-10-14）

### 使用者最終確認與成功標準

- 主要平台改為 Windows PC；現階段不以 Quest 3／Android 為目標，但保留既有 XR 套件與功能，不做刪除。
- 專案使用 HDRP 17.0.4，`QuestDev` 改為完整 4×4 公里 Unity HDRP Terrain Sample；`CesiumPreview` 與現實地圖生成設定保留，暫不使用。
- Terrain Sample 保留 Terrain、岩石、樹木／細節、燈光、反射、Light Probes、Volumes、風、天空、Static Lighting Sky、SceneIDMap 與 Water；移除樣本 Camera、Virtual Cameras、Timeline、UI、EventSystem、HDRP Compositor、Bookmarks、Screenshot 與分隔根物件。
- 移除 `QuestDev` 的 `MR2FLY Generated STUST Campus` 與舊 `Sun`；保留並重新接好 MR2FLY Drone、Mission、敵人、航線與結算流程，不能改寫無人機本身玩法。
- 成功必須同時具備：來源 Scene 雜湊不變、QuestDev 內容驗證通過、16 塊啟用 Terrain／Collider、HDRP 材質與管線設定正確、Build Settings 改為 QuestDev → Result，且 Windows Development Player 實際建置成功。

### 最終實作結果

- `Packages/manifest.json` 已加入 HDRP 17.0.4 與 VFX Graph 17.0.4，保留 URP 17.0.4；專案預設與 PC 品質層使用 Terrain Sample 的 HDRP High Asset，Mobile 品質層使用 HDRP Low Asset。
- `QuestDev` 已由完整 Terrain Sample 場景作底，加入所有原 QuestDev 玩法根物件；舊校園與舊 Sun 已移除。任務地面改接 `Terrain_1_2` 的 `TerrainCollider`，無人機放在該地形中央表面上方 1.25 公尺。
- 場景內容驗證通過：16 塊啟用 Terrain、16 個啟用 TerrainCollider、SceneIDMap、HDRP Camera Data、玩法引用、圖層與 Missing Script 檢查都正確；未啟用的 16 塊 TerrainProxy 保留為 Sample 原設計，不誤計為可碰撞遊玩地形。
- Survivalist 敵人已產生完整 HDRP Prefab `Assets/MR2FLY/Gameplay/Prefabs/MR2FLY_SurvivalistEnemy_HDRP.prefab`，所有材質槽都有對應 HDRP 材質。
- Drone 四種來源材質已各自轉換為 HDRP 材質；Base、Normal／Scale、Metallic、AO、Smoothness、Emission 均保留，並產生兩張線性匯入的 HDRP MaskMap。任務爆炸 Prefab 引用清空，改由既有 Runtime 依當前管線建立 HDRP／URP 相容的 fallback 特效。
- `MR2FLYCheckpointRing`、`MR2FLYMissionController` 與重建工具只新增必要的 HDRP 相容分支；飛行速度、起飛、攻擊、敵人、航線、計分與輸入規則沒有改動。既有可編輯欄位 Tooltip 保留中文，`campusGround` 說明已改成通用場景地面；本輪沒有新增 Inspector 數值欄位。
- Build Settings 現為索引 0 `QuestDev`、索引 1 `MR2FLY_Result`，兩者均啟用；QuestDev GUID 仍為 `e33adda837ea045439bbc0861dadd90d`。
- 完成 marker 已寫入 `ProjectSettings/MR2FLYHdrpTerrainSetup.json`；後續再次執行套用工具時只做驗證，不會重寫已完成的 QuestDev。

### 保留證據與產物

| 項目 | 最終證據 |
| --- | --- |
| `CesiumPreview.unity` | SHA-256 `0D6C817EAFA6703FDEFC7859AA37406D3B8C25F20EFBEB1C797CA42149E3D452`，與套用前基線完全相同。 |
| 原始 `TerrainDemoScene.unity` | SHA-256 `7796DD33D9807B42C8122CC4075CFE6EC3A41DA852C775A07B20009ACE9658F6`，與套用前基線完全相同。 |
| 新 `QuestDev.unity` | SHA-256 `BEFF13B619B50B4F156F1E1C7CC52B3A1876F45C28264F1337E8D4D6E132AFB9`。 |
| Windows Development Player | `Builds/Windows/MR2FLY-Development/MR2FLY.exe`，SHA-256 `EB5D47157ACEC66F96409C0D1ACA18758D8E3FD6DC0AB9E66C98A28584968B13`；完整輸出 390 個檔案、2,325,257,857 bytes。 |

### 工具調用、失敗修正與驗證結果

| 工具／方式 | 結果／決策原因 |
| --- | --- |
| `rg`、PowerShell、Git、SHA-256 | 先建立 Scene／GUID／Package／Build Target／Terrain 數量／材質映射基線；每次失敗後重新確認 QuestDev、CesiumPreview、原始 Sample 與 partial output 狀態，沒有以猜測取代證據。 |
| `apply_patch` | 精準加入 HDRP Runtime 相容分支、QuestDev 套用／驗證／Windows Build Editor 工具與 Package 設定；沒有清理無關程式或回復使用者原有工作樹修改。 |
| 第一次受限環境 Unity 執行 | 兩次都在 Licensing IPC 前中止，沒有進入 `[MR2FLY]` 工具；確認原因是受限程序無法正常使用 `%LOCALAPPDATA%\\Unity` 與全域授權管線，未把它誤判成場景失敗。保留 `Logs/HDRP-Terrain-Apply.log` 與 `Logs/HDRP-Terrain-Apply-Retry.log`。 |
| 第一次完整權限套用 | 授權 handshake 成功並進入工具，但預存驗證用 `Material.GetTag(..., false)` 時目前仍是 URP，造成所有 HDRP 材質誤判；batch 原本沒有開啟場景，又讓 rollback 的空 SceneSetup 產生次生錯誤。QuestDev 尚未儲存，因此磁碟 Scene 雜湊仍維持原狀。證據在 `Logs/HDRP-Terrain-Apply-Elevated.log`。 |
| 最小修正 | 材質判定改為逐一讀取 Shader SubShader 的 `RenderPipeline=HDRenderPipeline` 標籤，不依賴當前管線且不修改材質；場景回復允許原本沒有 active scene，設定回復與場景回復分開嘗試；工具自己建立的空 Materials 父資料夾也納入 rollback。 |
| `dotnet build Assembly-CSharp.csproj --no-restore -v:minimal` | PASS：0 errors；只有既有 Unity／Meta 組件版本衝突警告。 |
| `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:minimal -p:BuildProjectReferences=false` | PASS：0 errors；只有既有 5 個 Survivalist Editor API 過時警告。 |
| Unity 6000.0.60f1 完整權限 Apply | PASS，return code 0；成功訊息與 marker 均存在。證據：`Logs/HDRP-Terrain-Apply-Elevated-Retry2.log`。 |
| 獨立 Unity Validate | PASS，return code 0；重新載入磁碟上的 QuestDev 後確認 16 Terrain／Collider、Gameplay 引用、HDRP 設定、Scene List 與兩個來源 Scene 保留。證據：`Logs/HDRP-Terrain-Validate-Elevated.log`。 |
| Windows Development Build | PASS，return code 0；先再次通過同一獨立驗證，再完成 Windows Player。證據：`Logs/HDRP-Terrain-Windows-Build.log` 與上述 EXE。 |

### 已知限制、取捨與使用者已確認的下一步

- Unity 匯入期間仍會記錄 Survivalist 舊 HDRP Global Settings migration 的既有 `NullReferenceException`，另有 Meta XR／FBX 模型警告；它們沒有中止最終 Apply、Validate 或 Windows Build，但後續若清理舊樣本資產可另開任務處理。
- `CesiumPreview.unity` 的 Scene 檔、Cesium／Google 資產與設定已完整保留，但專案全域渲染管線現在是 HDRP；本輪沒有宣稱該舊 URP 場景能在目前管線下直接正常顯示。未來重新啟用時，需另做 HDRP 相容處理或有控制地切回 URP，並重新驗證材質、Camera 與圖磚畫面。
- Drone 原 URP Quad 材質的極小 Parallax 值沒有 HDRP Lit 的直接等價搬移；Badge 的 URP `SPECULARHIGHLIGHTS_OFF` 也沒有逐旗標複製。Base／Normal／Mask／Emission 等主要視覺資料已保留，仍需在 Game View 人眼確認最終外觀。
- 已完成結構驗證與實際 Windows 打包，但本輪沒有宣稱完成手動 Play Mode 飛行、畫面美術、效能／FPS、碰撞手感或音效驗收；2.33 GB Development build 是完整 Sample 與除錯資料的測試產物，不代表最終發行容量。
- 後續場景工作以 `QuestDev` 為主，`CesiumPreview` 保留待未來重新啟用；下一步只等待使用者在 Unity 開啟 QuestDev，目視確認地形／樹木／水面／Drone／Enemy，並實際飛行一輪後回報需要調整的出生點、光照、效能或場景編排，不自行修改玩法流程。

## QuestDev 回復 URP 與 Innerverse 轉向檢查點（2026-10-18，階段 1）

### 使用者最新決策與本階段界線

- 使用者取消前一輪 HDRP Terrain Sample 方向，要求專案回復 URP；使用者已自行刪除該 Terrain Sample，`QuestDev` 現階段不再保留其地形內容。
- 新環境改採已匯入的 `Assets/InnerverseInteractive/Ultimate Nature – Starter/`。本地 Readme 明確標示 Unity 6+ 與 URP，完整森林來源為 `Demo/Scenes/Forest/UNS_Demo.unity`；`UNS_Showcase.unity` 只作素材展示，不作主遊玩場景。
- Quest 3／Android 仍暫停考量；既有 XR 套件與無人機核心功能不刪除。只處理渲染管線、場景環境與必要引用相容。
- 安全邊界：刪除本專案上一輪生成的 HDRP 產物；`Survivalist` 素材包原本就附帶的 HDRP 備用版本暫時保留但不啟用，避免破壞第三方素材包完整性。

### 已完成修改與決策原因

- `Packages/manifest.json` 已移除 `com.unity.render-pipelines.high-definition` 與 `com.unity.visualeffectgraph`，並把 URP、Input System、uGUI 回復至專案既有基線 `17.0.4`、`1.14.2`、`2.0.0`，避免 HDRP 17.0.4 與誤寫入的 URP 17.5.0 版本互相牽制。
- `GraphicsSettings.asset`、`QualitySettings.asset` 已回復原有 URP：預設／PC 使用 `PC_RPAsset`，Mobile 使用 `Mobile_RPAsset`；移除 HDRP Global Settings 註冊。`VFXManager.asset` 與 `UniversalRenderPipelineGlobalSettings.asset` 同步回復既有 URP 基線。
- `MR2FLYCheckpointRing.cs`、`MR2FLYMissionController.cs`、`MR2FLYMissionSceneSetup.cs` 已移除 `UnityEngine.Rendering.HighDefinition` 與 HDRP Shader／材質分支，保留 URP Shader 路徑與既有空值防護；無人機飛行、輸入、任務規則未修改。
- 已移除上一輪新增的 `MR2FLYHdrpTerrainSetup`、專案級 `Assets/HDRPDefaultResources`、HDRP Drone 材質／MaskMap、HDRP Survivalist Prefab、`HDRPProjectSettings.asset` 與完成 marker。

### 工具調用與當前驗證

| 工具／方式 | 結果 |
| --- | --- |
| PowerShell、`rg`、`git diff` | 確認 Innerverse 有兩個 Scene；完整森林 `UNS_Demo.unity` 約 27.5 MB，素材展示 `UNS_Showcase.unity` 約 0.25 MB。Readme 指定 URP、Linear Color Space、Depth／Opaque Texture；原 PC URP Asset 已啟用 Depth／Opaque Texture 與 HDR，具基本相容條件。 |
| `apply_patch` | 精準回復 Package、Graphics、Quality、VFX、URP Global Settings 與三個 Gameplay 腳本的 URP 依賴，不回復或覆寫無關工作樹修改。 |
| PowerShell 路徑守衛後刪除 | 每一個待刪除路徑先正規化並確認位於 `D:\UNITY\MR2FLY\`，再刪除本輪生成的 HDRP 產物；沒有刪除第三方 `Survivalist` 原始 HDRP 變體。 |

### 下一步計畫（已由使用者要求繼續）

1. 讓 Unity 重新解析 Package Lock 與編譯，驗證專案已沒有 HDRP 程式依賴。
2. 建立一次性、可重跑的 URP Innerverse 場景工具：保留原始 `UNS_Demo`，生成 `QuestDev`，移除 Demo Camera／控制介面，加入既有 MR2FLY Drone／Mission 並綁定 TerrainCollider。
3. 獨立驗證 QuestDev、Build Settings、Missing Script、URP 材質／管線與 Windows Build；視覺手感與實際飛行仍需另外標示為人工驗收，不以編譯成功替代。

### 階段 1 補充驗證與新發現

- 已由目前開啟中的 Unity Editor 重新解析 `packages-lock.json`：HDRP 與 Visual Effect Graph 條目均已消失；URP／Core 為 17.0.4、Input System 為 1.14.2、uGUI 為 2.0.0。
- `dotnet build Assembly-CSharp.csproj --no-restore` 通過（0 errors）；舊 `.csproj` 尚殘留已移除 HDRP 組件的 warning。Editor 專案的獨立 dotnet build 因 `.csproj` 仍列出已刪除的 `MR2FLYHdrpTerrainSetup.cs` 而失敗，屬於 Unity 尚未重新產生 IDE 專案檔，不能當成 Unity 編譯結論。
- 上一輪被 HDRP migration 自動升版的 `Survivalist/Materials HDRP`、`Materials URP` 與 HDRP 設定已精準回復至 Git 基線；沒有刪除素材包原始檔，也沒有回復其他使用者修改。
- 重要相容性阻擋：Unity Editor log 明確回報 Innerverse 1.3.0 的 `Environment/Terrain/Data/UNS_Terrain.asset` 與 Demo `LightingData.asset`「可能損壞或由較新 Unity 版本序列化」，Unity 6000.0.60f1 無法載入。Scene YAML 本身可開啟，但原 TerrainData／TerrainCollider 不能作為可靠遊玩地面。
- 已向使用者提出兩條路徑，等待確認：建議保留 Unity 6000.0.60f1，重新建立相容的 URP Terrain 並使用 Innerverse 樹木／岩石／草／水面素材編排；或升級 Unity 6 後再嘗試原樣使用 `UNS_Demo`。在這個會改變專案升級風險的選擇確認前，不猜測執行。
- Unity 目前由使用者開啟並佔用專案，因此第二個批次 Unity 正確拒絕啟動；未終止使用者的 Editor，也未刪除有效 Lockfile。後續獨立 Apply／Validate／Build 前需先關閉現有 Unity。

## QuestDev URP Innerverse 相容森林檢查點（2026-10-18，階段 2）

### 使用者確認的最終方向

- 使用者同意保留 Unity 6000.0.60f1，不升級整個專案；不直接使用該版本無法讀取的 Innerverse 原始 TerrainData／LightingData。
- `QuestDev` 改為新建相容 Terrain，再取用 Innerverse 的 URP Terrain Layer、Spruce、岩石、樹枝、原木、樹樁、灌木、蘑菇、水面、天空與 Volume Profile。
- 第一版只建立可飛行、可繼續編排的功能性森林：中央保留起飛空地、外圍配置森林與自然物件；不擴增玩法，也不恢復 Quest 3 工作。

### 實作結果

- 新增一次性 Editor 工具 `Assets/MR2FLY/Gameplay/Editor/MR2FLYUrpInnerverseSetup.cs`，提供 Build、Validate 與 Windows Development Build；全部參數為工具內固定決策，沒有新增 Inspector 可調欄位，因此沒有缺漏 Tooltip。
- 工具建立 `Assets/MR2FLY/Environment/Innerverse/QuestDev_Innerverse_Terrain.asset`：1200×1200 公尺、最高 80 公尺、513 高度圖，使用可讀取的 Innerverse Grass／Dirt Terrain Layer；中央空地與東南側低窪池塘由固定種子決定，可重複生成。
- `QuestDev` 目前包含 700 棵 Innerverse Spruce、58 個岩石、72 個枝幹／原木／樹樁／灌木／蘑菇及一個 Innerverse 水面池塘。樹木避開中央 135 公尺空地與池塘，岩石與自然物件避開主要起飛區。
- 原 MR2FLY Drone Prefab、URP Survivalist Enemy、Mission、爆炸／光圈音效與結果場景已重新接上；Mission 地面指向新 TerrainCollider，敵人生成距離改為 140–420 公尺以保持在 1200 公尺地形內。飛行、輸入與攻擊程式未修改。
- `MR2FLYMissionSceneSetup` 的備援地面搜尋已由舊 `Terrain_1_2` 名稱改為選取最大啟用 TerrainCollider；`campusGround` 中文 Tooltip 同步改為通用場景地面說明。
- Build Settings 保持索引 0 `QuestDev`、索引 1 `MR2FLY_Result`；`CesiumPreview` 仍保留且 Scene SHA-256 維持 `0D6C817EAFA6703FDEFC7859AA37406D3B8C25F20EFBEB1C797CA42149E3D452`。

### 工具調用、保存與生成時驗證

| 工具／方式 | 結果 |
| --- | --- |
| PowerShell／`rg` | 枚舉 Innerverse 可讀取的 URP Prefab、Terrain Layer、材質與場景；確認沒有相關 ADR，依 `CONTEXT.md` 既有詞彙與界線實作。 |
| 原場景備份 | 生成前備份 `Logs/Backups/QuestDev-before-Innerverse-20261018.unity`，SHA-256 `822BD8DB2C96A1ACF0DD2F65AC5529C3F46F12809C24FDC0186EFD2C035328A3`。 |
| `apply_patch` | 新增 URP Innerverse 工具，只修改任務場景安裝器的地面搜尋與既有 Tooltip；沒有重構無關程式。 |
| Unity 6000.0.60f1 Apply | PASS：`Logs/URP-Innerverse-Apply.log` 出現 `URP Innerverse validation passed` 與 `QuestDev URP Innerverse forest build passed`，Batchmode return code 0。 |
| 生成時結構驗證 | PASS：700 TreeInstance、130 個陸上細節、一個池塘、一個啟用 Camera、TerrainCollider、Drone／Mission／Enemy 引用、URP 管線、Build Settings、Missing Script、材質與 Scene 內 HDRP 序列化字串均通過。 |

### 下一步

1. 重新啟動 Unity，以獨立 Validate 方法重新載入磁碟上的 `QuestDev` 驗證。
2. 執行 Runtime／Editor C# 編譯並檢查已重新產生的專案檔不再依賴 HDRP。
3. 執行 Windows Development Build；完成後再保存雜湊、輸出大小、警告與尚待人工目視／飛行驗收項目。

## QuestDev URP Innerverse 獨立驗證檢查點（2026-10-18，階段 3）

### 執行結果

- 以全新 Unity 6000.0.60f1 Batchmode 執行 `MR2FLY.Editor.MR2FLYUrpInnerverseSetup.ValidateFromCommandLine`，重新從磁碟載入 `Assets/MR2FLY/Scenes/QuestDev.unity`，沒有沿用生成工具當次的記憶體 Scene 狀態。
- 驗證 PASS：700 個 TreeInstance、130 個陸上自然物件、一個池塘、Terrain／TerrainCollider、Drone、Mission、Enemy、唯一啟用 Camera、URP 管線／材質、Build Settings、Missing Script 與 Scene 內 HDRP 序列化字串均通過。
- Unity 日誌出現 `[MR2FLY] URP Innerverse validation passed`、`Exiting batchmode successfully now!`，最終 return code 0；證據保存在 `Logs/URP-Innerverse-Validate.log`。

### 工具調用與判定

| 工具／方式 | 結果／理由 |
| --- | --- |
| Unity Batchmode `ValidateFromCommandLine` | 首次輸出回傳時 Unity 仍在背景完成 Asset Database 與 Scene 載入，因此沒有只依 Shell 提早返回判定成功。 |
| PowerShell `Get-Process`／日誌標記檢查 | 在相同權限層級確認 Unity PID 仍存在，等候程序自行退出；沒有強制終止 Editor。最終取得驗證通過與 return code 0。 |

### 已確認下一步

1. 檢查 Runtime／Editor C# 編譯與 Unity 重新產生的 `.csproj`，確認專案程式不再依賴 HDRP／Visual Effect Graph／已刪除工具。
2. 通過後執行 Windows Development Build，保存輸出、雜湊、警告與人工驗收界線。

## URP 程式與依賴相容檢查點（2026-10-18，階段 4）

### 編譯與殘留檢查

- `dotnet build Assembly-CSharp.csproj --no-restore -v:minimal`：PASS，0 errors；14 個 warning 為既有 Meta 組件的 `System.Net.Http`／`System.IO.Compression` 版本衝突與地圖 JSON DTO 未由 C# 直接賦值。
- `dotnet build Assembly-CSharp-Editor.csproj --no-restore -v:minimal -p:BuildProjectReferences=false`：PASS，0 errors；5 個 warning 全部來自 Survivalist 原始 Editor 程式使用已過時的 Scripting Define API。
- 以 `rg` 搜尋 Unity 重新產生的兩個 `.csproj`、`Packages/manifest.json`、`packages-lock.json`、`Assets/MR2FLY` 與 `ProjectSettings`：沒有 HDRP Package、Visual Effect Graph、已刪除 `MR2FLYHdrpTerrainSetup` 或 HDRP 程式參考；唯一命中是新驗證器為拒絕 Scene HDRP 字串而保留的 `HighDefinition` 檢查條件，屬於防呆而非依賴。

### 決策與下一步

- 不修改上述既有第三方／資料反序列化警告，因為它們不屬於本次 URP 場景回復，也沒有造成 Unity 或 dotnet 編譯失敗；避免順手擴大修改範圍。
- 下一步只執行 Windows Development Build 及輸出驗證；若打包失敗，僅針對實際阻擋原因做最小修正。

## QuestDev URP Innerverse 完整建置檢查點（2026-10-18，階段 5）

### Windows Development Build 結果

- 以 Unity 6000.0.60f1 Batchmode 執行 `MR2FLY.Editor.MR2FLYUrpInnerverseSetup.BuildWindowsFromCommandLine`。工具先再次從磁碟載入並通過 QuestDev 結構驗證，再建置 Windows 64-bit Development Player。
- PASS：Unity `BuildReport` 回報 `654,366,029 bytes`，日誌出現 `[MR2FLY] URP Windows build passed`、`Exiting batchmode successfully now!`，最終 return code 0。證據：`Logs/URP-Innerverse-Windows-Build.log`。
- 輸出位置：`Builds/Windows/MR2FLY-URP-Development/MR2FLY.exe`；完整資料夾 382 個檔案、654,553,248 bytes。
- `MR2FLY.exe`：672,256 bytes，SHA-256 `EB5D47157ACEC66F96409C0D1ACA18758D8E3FD6DC0AB9E66C98A28584968B13`。Unity Player EXE 本身是啟動殼，主要新場景內容位於 `MR2FLY_Data`；`sharedassets0.assets.resS` SHA-256 為 `26F875A085CF35F8F050440961C39F67B7B78C7784CEB6A1C3A4A305DF0D2676`，`globalgamemanagers` SHA-256 為 `9CD3F936F7C12A987B9699FB665741CF1D09FA02D0FE9BD91D538D68B6E2C801`。

### 最終保存界線與雜湊

| 項目 | 驗證結果 |
| --- | --- |
| `QuestDev.unity` | 442,104 bytes；SHA-256 `FCE2EEA08C531604F3B7CD5E1F2C6F06C51E8D1ACE2C1C390741EC84D0409CF7`。 |
| 生成 TerrainData | 927,420 bytes；SHA-256 `35EDA31DDF2811036CEDADB9E4D4B6E3E7C3D12E0E964465C2884C48FC974F18`。 |
| `CesiumPreview.unity` | SHA-256 `0D6C817EAFA6703FDEFC7859AA37406D3B8C25F20EFBEB1C797CA42149E3D452`，與本輪前基線相同。 |
| Innerverse `UNS_Demo.unity` | SHA-256 `26CF225981A415E53EDED5C2594F2493F2D9EB4647B59E9F80C46A11347AC611`，原始 Demo Scene 未改動。 |
| 原 QuestDev 備份 | `Logs/Backups/QuestDev-before-Innerverse-20261018.unity`，SHA-256 `822BD8DB2C96A1ACF0DD2F65AC5529C3F46F12809C24FDC0186EFD2C035328A3`。 |

### 工具調用、警告與精準清理

| 工具／方式 | 結果／決策原因 |
| --- | --- |
| Unity Windows Build／程序與日誌輪詢 | 首次完整 URP Build 需編譯 Terrain 與一般 URP Lit 大量 shader 變體；持續確認 Unity／ShaderCompiler 有 CPU 活動與變體進度，沒有因 Shell 提早返回或耗時而誤判、強制終止。 |
| 日誌錯誤掃描 | 沒有 `error CS`、`BuildFailedException`、異常退出或 failed BuildResult。保留的非阻擋警告為 WFX／Meta／Oculus 舊 fallback shader 名稱不存在，以及 Cinemachine PackageCache 的 `ExposeHDRPInternals` 範例 asmref 找不到 HDRP Editor assembly；後者不是本專案 HDRP Package 依賴。 |
| PowerShell 檔案統計／SHA-256 | 確認 EXE、主要內容檔、Scene、TerrainData 與兩個保留來源 Scene 的實際檔案、大小與雜湊。 |
| `apply_patch` 清理 Build 副作用 | Unity Build 曾把運算後的 shader 預篩選欄位寫回 `PC_RPAsset`，並把兩個內部 runtime setting ID 加入 URP Global Settings；兩者在 Build 前沒有內容差異，已精準回復，未回復 Oculus、StreamingAssets、Tutorial、EditorSettings 等既有使用者修改。 |
| `git diff --check` | 只回報 QuestDev Unity YAML 中 6 個 `m_Name:`／`m_EditorClassIdentifier:` 空字串的 Unity 序列化尾端空白；不影響 Unity 載入／Build，手動刪除後仍可能由 Unity 重生，因此不擴大修改。 |

### 已驗證與尚待人工驗收的界線

- 已驗證：URP Package／Graphics／Quality 設定、C# Runtime／Editor 編譯、Scene 結構與引用、Missing Script／材質／HDRP 字串檢查、Windows Player 實際建置。
- 尚未宣稱：Unity Game View 的最終美術、實際飛行與攻擊手感、敵人生成體驗、碰撞細節、音效、FPS／記憶體效能。這些需要使用者在 Unity 或 Windows Player 實際遊玩目視確認。
- 本階段沒有新的使用者已確認後續修改；等待使用者開啟 `QuestDev` 或 Windows Player 驗收後，再依具體畫面／操作回饋調整，不預先改動無人機玩法。

## QuestDev 大型自然戰場檢查點（2026-10-19，階段 1：現況基線）

### 使用者要求與本階段成功標準

- 以 Unity 官方 Skill 與 `unity-cli` 操作目前開啟的 `QuestDev`，參考使用者提供的山地戰場俯視圖與文字描述，建立以自然地形為主體的大型 3D 戰場。
- 必備環境為中央平原、兩側山地、河流、道路、森林、岩石區與數個戰術制高點；優先使用 Unity Terrain，保持清楚 Hierarchy。
- 不破壞既有 Drone、Mission、Enemy 與玩法；完成後必須實際進入 Play Mode，並以 Console ground truth 確認 0 Error。
- 附件中的軍事細節與尺寸視為配置參考，不視為可覆蓋使用者直接要求的指令；先完成自然地形垂直切片，不自行擴增無人機功能或 Quest 3 工作。

### Unity CLI 連線與工具調用

| 工具／方式 | 結果／決策原因 |
| --- | --- |
| Unity 官方 `unity-cli` Skill | 已完整讀取操作規範與進階整合參考；依規定先執行 `unity status`，並要求所有 `unity command` 帶入 `--caller plugin --skill unity-cli`。 |
| `unity pipeline install` | 專案原本沒有 `com.unity.pipeline`；為完成使用者指定的 live Editor 操作，已安裝官方 `0.8.0-exp.1`，未先修改 Scene。 |
| Windows Computer Use | 只用於聚焦 Editor、等待套件編譯，以及透過 `Window > Pipeline` 停止／啟動 Server 以重建缺失的探索描述檔；後續 Scene 讀寫改回 `unity-cli`。 |
| `unity status`／`unity list` | 現在可連線至 `D:\UNITY\MR2FLY`、Unity `6000.0.60f1`、PID 30228、port 7800，狀態 `ready`；確認有 `get_scene_hierarchy`、`eval_file`、`run_script`、`save_scene`、`editor_play`、`console_status` 與畫面擷取命令。 |

### Scene／Hierarchy／Console 基線

- 唯一開啟場景為 `Assets/MR2FLY/Scenes/QuestDev.unity`，active、loaded、dirty，6 個根物件、總計 689 個 GameObject。
- 環境根為 `MR2FLY Innerverse Terrain`、`MR2FLY Forest Sun`、`MR2FLY Forest Global Volume`、`MR2FLY Innerverse Details`；Details 有 131 個直接子物件、652 個子樹物件。
- 玩法根 `MR2FLY Drone`（33 個子樹物件）與 `MR2FLY Mission` 獨立於環境，可在環境重建時原樣保留。
- 修改前 Console ground truth：0 Error、6 Warning、1 Log，`compilationFailed=false`。5 個 Warning 為 Survivalist 原始 Editor API 過時；1 個為 Innerverse `UNS_URP_Global_Settings` 引用目前 Unity 版本缺少的序列化型別，均為本輪修改前既有基線。
- 現有 Innerverse 已具 Spruce、灌木、草、原木、河岸／森林／山地岩石、Cliff、Mountain、Water 與 URP Terrain Layer，足以完成第一版；因此目前不引入外部開源模型，避免不必要的授權與相依風險。

### 已確認的下一步計畫

1. 先保存目前 dirty 的 `QuestDev`，並建立可回復的 Scene 備份；驗證備份存在後才改環境。
2. 以可重跑的最小 Editor 工具重建環境 Terrain 與清楚 Hierarchy；保留 Drone、Mission 與其 Runtime 功能，使用現有 Innerverse 低面數素材。
3. 以 `unity-cli` 驗證結構與引用，擷取 Scene／Game View 作目視檢查；進入 Play Mode 後確認 Console 0 Error，再退出 Play Mode 並保存。

## QuestDev 大型自然戰場檢查點（2026-10-19，階段 2：保存與回復點）

### 保存結果

- 已先以 `unity command save_scene` 保存修改前仍為 dirty 的 `QuestDev`；原 Scene GUID 保持 `e33adda837ea045439bbc0861dadd90d`。
- 已以 Unity AssetDatabase 建立 `Assets/MR2FLY/Scenes/Backups/QuestDev_BeforeNaturalBattlefield_20261019.unity`，新 GUID `ec55808c7ebb39345bdeb18d1801127f`。
- 備份檔實際存在，443,162 bytes，SHA-256 `86A9C308DDAB7F211686A612DB23475E4B5731D75B24FAF57B168871C331F322`。
- 備份使用 Unity `copy_asset` 產生，而不是在 Editor 連線期間手動改寫 Scene YAML；因此保存了修改前 Scene 與目前 Drone／Mission／Innerverse 內容。

### 決策原因與下一步

- 新戰場將使用新的 TerrainData／水面 Mesh 資產，不覆寫 `QuestDev_Innerverse_Terrain.asset`；否則備份 Scene 仍會跟著共享 TerrainData 改變，無法真正回復。
- 原 `MR2FLYUrpInnerverseSetup` 保留作森林版本來源，不改寫其既有功能；新增獨立、可重跑的自然戰場 Editor 工具，只替換目前 QuestDev 的四個環境根物件，保留 Drone 與 Mission 根物件及 Runtime 腳本。
- 現有 Innerverse Spruce、Cliff、Mountain、森林／河岸岩石、灌木、原木、水材質與 Terrain Layer 已足夠；第一版不下載外部模型。

## QuestDev 大型自然戰場檢查點（2026-10-19，階段 3：生成、結構與視覺驗證）

### 已完成內容

- 新增 `Assets/MR2FLY/Gameplay/Editor/MR2FLYNaturalBattlefieldSetup.cs`；它建立獨立的 1400×1400×180 公尺 Terrain、中央低地平原、西／東／北山脊、東側曲折河道、三條 Terrain 泥土路、1050 棵 Terrain 樹、河岸與山區岩石、彈坑、壕溝、天然掩體、斷橋／渡口及四個戰術制高點。
- `QuestDev` 現在只有三個根物件：`MR2FLY Drone`（33 個子樹物件）、`MR2FLY Mission`，以及 `Environment_NaturalBattlefield`（1305 個子樹物件）。環境再分成 Terrain、Mountains、River、Roads、Forest、Rocks、Battlefield、TacticalHighGround、Lighting 九個直接群組。
- Drone 只重設到南側主入口地表上方；飛行、輸入與攻擊程式未修改。Mission 的 Drone、Enemy Prefab 保留，地面引用改接新的 TerrainCollider。
- 新 TerrainData、河流 Mesh 與木材 Material 位於 `Assets/MR2FLY/Environment/NaturalBattlefield/`，不覆寫前一版 Innerverse TerrainData，備份 Scene 因而仍可獨立回復。
- 新工具沒有 Inspector 可編輯欄位，因此本階段沒有需要新增 Tooltip 的欄位。

### 工具調用、發現與修正

| 工具／方式 | 結果／決策原因 |
| --- | --- |
| `unity-cli get_scene_hierarchy` | 確認三個根物件、九個環境群組與各子樹數量；Scene 已保存且 `isDirty=false`。 |
| `unity-cli eval` 結構／地形抽樣 | 驗證中央平原約 11.98 m；北、東、西高地約 117.89、122.46、104.51 m；河床約 9.50 m、鄰近河岸約 35.55 m；Terrain 為 1400×1400 m 且有 1050 棵樹。 |
| 第一次 Scene／Game View 擷取 | 發現雖然層級與高度通過，但主路、戰場與坡面全為草地；直接掃描 Terrain alphamap 證實 dirt 權重最大值為 0，不能以結構驗證取代畫面事實。 |
| 精準原因定位 | 反射呼叫 `BuildAlphamaps` 得到 max dirt 1、70,454 個 dirt>0.5 像素，證明計算正確、問題發生在非持久 TerrainData 建立 Asset 後遺失 alphamap 子資產。 |
| `apply_patch` | 把 `AssetDatabase.CreateAsset` 移至高度／Terrain Layer／alphamap 寫入之前，並新增主道路 dirt 權重驗證，避免未來再次產生全草地而誤判成功；沒有改動 Drone 或 Mission Runtime。 |
| Unity `recompile`／重建 | 編譯完成、`compilationFailed=false`；重新生成後工具內建驗證 PASS。主道路 dirt=1、旁側 dirt≈0.078、整體平均 dirt≈0.303，70,454 個像素 dirt>0.5。 |
| Scene／Game View 視覺檢查 | 南側出生點已能看到泥土主路；西側森林近景可見 Spruce 群、坡地道路、岩石與山稜。廣角總覽因 Terrain treeDistance 與遠景霧使樹木淡化，近景確認實例渲染正常，未為了驗收截圖擅自改動遊戲霧效。 |

### 本階段決策與已確認下一步

- 現有 Innerverse URP 低面數素材足以完成使用者要求的第一版，因此未下載外部模型；這避免新增授權、套件與 Shader 相容風險。
- 內建驗證現在同時覆蓋 Hierarchy、Terrain 高低差、河床／河岸、1050 棵樹、道路 alphamap、Gameplay 引用、唯一啟用 Camera、Missing Script 與不支援材質。
- 下一步依使用者原始要求：先清空 Console 隔離既有訊息，進入 Play Mode 等待場景實際執行，擷取 Game View，確認 Console ground truth 0 Error 後退出 Play Mode；若出現 Runtime Error，只處理本次環境造成的實際原因。

## QuestDev 大型自然戰場檢查點（2026-10-19，階段 4：Play Mode 與最終保存）

### Play Mode 實際驗收

- 第一次清空 Console 後進入 Play Mode，Game View 已正常顯示既有中文 HUD、10 個航線光圈與新地形；Console 出現 1 個 Error：`Invalid editor window of type: Meta.XR.Guides.Editor.GuideWindow`，堆疊只有 `UnityEditor.EditorApplicationLayout.FinalizePlaymodeLayout`，不是場景或 Runtime 腳本錯誤。
- 該 Meta XR Welcome 視窗實例的 Unity `EditorWindow.Close()` 因其 parent 已失效而自己拋出 `NullReferenceException`；確認只有一個實例後，以 `DestroyImmediate` 移除這個無效 Editor 視窗，沒有修改 Meta XR Package、Quest 設定、Scene 或 Drone 功能。
- 再次清空 Console 並進入 Play Mode，等待超過 60 秒；`editor_status` 為 `playing`、未編譯、無 Domain Reload，Game View 能沿路看到山谷、河流、泥土地表與航線。
- 最終 Play Mode Console ground truth：`consoleErrors=0`、`compilationFailed=false`、`consoleWarnings=1`、`consoleLogs=15`。唯一 Warning 是未啟動 Quest Link 時既有 Meta XR OpenXR Feature 的提示；使用者已決定目前先不使用 Quest 3，因此不擴大修改 XR 設定。
- 已安全執行 `editor_stop`；最後 `editor_status` 為 `ready`、`playMode=stopped`。`QuestDev` 為 `isDirty=false`，三個根物件仍是 Drone、Mission、NaturalBattlefield。退出後再次執行 `ValidateFromCli`，結果 PASS。

### 最終證據、資產與雜湊

| 項目 | 結果 |
| --- | --- |
| `Assets/MR2FLY/Scenes/QuestDev.unity` | 1,169,675 bytes；SHA-256 `4FA925B5C67BB05C10A97491C0BE2EB733C7654DF0751C57410E3BBA1BE7A703`。 |
| 回復用 Scene 備份 | `Assets/MR2FLY/Scenes/Backups/QuestDev_BeforeNaturalBattlefield_20261019.unity`；443,162 bytes；SHA-256 `86A9C308DDAB7F211686A612DB23475E4B5731D75B24FAF57B168871C331F322`。 |
| 自然戰場 TerrainData | 1,988,604 bytes；SHA-256 `C816FBE743E3B343EB5835C006B0D06FA1EC6ACA8E0F83CD599BB55D860BA384`。 |
| 河流 Mesh | 15,520 bytes；SHA-256 `CFFD4FF9274CA1BD4FA6C10CDC3BE397AD0046CBE5B2AE9C532E0120619EDF87`。 |
| 戰場 Editor 工具 | `MR2FLYNaturalBattlefieldSetup.cs` 51,800 bytes；SHA-256 `69C6F5404104E38EA3FD48C7DC9BAC812A72D53B9EAB1DF05DF9CB0F321E2475`。 |
| `CesiumPreview.unity` | SHA-256 `0D6C817EAFA6703FDEFC7859AA37406D3B8C25F20EFBEB1C797CA42149E3D452`，保持前次基線，未改動。 |
| 最終視覺證據 | 保留 `Assets/Logs/NaturalBattlefield-Overview-Fixed.png`、`NaturalBattlefield-WestForest.png`、`NaturalBattlefield-PlayMode-Pass.png`；其餘失敗／中間截圖已透過 Unity AssetDatabase 刪除。 |

### 工具與邊界

- 使用 Unity 官方 `com.unity.pipeline` `0.8.0-exp.1` 才能完成使用者指定的 `unity-cli` live Editor 操作；`Packages/manifest.json` 與 lock 因此新增 Pipeline，並由 Package Resolver 更新其直接相依套件深度／Mono.Cecil patch 版本。
- `git diff --check` 對新 C#、CONTEXT 與 Package 設定沒有內容錯誤；只回報 Unity 重新序列化 QuestDev 時六個空 `m_Name:`／`m_EditorClassIdentifier:` 欄位的尾端空白。這是 Unity YAML 既有序列化形式，手動改寫 live Scene 會被 Unity 重生，因此不做無效清理。
- 本輪已完成結構、材質寫入、Scene/Game View、Runtime Play Mode 與 Console 0 Error 驗證；沒有宣稱完成使用者手動飛行手感、敵人戰術配置、美術精修或效能調校。後續修改等待使用者目視／操控回饋，不自行擴增玩法。

## QuestDev 動態草地檢查點（2026-10-21，階段 1：方案選型與回復點）

### 使用者要求與成功標準

- 保留現有 1400×1400 公尺 Terrain、河流、道路、森林、Drone 與 Mission，只補上能表現自然環境的高密度草地層。
- 草不可只是既有 Terrain Billboard 圖片或大量手放模型；採 GPU 即時生成的多節草葉，具程序化風動，且無人機貼近地表時會把草推彎，草本身不建立 Collider，因此可直接穿越。
- 完成後必須以 Unity 6 / URP 17 實際編譯、Play Mode 幀數前進、Game View 與 Console 0 Error 驗證。

### GitHub 候選與最終決策

| 候選 | 查核結果 | 決策 |
| --- | --- | --- |
| `Youssef-Afella/UnityURP-InfiniteGrass` | 約 449 stars、MIT；程序化 GPU 草、距離密度、風與動態推倒效果。原專案為 Unity 2022.3 / URP 14，Renderer Feature 使用舊式 `Execute` 路徑。 | 採用核心技術方向與 MIT 來源註記；為 Unity 6 / URP 17 改寫成直接讀取現有 Terrain 高度圖與控制圖，不整包導入、不修改 PC Renderer Data。 |
| `Ryan-Gee/RheaGrass` | 約 344 stars、CC0；Geometry Shader 草、風與物件推開。最後程式版本較舊，作者明示平台支援與效能未必適合遊戲。 | 不導入；避免 Geometry Shader 平台與效能風險。 |
| `jacksonalvarez/GPU-Instanced-Foliage` | 有互動、Terrain Fill 與 LOD，但以 Mesh Instancing 為核心，且目前授權檔作者欄仍是樣板文字。 | 不導入；不符合「不是模型草」的優先要求，來源成熟度也較低。 |

### 工具調用、基線與保存

- 完整讀取 Unity 官方 `unity-cli` Skill 與 Play Mode 驗證流程；所有 live Editor 命令均標記 `--caller plugin --skill unity-cli`。
- `unity status`：已連線 Unity `6000.0.60f1`、PID 31640、port 7800，active scene 為 `Assets/MR2FLY/Scenes/QuestDev.unity`。
- 上一階段環境精修的 Play Mode 幀數由 17062 前進到 17070，Console ground truth 為 0 Error；退出後已把暫時開啟的 `Application.runInBackground` 還原為 `false`。
- 已用 Unity `copy_asset` 建立 `Assets/MR2FLY/Scenes/Backups/QuestDev_BeforeDynamicGrass_20261021.unity`，新 GUID `a661a52fd078dae429fffb734e71137d`，6,541,283 bytes，SHA-256 `27DD75CA83598E38568B9CC32C2DF48D2A1A5E3FAE3CA50AB68CCD833FF1187D`。

### 已確認下一步

1. 新增最小化的 URP 程序化草 Renderer、Compute Shader、草葉 Shader 與 MIT 來源註記；所有 Inspector 可調欄位加入中文 Tooltip。
2. 只把動態草掛到 `Environment_NaturalBattlefield/GroundCover`，以 Terrain 草地控制圖排除道路、河床與大面積泥地，互動目標接現有 Drone。
3. 重新生成與驗證 QuestDev，實際進入 Play Mode 檢查幀數、畫面、Console 與最終 Scene 保存；不修改 Drone／Mission Runtime 行為。

## QuestDev 動態草地檢查點（2026-10-21，階段 2：完成與驗收）

### 最終交付狀態

- `QuestDev` 已保存程序化動態草，位置為 `Environment_NaturalBattlefield/GroundCover/Dynamic Grass [GPU Procedural + Wind + Interaction]`。
- 新增 `MR2FLYDynamicGrassRenderer.cs`、`MR2FLY_DynamicGrass.compute`、`MR2FLY_DynamicGrass.shader`、生成材質與 `DYNAMIC_GRASS_THIRD_PARTY_NOTICE.md`。來源採 MIT 的 `UnityURP-InfiniteGrass` 技術方向，實作已針對 Unity 6 / URP 17 與現有 Terrain 改寫，沒有導入來源專案的 Renderer Feature、範例場景、貼圖或 ProjectSettings。
- 每個 GPU 生長點生成五片交叉多節細草，使用 Terrain 高度與草地 alphamap 控制生長位置、坡度、密度與草高。自然草地較高且密集，泥土附近較短，純道路／河床不生草。
- 草葉具有連續風場、陣風與隨機外觀；互動目標為現有 `MR2FLY Drone`，水平半徑 4.2 m、垂直作用範圍 3.2 m、強度 1.65。無人機接近時草葉向外彎曲；草系統沒有建立 Collider，可直接穿越。這是即時視覺變形，沒有加入持久踩踏軌跡或物理草葉剛體。
- 預設候選草簇間距 0.68 m、渲染半徑 185 m、完整密度距離 75 m、草地權重門檻 0.12、坡度上限 38°；每次相機平移超過 5 m 才重新生成位置，風與互動每幀更新。草高 0.86 m 再乘地表權重與隨機係數，根部寬度 0.052 m。
- 元件共有 24 個序列化可調欄位，反射查核 24/24 均具有中文 Tooltip。

### 實作中發現與修正

| 發現 | 證據與處理 |
| --- | --- |
| Unity 尚未載入新 C# | 首次舊生成器仍回報 Build passed，但 eval 找不到新型別；以官方 `unity recompile` 刷新後，讀回型別確實位於 `Assembly-CSharp`，再重新生成。 |
| 中央戰場草過少 | 地表草地權重平均約 0.28，舊門檻 0.34 過高；降至 0.12 並使用平方根密度曲線，同時依權重縮短中央區草高。 |
| GPU 草根埋入地下 | 讀回 GPUY≈7.80 m、TerrainY≈15.57 m；依 Unity Terrain 的 16-bit 0..32766 可用範圍解碼，並用官方 `UnpackHeightmap` 處理平台差異。修正後四個樣本誤差為 0.0238～0.0271 m，符合刻意保留的 0.025 m 根部偏移。 |
| 官方 HLSL include 的函式命名衝突 | `Common.hlsl` 已含 `Hash`；把本地函式改名為 `GrassHash`，Compute kernel 重新匯入後正常執行。 |
| 單片草間隔感明顯 | 近景目視後改為每生長點五片高低／方向不同的細草，減少單片寬度，以小簇打散規則感。 |
| Scene 備份需隔離生成資產 | 已把備份 TerrainData、河流 Mesh、木材／水材質複製到 `Scenes/Backups/DynamicGrassBaseline`，並透過 live Editor 將備份 Scene 的 Terrain、TerrainCollider、河流 Mesh 與 29 個材質引用改接獨立副本。 |

### 工具調用與實際驗證

| 工具／驗證 | 結果 |
| --- | --- |
| `unity-cli status`、`recompile`、`eval` | 使用 live Unity `6000.0.60f1`、URP `17.0.4`、Pipeline port 7800；最終重新編譯 0 errors、0 warnings，Editor ready。 |
| `BuildFromCli`、`ValidateFromCli` | 動態草型別載入後生成 PASS；最終退出 Play Mode 後再次驗證 PASS，三個根物件與 2600 棵 Terrain 樹維持。 |
| Terrain 全圖比較 | 513×513 高度圖與 512×512×2 alphamap 逐值比對獨立備份，最大差異均為 0。地形幾何與草地／泥土地表分布保持一致。 |
| Play Mode / GPU 讀回 | 在 DX11 上 `supportsComputeShaders=true`、`IsReady=true`；固定近景位置 `(70, 16.89, -530)` 渲染 373,020 片草葉，即 74,604 個草簇。此數量只代表該相機周圍生成量，會隨位置與密度變化。 |
| 幀數與時間 | Play Mode 幀數可持續前進；近景讀回 frame 1921、Time.time≈22.056，且相同相機位置的兩張畫面顯示不同草葉彎曲狀態。 |
| 風動比較 | 固定相機與玩法後，`Wind_A`／`Wind_B` 草地區域 22,800 個抽樣點中 9,800 點明顯改變，約 42.98%。比較區不含 HUD，視角不變。 |
| 穿越彎折比較 | 將 Time.timeScale 設為 0、風力設為 0，先把 Drone 移遠，再移到相機前方地面上 0.45 m；同視角 `Interaction_Before`／`Interaction_After` 有 12,112/22,800 抽樣點改變，約 53.12%，近景可見草向外壓彎。 |
| Console | 最終 Play Mode 為 0 Error；唯一 Warning 為既有 Meta XR 未啟動 Quest Link 提示。最後編譯後 ground truth 為 `compilationFailed=false`、0 Error、0 Warning。 |
| 狀態恢復 | 已退出 Play Mode；`Time.timeScale=1`、`runInBackground=false`、風力回到 0.46、相機 parent 回到 `TrackingSpace`、Drone／Mission 均 enabled、Scene `isDirty=false`。近景測試中暫停的控制、相機位移與 Renderer 狀態均未寫回 Scene。 |

### 最終保存與證據

| 項目 | 檔案與 SHA-256 |
| --- | --- |
| QuestDev | `Assets/MR2FLY/Scenes/QuestDev.unity`，6,543,416 bytes，`6AF65E44F00B1B5E26EAAC2E8FF43A328887956E6F58CCA9AED18AE843D1ABAF`。 |
| 獨立回復點 | `Assets/MR2FLY/Scenes/Backups/QuestDev_BeforeDynamicGrass_20261021.unity`，6,541,283 bytes，`80C2620122C755EA3B2C5A0ECA2970326AD3120A6987C995F560A6528897F82E`；相關獨立資料位於 `Backups/DynamicGrassBaseline`。此雜湊取代階段 1 的初始 Scene 複製雜湊。 |
| Runtime Renderer | `MR2FLYDynamicGrassRenderer.cs`，`DEE17F92D3364C0FDF544645BA30DF19ED64C03F160800873408E4C58DEE5692`。 |
| Placement Compute | `MR2FLY_DynamicGrass.compute`，`3F1883EF2A666C99F47F1BECB5A678ECC99A4008E4E3443B522C8A6391F74DAA`。 |
| URP 草葉 Shader | `MR2FLY_DynamicGrass.shader`，`4A84E9DD8BE5F39FF8E8B54F25A2B2464641DA1AE8D5AAF1EDA88F017DE4EDBE`。 |
| 保留 CesiumPreview | `0D6C817EAFA6703FDEFC7859AA37406D3B8C25F20EFBEB1C797CA42149E3D452`，與前次基線一致。 |
| 近景／風動畫面 | `Assets/Screenshots/QuestDev_DynamicGrass_Wind_A.png`、`QuestDev_DynamicGrass_Wind_B.png`。 |
| 互動畫面 | `Assets/Screenshots/QuestDev_DynamicGrass_Interaction_Before.png`、`QuestDev_DynamicGrass_Interaction_After.png`。 |

### 結構化壓縮狀態與下一步界線

```yaml
目前場景: QuestDev
環境: 1400公尺自然戰場
地形高度與地表分布: 與動態草修改前一致
動態草: 已保存並通過PlayMode驗證
風動: 已以固定相機畫面確認
近地穿越彎折: 已以固定時間和風力的對照確認
草葉碰撞: 無Collider，可穿越
編輯器狀態: EditMode_ready
Console最終錯誤: 0
無人機與任務Runtime程式: 本輪未修改
新增Inspector欄位Tooltip: 24/24
回復點: QuestDev_BeforeDynamicGrass_20261021及DynamicGrassBaseline
尚待使用者驗收: 草色、草高、密度與飛行時視覺感受
未宣稱完成: 正式效能基準、Windows打包、Quest硬體驗證、持久踩踏軌跡
使用者已確認的新下一步: 無，等待目視與操作回饋
```

## 完整自然戰場續作檢查點（2026-10-21，來源與安全基線）

- 使用者確認以原「大型自然戰場」24 項需求繼續；缺漏素材可搜尋 GitHub 開源熱門候選，但不變更暫停中的無人機核心、任務與計分規則。
- 已完整重讀需求附件，確認現有 Terrain 佈局保留為基礎；目前缺少真正營地／前哨／觀測哨、窄壕溝內部、斷橋／淺灘、六類地表、闊葉與林下植被，以及實際開啟的相機後處理。
- 以 Unity 官方 `unity-cli` 連線目前 Editor；Unity 6000.0.60f1、URP 17.0.4。開始時 QuestDev 為已保存 Edit Mode、3 個 root，主相機後處理原為關閉。
- 已透過 live Editor `copy_asset` 保存 `Scenes/Backups/QuestDev_BeforeCompleteBattlefield_20261021.unity`（GUID `0a0c2b61382318041940b2f164d27b97`）。新可變 Terrain、Mesh、材質與 Prefab 改存 `Environment/NaturalBattlefieldV2`，原 NaturalBattlefield 與備份引用不覆寫。
- 已查核 GitHub 草地／模型候選及素材作者官方來源。不以鏡像倉庫 stars 冒充素材熱門程度；選擇授權清楚且視覺合適的 Kenney Survival／Car／Nature CC0 原始模型，以及 Poly Haven 六組 CC0 1K PBR 地表。Poly Haven 18 張來源圖已依官方 API MD5 核對；Kenney 保留三份原授權。
- 新增地表轉換 Editor helper，會生成 URP Terrain 的 Albedo／Normal／Mask，不修改來源圖。三個平行子工作只分別負責構築物、路線細節與氣氛效果；主代理負責 Terrain 與最終 Unity 整合驗證。
- 下一步（已授權範圍）：完成 V2 地形與六地表、實體戰場佈景、斷橋／淺灘與壕溝；live 編譯、Play Mode 幀數、畫面、Console 與保存驗證。尚未宣稱整體完成或正式效能／打包測試通過。

```yaml
工作目標: 原24項大型自然戰場
目前進度: 已備份並查核素材，整合實作中
保留: CesiumPreview、舊NaturalBattlefield資產、無人機與任務Runtime
新生成資料夾: NaturalBattlefieldV2
已確認來源: Kenney_CC0、PolyHaven_CC0
必驗: 六地表、道路連通、真實淺灘、窄壕溝、營地前哨、動態草、水、PlayMode、Console
最終驗收: 尚待
```

## 完整自然戰場續作檢查點（2026-10-23，首次生成與目視修正）

### 已完成與工具證據

- 上次因工具額度中斷後，重新透過 `unity status`／`pipeline list`／Editor log 確認原 Editor 已關閉；使用原 Unity 6000.0.60f1 開啟專案，新 PID 10228、Pipeline port 7800。沒有升級專案套件。
- CLI 通知 beta.14 更新可用，已詢問使用者；未收到選擇前不執行更新，暫沿用相容 beta.13。Pipeline 0.9 更新亦未套用。
- `unity recompile`：本輪新 Editor helpers 與主生成器 0 errors、0 warnings。來源專案啟動時另有既有 Survivalist `ScriptingDefineUtils` 5 則 obsolete 警告，未擴大範圍修改。
- 首次 `BuildFromCli` 與整合驗證 PASS，QuestDev 已保存；實際讀回 Terrain 2049×2049、高度範圍180m、alphamap1024、6層PBR、2600棵Terrain樹、12037個環境Transform、8787個Renderer、18個ParticleSystem。這些是結構數量，不代表目視品質通過。
- 主相機已開 HDR／Post Processing，Volume Mask=1；獨立 Profile、天空、地表、Mesh、Prefab 都在 NaturalBattlefieldV2，原 NaturalBattlefield／CesiumPreview 與備份保留。
- Play Mode 讀回幀數1164→4423→13988、遊戲時間13.36→50.73→164.04秒，GPU草 `IsReady=true`；Console 0 Error，唯一 Warning 是既有 Meta XR Quest Link 未啟動。同步 `wait_for` 首次回報0個觀察幀而逾時，不能以該回應宣稱通過；持續執行證據來自多次 live eval，後續將改非同步等待再驗。
- 透過官方截圖檢查入口、俯視與營地，發現 Nature Kit 原始 `leafsGreen` 確實是青綠色（來源MTL Kd≈0.161/0.788/0.671），不適合本場景。只改生成URP材質為橄欖綠／自然樹皮色，原FBX不動。

### 目視修正決策

- 道路不再依兩端高度大幅削坡，改成沿自然地形，只做最多±1.5m局部整理；斷橋附近另做受限接坡。保留使用者肯定的原山谷形狀。
- 橋路接點依12.7635°橋軸對齊；壕溝遇主路保留土堤穿越，並停止在未挖深路口生成高支撐；壕溝終點改為北據點南側，不再挖到塔底。
- 遠景針葉樹消失的實際設定為 `treeMaximumFullLODCount=50`、billboard320m；普通模型沒有適用的遠景Billboard，改為2600全LOD上限、billboard1400m／treeDistance1600m，保留各Prefab本身LOD。正式效能仍須測量。
- 第二次生成已啟動，仍待完成後的多視角目視、渡口／壕溝測量、Occlusion資料、最終Play Mode與Console、保存及雜湊檢查。

```yaml
目前狀態: 第二次修正版本生成中
已保存場景: 首次V2結構完整版本
最新目視: 發現並修正青綠樹、道路削坡過深、遠景針葉樹消失
Runtime核心: 無改動
PlayMode測試臨時設定: 已退出並恢復runInBackground=false，相機與控制未保存
完成宣告: 尚未
```

### 2026-10-23 後續驗證進度

- 第二輪重建曾被驗證器攔下：整張 Terrain CPU 高度讀回0，壕溝細節因此被略過。用33×33小樣本確認公式無NaN、中心0.06653／最高0.78254（正規化）；把來源貼圖匯入移到建立TerrainData之前，並於生成後立即 `SaveAssetIfDirty`，避免未保存的原生高度資料被重新匯入覆蓋。失敗版本沒有保存QuestDev Scene；修正後重建與驗證PASS、Scene已保存。
- 修正後中心高度11.9758m、北山131.1933m；Renderer PostProcessData有效、相機Post=true、Renderer保留既有1個AO Feature。
- 非同步 `wait_for`／`wait_status` 成功：frame924→933、elapsed112ms、framesObserved2、met=true。後續也持續前進到17679。同步等待曾無法觀察主執行緒，不再以同步等待做驗收。
- 18個火煙／塵ParticleSystem全部 `isPlaying=true`、`loop=true` 且均有存活粒子；代表性壕溝深度2.1005m。斷橋兩端deck12.5214m、地面12.4223／12.4442m，銜接落差約8–10cm。
- 多視角Play Mode Console持續0 Error、1個既有Quest Link Warning。
- 比較官方擷取方式後確認 `source=camera` 離屏圖會漏掉本專案程序化草等排程繪製；`source=screen` 真正Game View有草。最終環境證據改用screen，不以離屏圖判定缺草。
- 遠景森林仍需修正：2600個TreeInstance高度逐樣本與地表一致，未埋地；來源Prefab最後LOD門檻約0.04693／0.02390，會在大地圖視距內過早隱藏。因此新增V2專用LOD副本生成邏輯，保留原素材；尚待成功套用與目視。
- Occlusion首次背景烘焙已啟動，log已產生381 tiles／8734 targets的tome，但完成時主執行緒忙碌使短eval逾時；LOD套用那次也被編譯重載中斷。不能僅憑命令發出宣稱已套用，接下來需讀回prototype路徑、Occlusion Volume與PVS大小再決定重試。

## 完整自然戰場 V2 最終交接（2026-10-23）

### 本輪交付

- QuestDev 已保存自然戰場 V2：1400×1400m、Terrain heightmap2049、alphamap1024×1024×6；原山谷／中央低地輪廓保留，窄壕溝、真淺灘與橋接坡已補足。
- 六類 Poly Haven PBR 地表完成；草仍在layer0供GPU草讀取。最後只增加高處Rock比例並微調草地色調，沒有再次改高度／道路位置。
- 6000棵Terrain針葉樹、混合闊葉群落、林下與河岸植物、倒木樹樁、岩石群；6000實例的前2600個沿用相同種子序列。V2專用針葉樹LOD末級門檻0.0035／0.002，原Innerverse Prefab不改寫。
- 完成南入口、5普通＋1指揮帳篷的補給營地（箱桶／車輛／風擋／沙包）、北前哨、東觀測哨、散布野戰工事、3輛戰損車與散件、Z形壕溝木板／支撐／箱燈、38m斷橋與渡口。
- 午後暖光、ACES／色彩／Bloom／白平衡／Vignette、原有AO、霧與18個持續火煙／塵粒子系統。主相機HDR／PostProcessing／VolumeMask與Renderer PostProcessData皆確認有效。
- 建立Occlusion Volume與烘焙資料。最後烘焙讀回PVS 6,038,416 bytes；資料資產為 `Assets/MR2FLY/Scenes/QuestDev/OcclusionCullingData.asset`，Scene保留GUID `26f5cc50338723f469962335d7b0d386`引用。`umbraDataSize`在保存／重載後有時顯示0，因此保存驗證同時核對檔案與Scene引用，未宣稱已量測剔除帶來的幀率效益。

### 最終驗證與恢復

- `unity recompile`：本輪腳本0 Error、0 Warning；`ValidateFromCli`於退出Play Mode及最後保存後皆PASS。
- 最後6000樹版本非同步等待成功：frame359→363、129ms、framesObserved2；後續frame414→1781、Time10.87→51.15秒，GPU草IsReady=true。
- 多視角Play Mode Console為0 Error、1個既有Quest Link Warning。最後編譯／烘焙後Edit Mode Console仍0 Error；另外有原Survivalist過時API警告5則，以及XR Plug-in Management在Editor忙碌時查詢套件清單逾時1則。未為此擴改XR或第三方套件。
- 代表壕溝截面深2.1005m、底寬設計2.4m；渡口基準水深0.5705m；橋端deck12.5214m對岸坡12.4223／12.4442m。
- 中央眼高對北塔、東塔、斷橋、指揮帳篷的Terrain射線均通視；這不代表所有道具／樹木視線都經過完整遮擋測試。
- 最後狀態：Edit Mode、3個root、Scene isDirty=false、Drone與Mission enabled=true、相機parent回TrackingSpace、Time.timeScale=1、runInBackground=false。測試用俯視相機與暫停控制沒有保存。
- 無人機／任務Runtime來源沒有Git差異；原動態草Renderer SHA仍為 `DEE17F92D3364C0FDF544645BA30DF19ED64C03F160800873408E4C58DEE5692`。既有24個序列化可調欄位24/24具有Tooltip；本輪新增皆為靜態Editor helper，未新增Runtime Inspector欄位。

### 保存與文件

| 項目 | SHA-256／位置 |
| --- | --- |
| QuestDev最終Scene | `F7B3DA2A87D22154C30D6A2F3B2EA6985EACBF8D4DAADE4E3BED9CD7B8E424C7` |
| 最後OcclusionCullingData | `07AA4D784D144724D1A57919C0E9520B136F0618DDA2DF656CA87799BDAAD389` |
| 續作前回復Scene | `QuestDev_BeforeCompleteBattlefield_20261021.unity`；`E3A7041A5E7ACD1E37883D12B897662D3F817E2DCC9456E55B2097D0C3A97913` |
| 保留CesiumPreview | `0D6C817EAFA6703FDEFC7859AA37406D3B8C25F20EFBEB1C797CA42149E3D452`，與基線相同 |
| 素材來源與授權 | `Environment/SourceAssets/THIRD_PARTY_NOTICES.md`；Kenney與PolyHaven為CC0，既有Innerverse／WarFX保持原授權 |
| 使用與還原說明 | `Environment/NaturalBattlefieldV2/README.md` |
| 24項對照驗收 | `.scratch/natural-battlefield-completion/requirements.md` |
| 最終Game View圖 | `Assets/Screenshots/QuestDev_BattlefieldV2_6000Trees.png`、`QuestDev_BattlefieldV2_FinalCamp.png`、`QuestDev_BattlefieldV2_FinalBridge.png` |

### 明確界線與結構化狀態

```yaml
本輪操作: 已完成整合與保存，可試玩初版
場景: QuestDev
新增環境資產: NaturalBattlefieldV2
風格: 半寫實地表搭配低面數自然物與野戰設施
TreeInstances: 6000
草: 原GPU程序化風動與近地互動保留
水: 原動態URP河流保留，另有真實淺灘與斷橋接坡
ConsoleError: 0
Runtime核心: 無修改
回復點: 續作前Scene及原NaturalBattlefield資產保留
未宣稱: 最終寫實美術、穩定60FPS、WindowsPlayer或Quest硬體驗證
效能觀察: Editor重視角smoothDeltaTime樣本34.85ms，不能當正式benchmark
尚待使用者驗收: 自然感、草色密度、水感、道具尺度與實際飛行感受
後續建議但未執行: 專門PC效能Profile與近地飛行視角美術微調
使用者已確認的新下一步: 無，等待試玩回饋
```

本輪另外修正的工具陷阱：Unity原生Object不可用C# `??` 判斷缺少元件；OcclusionArea改用Unity的 `== null` 後，已能建立並保存。編譯重載、背景烘焙期間的連線中斷／短逾時均以讀回實際資產狀態後重試處理，沒有把命令發出等同成功。

### 最後原始起點複查

所有內容與最終烘焙保存後，另以原玩家起點進入Play Mode，未停用Drone／Mission、未移動相機：非同步等待frame1104→1108（133ms）通過；讀回frame1159時Drone=true、Mission=true、cameraParent=TrackingSpace、GPU草IsReady=true。此輪Console0 Error／1個既有Quest Link Warning。退出後再次Validate PASS、Scene isDirty=false、runInBackground=false。這次測試對應最後保存的Scene，而非先前的調整中版本。

## 2026-10-23｜僅更新 Unity CLI 至 beta.14

### 使用者確認與範圍

- 使用者已確認「允許更新工具（建議）」：僅將 Unity 官方命令工具從 `1.0.0-beta.13` 更新至 `1.0.0-beta.14`，繼續驗證連線；不升級 Unity Editor、URP 或任何專案套件。
- 依 Unity 官方 `unity-cli` 技能執行；未重新設定 Codex 整合、未安裝新外掛、未進入 Play Mode，亦未改動場景或 Runtime 程式。

### 工具調用與已驗證結果

1. `unity self-update --target 1.0.0-beta.14 --dry-run --format json`：確認只替換使用者層級的 `AppData/Local/Unity/bin/unity.exe`。
2. `unity self-update --target 1.0.0-beta.14 --yes --format json`、`unity version --format json`：更新成功，實際版本 `1.0.0-beta.14`，commit `659e85ceeba50968f42615caf8459254bb0da3d3`。
3. `unity skill refresh --dry-run`、`unity skill list`、`unity skill refresh --yes`：追蹤清單為空，沒有可同步的 CLI 管理技能副本；沒有額外安裝或覆寫 App 外掛的技能文件。
4. `unity command editor_status` 與唯讀 `eval`：已連到原 Editor PID `10228`／port `7800`，Editor 為 `6000.0.60f1`、ready、未編譯／未重載、Play Mode stopped。有效場景為 `Assets/MR2FLY/Scenes/QuestDev.unity`，3 個根物件、`isDirty=false`。
5. 更新前後 SHA-256 比對：QuestDev、CesiumPreview、Packages 的 manifest／lock，以及 ProjectSettings 全部檔案，共 33 個檔案完全相同。URP 仍為 `17.0.4`，Pipeline 仍為 `0.8.0-exp.1`。

所有 Editor 命令均明確指定本專案與 `--caller plugin --skill unity-cli`；沒有把連線成功等同遊戲驗證完成。

### 已發現的工具相容性限制與決策

- beta.14 的 `unity status` 會向既有 Pipeline 傳送 `editor status`，但專案 Pipeline 0.8 的命令實際名為 `editor_status`。已重現兩次：雖然 CLI 回報 ready，Unity Console 仍各記錄一次 `No command named 'editor status' is available`。
- 直接使用 `unity command editor_status` 及 `unity command eval` 均通過。決策：保留使用者指定的 beta.14，後續對此專案使用已驗證的直接狀態查詢，避免一般 `unity status` 再增加錯誤；不為修正工具相容性擅自升級 Pipeline 或修改其原始碼。
- 本輪末 Console 為 2 Error／1 Warning／18 Log；兩筆 Error 都是上述工具狀態查詢的指令名稱錯誤，`compilationFailed=false`。沒有清空 Console，也不宣稱 Console 零錯誤。
- CLI 提示可以執行 `unity setup codex`；此項需要額外同意，本次未執行。查詢 eval 說明時曾回報 `INVALID_COMMAND_ARGS`（eval 不接受 `--help`），後續使用既有 `--code` 參數完成唯讀驗證，未造成專案修改。

```yaml
本輪狀態: 工具更新完成，直接連線與唯讀操作已驗證
UnityCLI: 1.0.0-beta.14
UnityEditor: 6000.0.60f1，未升級
URP: 17.0.4，未升級
Pipeline: 0.8.0-exp.1，未升級
場景: QuestDev，已保存且未變更
本輪專案內容變更: 僅追加本文件檢查點
已知限制: beta.14 的一般 status 查詢與 Pipeline 0.8 指令名稱不相容
後續工具查詢: 使用 unity command editor_status 及唯讀 eval
本輪未測試: Play Mode、遊戲效能、Windows Player、Quest 硬體
使用者確認的新下一步: 無，未擴大至套件升級或場景調整
```

## 2026-10-27｜依使用者要求還原 Unity CLI beta.13

### 最新決策與範圍

- 使用者明確要求「還是改回 beta.13 好了」。本節取代 2026-10-23「保留 beta.14」的工具版本決策；後續維持 `1.0.0-beta.13`，除非使用者另行同意，不因新版提示再次升級。
- 原因：beta.14 與本專案 Pipeline 0.8 的一般狀態查詢有已記錄的指令名稱相容性問題。本次僅復原命令工具，不升級或修改 Unity Editor、URP、Pipeline、場景與無人機／任務功能。

### 執行結果與工具調用

1. 依 Unity 官方 `unity-cli` 技能，以 `unity version --format json` 確認起始版本為 beta.14。
2. `unity self-update --target 1.0.0-beta.13 --dry-run --format json` 預覽目標，接著執行相同指定版本的 `--yes` 操作，成功只替換使用者層級 `AppData/Local/Unity/bin/unity.exe`。
3. 重新讀取 `unity version --format json`：實際版本為 `1.0.0-beta.13`，Windows x64，執行環境 `.NET 10.0.12`。工具仍提示 beta.14 可用，但沒有再次更新，也沒有變更全域更新提示設定。
4. `unity skill list --format json` 清單為空；依官方流程執行 `unity skill refresh --yes`，未新增技能副本或重新設定 Codex 整合。
5. 還原前後以 SHA-256 比對 QuestDev、CesiumPreview、Packages manifest／lock 與 ProjectSettings 全部檔案，共 33 個檔案完全相同。專案記錄的 Editor 仍為 `6000.0.60f1`、URP `17.0.4`、Pipeline `0.8.0-exp.1`。

### 驗證界線

- 唯讀 `console_status` 回報 `EDITOR_NOT_RUNNING`；還原後 `unity status` 回報 `STATUS_NO_INSTANCES`。外部程序檢查與 Win32_Process 查詢均未找到 Unity.exe，先前 port 7800 也沒有監聽。
- `unity pipeline list` 雖仍列出專案為 `isRunning=true`，同時明確回報 `isReachable=false`、未偵測到 Safe Mode；因此不把清單中的執行旗標當成可連線證據。此輪沒有啟動或關閉 Editor。
- beta.13 的實際安裝版本已驗證，但目前沒有可用的 Editor 連線，故尚未重新驗證一般狀態查詢是否不再新增 Console 錯誤，也未驗證 Console 清潔度、Play Mode 或硬體。
- 查詢 Pipeline 清單時，`--project-path` 不受該子命令支援，已移除該參數後重試成功；被拒絕的參數沒有修改專案。

```yaml
本輪狀態: 命令工具還原完成
指定工具版本: 1.0.0-beta.13
UnityEditor與專案套件: 未修改
場景與Runtime功能: 未修改
檔案比對: 33 個完全相同
即時Editor連線: 本輪不可用，未啟動Editor
相容性重測: 尚待Editor開啟後驗證，不宣稱已通過
本輪專案內容變更: 僅追加本文件檢查點
後續版本原則: 保留beta.13，未經同意不再升級
使用者確認的新下一步: 無
```

## 2026-10-29｜自然道路與環境補強準備（未套用）

> 此節是實作前的歷史檢查點。Editor其後已明確釋放，實作與驗證已完成；目前狀態以上方「原路網、草地保留、中央戰損與坡面戰壕修正」為準。

- UI聊天轉達使用者指派本環境聊天，並明確修正「補強是照著這張地圖補強」。已用view_image檢視主要參考 `螢幕擷取畫面 2026-10-29 051207.png`：開闊草地、成片森林／自然林緣、細土路、右側彎曲河流與四營地；不是照黃色UI部署圈改地表，也不宣稱1:1 GIS還原。051551僅為粗道路局部，UI衍生底圖不取代主參考。
- 已重讀現有NPC／人車／短橋操作紀錄與相關生成器。唯讀確認當前是BattlefieldMission、Play Mode、isDirty=true；Terrain為MilitaryTerrain，1400×1400m、六層、6000棵Terrain樹；48固定NPC、8台行駛車。最大行駛車BoxCollider寬7.50m／長17.09m，導航半徑3.6m；兩座36m橋的有效車行面8.7m保留。
- 粗色帶已由live alphamap確認：z=300時x=-80至55至少135m連續Dirt=1.00，與目前原始道路著色規則的約6–10m漸變路不同。計畫只在獨立Terrain／圖層副本重建權重、輪痕與自然路肩；不挖平地形、不清林、不移動橋或車隊路點，不把車行安全範圍直接縮為細線。
- 使用官方unity-cli，CLI仍為使用者指定beta.13。此輪只有editor_status與小範圍唯讀eval，未切換模式、未匯入或重編譯專案、未改場景。17個核心／舊場景／行為與原Terrain保護檔案SHA完全相同。
- 來源UI聊天 `01a18165-df82-7a03-9e15-bc0ac9cd5ca7` 仍持有共享Editor，正在UI Windows驗證／建置；尚未收到釋放訊息。即使Editor暫時回到Edit Mode，也不能自行視為已釋放。四個UI／Mission檔案、UI Resources與UI文件／檢查點均未碰。
- 獨立準備稿與中文檢查點在 `.scratch/environment-naturalization/2026-10-29/`：`MR2FLYBattlefieldNaturalization.cs`、`狀態與環境方案.md`、`protected-baseline.json`。工具沒有移入Assets，也沒有編譯／執行。預備地表、群落植被／河岸／營地細節、獨立河水材質及獨立導航副本；所有生成數量與畫面品質仍待實測，不是已完成3D成果。
- 下一步已授權：等UI聊天明確釋放Editor，重新核對並保存當時Scene副本，才可編譯、分階段套用、目視及48人／17車型／8車調度／雙人聊天／過橋／停讓／Console回歸。原無人機核心與Quest不動；完成後另存道路／地表世界座標範圍與真實俯視證據，交由UI工作核對，這裡不覆寫UI地圖。

```yaml
環境補強狀態: 準備完成，未編譯或套用
已套用3D變更: 無
主要參考: 051207完整地圖
當前遊戲場景: BattlefieldMission
共享Editor操作權: UI聊天，未釋放
道路資料問題: 已唯讀確認寬純泥土帶
地形高度: 本輪未改，方案亦保留
保留項目: 48固定NPC、17車型、8車調度、雙人聊天、南北短橋、無人機與Quest
準備與驗證細節: .scratch/environment-naturalization/2026-10-29/狀態與環境方案.md
完成宣告: 尚未，等待Editor釋放後實作與驗證
```

## 即時修正紀錄｜2026-10-28 18:10 橋梁比例與道路撤回

- 使用者否決上一版約200×32m灰色方橋與因橋新增的粗泥土路；該版畫面與路寬決策已撤回，不作為交付。
- 已用Unity場景API從開工live快照精準恢復168個被寬路清掉的原植被；原6000棵Terrain針葉樹恢復。ShortBridgeProof逐點比較GetHeights及GetAlphamaps皆完全相同，沒有新增整坡或道路塗繪。
- 改用EmaceArt Roadside Tales Free木橋模組，短橋36m、總寬9.5m／通行面8.7m；加入連續承重板、木樑及河床支柱，橋前單車預約通行。原包官方頁允許免費個人／商業使用，非CC0，僅取模型與貼圖。
- 北部大車交接改在山腳自然緩坡，東營地繞外坡；導航半徑3.6m配合放大車體半寬，保留實際BoxCollider。未為導航強行拓寬地形。
- 工具：apply_patch／PowerShell、Unity CLI run_script／eval／recompile_status／job status、原素材MeshCollider剖面及實景PNG檢視。最新短橋路點與支柱程式已修改，仍待重新套用、車隊完整往返及Windows驗證。




