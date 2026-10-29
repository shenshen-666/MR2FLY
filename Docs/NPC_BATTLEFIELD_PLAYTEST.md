# PC 戰場 NPC 原型操作與驗證

日期：2026-10-28。最新場景已擴充為四營地48人、十二名持槍哨兵、17款坦克（四組雙車調度、九台停放）、四組雙人聊天及兩座36×9.5m短木橋。原大型煙火與3m急閃保留。最新跨河／任務／Windows驗證結果見文首下方的本輪紀錄，舊32人版報告保留為歷史證據。

## 2026-10-28 人車多樣化、聊天與短橋驗證

- `Logs/NPC-Military-PlayMode.txt`：43項PASS，48名固定人員、12守衛、超過20組一般人員裝備、17車型／18份有貼圖的URP材質。8台車均完整往返，各至少兩次營地交接；南北兩橋各2台完整跨越，單線橋未同時進入兩台車。
- 車速用逐幀車體世界位移量測，最高22.024km/h；不是以NavMeshAgent.velocity的內部回報代替畫面位移。後者在窄路避讓／投影時仍有尖峰，Runtime另約束實際位移與停止位置。五倍加速模擬下，扣除35度坡面位移後額外高度差最大.010m。
- `Logs/NPC-Short-Bridge-EditMode.txt`：地形高度與地表／道路權重全點相同、原6000棵Terrain樹恢復、兩座短橋碰撞尺寸正確。`NPC-Military-Vegetation-Restored.txt`記錄恢復168個原植被物件。橋並未帶來新寬泥路。
- `Logs/NPC-Military-Conversation.txt`：12項PASS，四對雙人聊天、真實骨架更新、職務恢復、冷卻再聊、威脅與死亡中斷。`NPC-Military-Mission-PlayMode.txt`為73項任務PASS，`NPC-Military-Dodge-PlayMode.txt`為13項3m急閃PASS。
- `NPC-Military-North-Bridge.png`／South-Bridge為車輛實際過橋；`NPC-Short-*-Overview.png`為保留原道路的俯視圖；`NPC-Military-Conversation.png`為實際交談畫面，均已檢視。
- 已清理本輪WW2重複解包、未用橋資產與橋解包／重複包共274,858,525 bytes（約262MiB）；官方下載原包、目前使用的來源、基線及驗證紀錄保留。
- 最終Windows建置Succeeded、0錯誤／1警告、1,305,867,665 bytes；Logs/NPC-Military-PCPlayer-Final.txt／JSON實跑PASS，49人／8車／四營地聊天與計分重啟皆通過。30秒背景模擬平均80.35FPS、P95 14.68ms、車體最高22.003km/h；不是戰鬥尖峰或Quest效能驗收。最終程序盤點無Editor，Probe通用note的Editor同時運行字樣不適用此輪。
- 保護核對：12項核心／舊場景／設定SHA相同。原共享Terrain二進位SHA與16:15基線不同，未留存原二進位副本可定位差異，未宣稱完整位元未改；18:11新副本與當時原Terrain的高度／道路資料全點相同。詳細見NPC-Military-OriginalTerrain-Protection.txt。

## 入口

開啟 `Assets/MR2FLY/Scenes/BattlefieldMission.unity` 後按 Play。

也可使用 `MR2FLY > NPC > Open Battlefield Mission`。Windows 版：`Builds/NPCBattlefield/MR2FLY_NPC.exe`，保留整個資料夾一起使用，不能只移動 exe。

1. 左側是由現有 1400×1400m 戰場實際拍攝的地圖。先點選大概部署區，右側選擇目標外貌。
2. 每組外貌同時列出帽子及背包兩項特徵；照片由相同 Prefab 拍攝。
3. 按「部署並開始搜尋」，目標會隨機生成在選區內的合法地面，自行巡迴活動；無人機出現在距離目標至少 250m 的隨機位置。
4. 沿用 T 起飛、WASD 飛行、Space／Ctrl 升降、滑鼠觀看、按住 Shift 俯衝；Esc 釋放滑鼠。飛行控制器沒有修改。
5. 新流程沒有展示目標的開場運鏡、目標追蹤標記或導向目標的光圈。飛行時只顯示外貌照片及特徵。
6. 一次俯衝爆炸後結算：指定目標死亡即成功；其他 NPC 死亡另扣分。只誤殺而指定目標存活，不算成功。按「重新部署」重新開始。

## 人口及反應

- 補給營地、北部哨站、東部觀測區、南入口各十二人，四職務各三人，共 48 名固定 NPC，部署後另加一名目標。人物身份使用唯一識別碼，不用服裝或距離代替目標身份。
- 正常職務包含守衛、巡邏、搬運補給、休息；每人有自己的職務點、停留時間及動畫。
- 十二名守衛使用 Polygon Blacksmith Low Poly Soldiers Demo 的迷彩鋼盔、背心與附掛步槍外觀；其他 36 名常駐 NPC 及四種可選目標使用 Survivalist 模組軍人，保留辨識差異。
- 平常感知以 0.3 秒錯開檢查：目視 45m／90 度，持續看見 .6 秒才確認；聽覺 14m，只有聲音時先調查。目擊者延遲 1.2 秒呼叫 42m 內最近最多兩名守衛，守衛前往最後已知位置並自行目視確認；沒有全地圖同步追蹤。
- 守衛直接目視後反擊；其他職務依角色及巡邏兵傾向選擇撤離或找掩蔽。只收到聲音／同伴訊息時先調查。超過記憶時間沒有新線索後恢復職務。
- 掩體必須同時遮住頭部與身體、目的地有完整可行走路徑；一般 NPC 跑到掩體後蹲伏，非武裝目擊者另有抬手求援姿態。找不到安全遮蔽時向遠離威脅的方向撤離。
- 無人機俯衝靠近身體中心約 3m 時逐物理幀／畫面幀觸發急閃；守衛翻滾，其他人低身滑步，空間不足則就地急避。預設動作 .65 秒、目標位移約 2.2m、冷卻 3 秒。普通飛行不觸發；動作不附帶無敵，仍按原 15m 爆炸範圍逐人結算。現有來源不是獨立飛撲動畫。
- 17種WW2車型各一台：8台組成四支雙車隊，9台平均分布停放。車隊有獨立3.6m半徑／7m高／30度坡度導航、低速轉彎、前方人員停讓，以及隨行進距離轉動的車輪與履帶；不增加砲擊或玩家駕駛。
- 四支車隊沿補給營地、北部山腳交接點、東營地及南入口之間指定往返；營地交接24秒。道路22km/h、橋面12km/h、營地8km/h；這是遊戲編隊速度。南北各一座36m短橋，橋前預約單車通行，保留原道路與地形；不另鋪粗泥路。坦克旁的停放車輛有碰撞並參與掩體遮擋。
- 營地外圍新增十二處大型煙柱、餘火與火花，連同原有效果共 66 組粒子系統；逐系統設上限與自動剔除。煙火是視覺氛圍效果，物理掩體才參與目前的視線遮擋。
- 反擊目前以瞄準動作與曳光線表現，沒有加入無人機血量或受損。這是可驗證的有限狀態原型，尚非 GTA5 的完整世界模擬。
- 全場景有保存的導航資料；道具上表面及河道不可行走。新南北木橋有連續碰撞橋面與人車導航；原廢棄斷橋不作為車隊通行點。

- 四營地各一組休息人員互相面向，輪流播放Talk／Listen，交談10秒後恢復職務，冷卻18秒後可再聊；距離需在3m內且無牆遮擋。目擊威脅或同伴死亡立即中斷，沒有新增語音台詞。

## 編輯與擴充

- `MR2FLY Battlefield Mission` 的 Inspector 可調部署半徑、出生距離、爆炸範圍、目標分數及誤殺扣分；新欄位都有中文 Tooltip。
- 暫定目標 +100、每名誤殺 −30，屬於原型數值，尚待玩家試玩平衡。
- 人員的 MR2FLYNpcAwareness 可調目視、聽覺、確認時間、求援距離與急閃觸發距離；本輪62個NPC Runtime可編輯欄位全有中文 Tooltip。
- `MR2FLY Camp Expansion` 下保存新職務點、坦克與車路點；選坦克的 MR2FLYVehiclePatrol 可調 Route、速度、轉彎速度及停留時間。改動障礙或路線後要重新檢查對應人形／車輛導航是否連通。
- 外貌資料在 `Assets/MR2FLY/NPC/Generated/Appearances`。複製外貌 Prefab，修改至少兩項可辨認配件，建立「MR2FLY／NPC 外貌」資料並設定照片、特徵及 Prefab，加入任務的 Appearances 清單。
- 新人物 Prefab 必須有 Humanoid Animator、NavMeshAgent、CapsuleCollider、MR2FLYNpcDutyAgent 與 MR2FLYNpcAwareness，原點在腳底，外觀向前方向與導航一致。
- 重建選單 `MR2FLY > NPC > Build Camp NPC Prototype` 及 `Build Battlefield Mission` 會重建本輪生成資產。若已手工修改原型場景，先另存副本；不能把生成檔案當成手工美術工作檔。
- 新士兵來源：`Assets/LowPolySoldiers_demo`；接好動畫及材質的視覺 Prefab：`Assets/MR2FLY/NPC/Generated/ArmedSoldier/ArmedSoldierVisual.prefab`。此 Prefab 只有視覺，完整 NPC 的導航、職務與碰撞元件仍放在角色根物件。
- 選單 `Apply Armed Soldiers to Battlefield Guards` 可在保存後的 BattlefieldMission 重套八名哨兵；`Validate Armed Soldier Animations` 可重跑新骨架、導航、材質及五種姿態測試。Build Battlefield Mission 也會自動套用，並在建立目標外貌後才替換普通哨兵。
- 保留原 QuestDev、原任務及原 Build Settings。本輪獨立場景方便比較；若要以新模式發行，應以此場景作為該次 PC 建置的起始場景。

## 前版證據與界線（歷史）

- 最新 Windows：`Logs/NPC-Camp-Expansion-PCPlayer-Final.txt`／JSON 與 `Repeat.txt`／JSON，14:10:25／14:12:04 皆 PASS。33 人導航、八名守衛控制器、四車實際巡邏約 60–62m、目標活動、誤殺計分及重新部署通過；`NPC-PCPlayer-Deployment.png`／Flight／Result 已目視檢查。
- 最新建置 `NPC-Camp-Expansion-PCPlayer-Build.txt` 為 Succeeded、0 錯誤／4 警告、1,030,014,189 bytes。1280×720、i5-12500H／RTX 4060 Laptop，33 人／四車與大型煙火、每輪 30 秒背景模擬，平均 88.57／88.97 FPS、P95 11.22／11.15ms；不是戰鬥尖峰、Quest 或長時間效能驗收。
- 第一輪 Windows 的四車巡邏斷言曾失敗；加入逐車量測並重新建置後同版兩輪通過，首次原因尚未重現，未宣稱已修復一個已定位的根因。失敗原報告保存 `.scratch/npc-camp-expansion/player-patrol-first-failure`。
- 最新擴充：`Logs/NPC-Camp-Expansion-Final-PlayMode.txt` 42 項、`NPC-Emergency-Dodge-Final-PlayMode.txt` 13 項、`NPC-Camp-Expansion-Mission-PlayMode.txt` 72 項，均 PASS；`NPC-Vehicle-Yield.txt` 額外確認車前有人停車、人離開後恢復行駛。
- `NPC-Expansion-CrouchCloseup.png`、`NPC-Emergency-Dodge-Roll.png`／Slide、`NPC-Expansion-CampAndSmoke.png`／TankPatrol 是實際 Play Mode 圖片，已目視檢查。生成器已改成保留動畫控制器及 Combat 動畫的 GUID，避免重建後失去引用。
- 以下為前一版追加士兵的歷史證據，不能代替本輪 Windows 建置結果。
- 追加持槍哨兵：`Logs/NPC-Soldier-Import.txt` 確認模型與三段動作的 Humanoid／URP；`Logs/NPC-Soldier-PlayMode.txt` 的 25 項導航／骨架／材質／姿態檢查與五張 PNG；`Logs/NPC-Soldier-Mission-PlayMode.txt` 的 72 項完整任務回歸皆 PASS。另修正原反擊動畫會立刻被 Aim 覆蓋的問題，射擊動作現在可播完；不改射速與無人機受損規則。
- 前版 Windows：`Logs/NPC-Soldier-PCPlayer-Final.txt`／JSON，04:49:32 PASS；該版為 25 人背景職務 30 秒平均約 89.7 FPS、P95 11.13ms、Unity 配置 546.7MiB。仍不是戰鬥尖峰／Quest 驗收；目前通用 `NPC-PCPlayer-*.png` 由最新一輪測試覆寫，舊圖封存在 scratch。
- 前版建置：`Logs/NPC-Soldier-PCPlayer-Build.txt`，Succeeded、988,420,637 bytes、3 分 30 秒、1 個錯誤紀錄與 6 個警告；錯誤是 Meta XR 後處理複製已存在的 RuntimeActionBindings.json，沒有阻止獨立程式測試。沒有擴大更改 XR 套件。隱藏視窗的黑色截圖已排除，未當成最終畫面證據。
- `Logs/NPC-Stage1-Import.txt`：寫實軍人及 UAL1／UAL2 三份 FBX 的 Human Avatar 與動畫名稱盤點。
- `Logs/NPC-Realistic-Animation-PlayMode.txt`：清理後寫實人物的 32 項動作及導航檢查通過；Guard／Logistics 圖片已另存並目視檢查。
- `Logs/NPC-Battlefield-Build.txt`：24 人、四外貌、全場景導航、地圖與場景接線。
- `Logs/NPC-Realistic-Mission-PlayMode.txt`：65 項通過，包含實際地圖點擊、部署、移動、局部反應、遮擋、記憶及三種結算案例；使用原有 T／Shift 輸入實際飛行碰撞觸發新結算，並驗證 Editor 重新部署。
- `Logs/NPC-Realistic-PCPlayer-Final.txt`／JSON：Windows 實際啟動、全部可見部署文字在視窗範圍內、25 人模擬 30 秒、導航、目標行走、誤殺結算與重新部署 PASS。`NPC-PCPlayer-Deployment.png`、`Flight.png`、`Result.png` 為已保存並檢視的獨立程式畫面。
- Survivalist 前一版 PC 粗略基線：i5-12500H／RTX 4060 Laptop、1280×720、開發版、靜態出生點視角及背景職務模擬 30 秒，平均約 86.3 FPS、P95 幀時間 12.84ms、Unity 管理及原生配置約 543 MiB。此時 Editor 與其他應用也在運行；不能推論戰鬥尖峰、長時間穩定性或 Quest 效能。
- Survivalist 前一版建置為 Succeeded、約 986MB、4 個警告；報告另記 1 個 Cesium 套件在 AppDomain 重載時取消 ion profile 請求的錯誤訊息。沒有 C# 編譯錯誤，離線 PC 任務驗證通過；不為人物替換修改這個既有套件。
- `Logs/NPC-Battlefield-Deployment.png`、`Flight.png`、`Result.png`：遊戲畫面證據。驗證器會在測試後重新載入保存場景，測試搬動人物與碰撞牆不保存。
- 人物已改採專案既有的 Slayver Survivalist 軍人，帽子、背包及防護背心使用其蒙皮配件；供貨箱仍為原型。人物依免費的 Unity 標準資源授權，UAL 動畫保持 CC0；授權差異與來源見 NPC/THIRD_PARTY_NOTICES.md。
- 哨兵、巡邏兵、補給兵、休息／聯絡人員仍照使用者提供的職務表發展。目前已驗證站哨／巡邏／搬運／等待、調查／反擊／撤離與恢復職務；完整坐下起身及更細的掩體戰術仍是後續表現項目，不能把職務表全部視為已完成。
- Quest 實機、長時間穩定性、更多 NPC 壓力、完整戰術槍戰與完整渡河行為，均不能由 Editor 這輪檢查推定完成。
